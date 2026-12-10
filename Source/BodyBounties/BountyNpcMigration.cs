using System;
using System.Collections;
using System.Collections.Generic;
using HarmonyLib;
using UnityEngine;

namespace PraetorisClient.BodyBounties;

// MWL ports generated before their location prefabs carried the authored
// JVLmock_PraetorisBountyNPC marker have no bounty anchor. After each world load
// the server adds the anchor at the authored marker transform of every generated
// port that has no anchor nearby, so repeat runs add nothing. New ports get the
// anchor from the location prefab itself.
internal static class BountyNpcMigration
{
    private const float ExistingAnchorRadius = 30f;
    private const string MarkerMock = "JVLmock_" + BountyFeature.NpcAnchorPrefab;

    private sealed class Marker
    {
        internal Vector3 Position;
        internal Quaternion Rotation;
    }

    internal static IEnumerator RunAfterLocationSetup()
    {
        // Jotunn registers and fixes custom locations in ZoneSystem.SetupLocations during Start.
        yield return null;
        try { Run(); }
        catch (Exception exception) { PraetorisClientPlugin.Log.LogWarning("Bounty NPC migration stopped: " + exception); }
    }

    private static void Run()
    {
        if (ZNet.instance == null || !ZNet.instance.IsServer() || ZDOMan.instance == null ||
            ZoneSystem.instance == null || ZNetScene.instance == null) return;
        int anchorHash = BountyFeature.NpcAnchorPrefab.GetStableHashCode();
        GameObject anchorPrefab = ZNetScene.instance.GetPrefab(anchorHash);
        if (anchorPrefab == null || anchorPrefab.GetComponent<ZNetView>() is not ZNetView anchorView)
        {
            PraetorisClientPlugin.Log.LogWarning("Bounty NPC migration skipped: " + BountyFeature.NpcAnchorPrefab + " is not registered.");
            return;
        }

        int proxyHash = ZoneSystem.instance.m_locationProxyPrefab.name.GetStableHashCode();
        List<ZDO> proxies = new();
        List<Vector3> anchors = new();
        foreach (ZDO zdo in ZDOMan.instance.m_objectsByID.Values)
        {
            int prefab = zdo.GetPrefab();
            if (prefab == anchorHash) anchors.Add(zdo.GetPosition());
            else if (prefab == proxyHash) proxies.Add(zdo);
        }

        Dictionary<int, Marker?> markers = new();
        int ports = 0, existing = 0, added = 0, unmarked = 0;
        foreach (ZDO proxy in proxies)
        {
            int locationHash = proxy.GetInt(ZDOVars.s_location);
            ZoneSystem.ZoneLocation location = ZoneSystem.instance.GetLocation(locationHash);
            if (!ShippingPortRestoration.IsPortLocation(location)) continue;
            ports++;
            if (!markers.TryGetValue(locationHash, out Marker? marker))
                markers[locationHash] = marker = ReadMarker(location);
            if (marker == null) { unmarked++; continue; }

            Quaternion locationRotation = proxy.GetRotation();
            Vector3 position = proxy.GetPosition() + locationRotation * marker.Position;
            if (anchors.Exists(anchor => Vector3.Distance(anchor, position) < ExistingAnchorRadius)) { existing++; continue; }

            Quaternion rotation = locationRotation * marker.Rotation;
            // Same initialization as ZNetView.Awake, without loading the zone.
            ZDO created = ZDOMan.instance.CreateNewZDO(position, anchorHash);
            created.Persistent = anchorView.m_persistent;
            created.Type = anchorView.m_type;
            created.Distant = anchorView.m_distant;
            created.SetPrefab(anchorHash);
            created.SetRotation(rotation);
            anchors.Add(position);
            added++;
            PraetorisClientPlugin.Log.LogInfo(FormattableString.Invariant(
                $"Bounty NPC migration: added {BountyFeature.NpcAnchorPrefab} {created.m_uid} to {location.m_prefabName} at ({position.x:F1}, {position.y:F1}, {position.z:F1})."));
        }
        PraetorisClientPlugin.Log.LogInfo(
            $"Bounty NPC migration: ports={ports}, alreadyHadAnchor={existing}, added={added}, withoutAuthoredMarker={unmarked}.");
    }

    // Root-space marker transform, read the way ZoneSystem.SpawnLocation reads child transforms.
    private static Marker? ReadMarker(ZoneSystem.ZoneLocation location)
    {
        location.m_prefab.Load();
        try
        {
            GameObject asset = location.m_prefab.Asset;
            Transform root = asset.transform;
            Vector3 position = root.position;
            Quaternion rotation = root.rotation;
            root.SetPositionAndRotation(Vector3.zero, Quaternion.identity);
            try
            {
                List<Transform> found = new();
                foreach (Transform child in asset.GetComponentsInChildren<Transform>(true))
                {
                    string name = Utils.GetPrefabName(child.gameObject);
                    if (child != root && (name == BountyFeature.NpcAnchorPrefab || name == MarkerMock)) found.Add(child);
                }
                if (found.Count != 1)
                {
                    PraetorisClientPlugin.Log.LogWarning($"Bounty NPC migration: {location.m_prefabName} has {found.Count} authored bounty markers; expected 1. Its ports are skipped.");
                    return null;
                }
                if (found[0].GetComponent<ZNetView>() == null)
                    PraetorisClientPlugin.Log.LogWarning($"Bounty NPC migration: the {location.m_prefabName} marker is an unresolved mock. New ports of this layout will not get an anchor.");
                return new Marker { Position = found[0].position, Rotation = found[0].rotation };
            }
            finally { root.SetPositionAndRotation(position, rotation); }
        }
        finally { location.m_prefab.Release(); }
    }
}

[HarmonyPatch(typeof(ZoneSystem), "Start")]
internal static class BountyNpcMigrationStart
{
    // Run before other mods' postfixes: Rune_Magic's ZoneSystem.Start postfix throws
    // on the Season 8 server, and Harmony then skips every later postfix.
    [HarmonyPriority(Priority.First)]
    private static void Postfix(ZoneSystem __instance)
    {
        if (ZNet.instance != null && ZNet.instance.IsServer())
            __instance.StartCoroutine(BountyNpcMigration.RunAfterLocationSetup());
    }
}
