#nullable disable
using System.Collections.Generic;
using System.Text;
using UnityEngine;

namespace ValheimEncounters
{
    internal static class PlacementScanner
    {
        internal const float IntervalSeconds = 5f;
        private const int ZoneRadius = 1;
        private const float ExistingStoneRange = 48f;
        private const float DeepWater = 4f;

        internal const int DefaultQuota = 12;
        internal static readonly Dictionary<Heightmap.Biome, int> quota = new Dictionary<Heightmap.Biome, int>();

        private static readonly Dictionary<Vector2s, string> lastOutcome = new Dictionary<Vector2s, string>();
        private static readonly List<Vector3> positions = new List<Vector3>();

        internal static void Reset() { lastOutcome.Clear(); quota.Clear(); }

        internal static int QuotaFor(Heightmap.Biome biome) { return quota.TryGetValue(biome, out int q) ? q : DefaultQuota; }

        internal static void Tick()
        {
            if (!StoneRegistry.Ready) { StoneRegistry.Tick(); }
            if (!Ready() || TestFlags.PauseScanner) { return; }
            positions.Clear();
            if (!ZNet.instance.IsDedicated() && Player.m_localPlayer != null) { positions.Add(ZNet.instance.GetReferencePosition()); }
            foreach (ZNetPeer peer in ZNet.instance.GetPeers()) { positions.Add(peer.GetRefPos()); }

            foreach (Vector3 pos in positions)
            {
                if (!OnLand(pos)) { continue; }
                Vector2s center = ZoneSystem.GetZone(pos);
                for (int x = -ZoneRadius; x <= ZoneRadius; x++)
                {
                    for (int y = -ZoneRadius; y <= ZoneRadius; y++)
                    {
                        Vector2s zone = new Vector2s(center.x + x, center.y + y);
                        string outcome = Evaluate(zone, place: true);
                        if (outcome == null) { continue; }
                        if (lastOutcome.TryGetValue(zone, out string last) && last == outcome) { continue; }
                        lastOutcome[zone] = outcome;
                        Jotunn.Logger.LogInfo($"[Gate] zone {zone.x},{zone.y}: {outcome}");
                    }
                }
            }
        }

        internal static string Report(Vector3 pos)
        {
            if (!Ready()) { return "not ready (server, world and stone list needed)"; }
            StringBuilder sb = new StringBuilder();
            sb.Append($"player on land: {OnLand(pos)} (ground {WorldGenerator.instance.GetHeight(pos.x, pos.z):0.0}, sea {ZoneSystem.instance.m_waterLevel:0.0})");
            Vector2s center = ZoneSystem.GetZone(pos);
            for (int x = -ZoneRadius; x <= ZoneRadius; x++)
            {
                for (int y = -ZoneRadius; y <= ZoneRadius; y++)
                {
                    Vector2s zone = new Vector2s(center.x + x, center.y + y);
                    string outcome = Evaluate(zone, place: false);
                    if (outcome != null) { sb.Append($"\nzone {zone.x},{zone.y}: {outcome}"); }
                }
            }
            return sb.ToString();
        }

        private static bool Ready()
        {
            return ZNet.instance != null && ZNet.instance.IsServer() && ZoneSystem.instance != null && ZDOMan.instance != null
                   && WorldGenerator.instance != null && EncounterPrefab.Prefab != null && StoneRegistry.Ready;
        }

        internal static bool OnLand(Vector3 pos)
        {
            return WorldGenerator.instance.GetHeight(pos.x, pos.z) > ZoneSystem.instance.m_waterLevel - DeepWater;
        }

        private static string Evaluate(Vector2s zone, bool place)
        {
            if (!ZoneSystem.instance.m_locationInstances.TryGetValue(zone, out ZoneSystem.LocationInstance inst)) { return null; }
            string name = EncounterPlacement.NameOf(inst.m_location);
            if (name == null) { return null; }
            Heightmap.Biome biome = WorldGenerator.instance.GetBiome(inst.m_position.x, inst.m_position.z);
            if (!LocationRules.Allowed(inst.m_location, name)) { return null; }
            EncounterDefinition def = EncounterDefinitions.ForBiome(biome);
            if (def == null) { return $"{name}: no stone for {biome}"; }

            if (!inst.m_placed) { return $"{name}: location not built yet"; }
            if (!ZoneSystem.instance.IsZoneReadyForType(zone, ZDO.ObjectType.Default)) { return $"{name}: location still loading"; }
            if (StoneLinks.StoneWithin(inst.m_position, ExistingStoneRange) != null) { return $"{name}: already has a stone"; }

            long wait = ZoneCooldowns.Remaining(zone);
            if (wait > 0 && !TestFlags.SkipCooldown) { return $"{name}: cooldown {wait / 3600f:0.00} h left"; }

            int used = StoneRegistry.UsableIn(biome);
            int max = QuotaFor(biome);
            if (used >= max) { return $"{name}: {biome} quota full ({used}/{max}), paused"; }

            if (!place) { return $"{name}: all gates pass, would place ({biome} {used}/{max})"; }
            if (Place(def, inst.m_position, inst.m_location, name, biome) == null) { return $"{name}: placing failed"; }
            ZoneCooldowns.MarkPlaced(zone);
            return $"{name}: placed pending stone at {inst.m_position} ({biome} {used + 1}/{max})";
        }

        internal static ZDO Place(EncounterDefinition def, Vector3 locationPos, ZoneSystem.ZoneLocation location, string locationName, Heightmap.Biome biome)
        {
            GameObject prefab = EncounterPrefab.Prefab;
            ZNetView proto = prefab.GetComponent<ZNetView>();
            if (proto == null) { return null; }
            ZDO zdo = ZDOMan.instance.CreateNewZDO(locationPos, EncounterPrefab.Hash);
            if (zdo == null) { return null; }
            zdo.Persistent = proto.m_persistent;
            zdo.Type = proto.m_type;
            zdo.Distant = proto.m_distant;
            zdo.SetPrefab(EncounterPrefab.Hash);
            zdo.SetPosition(locationPos);
            if (proto.m_syncInitialScale) { zdo.Set(ZDOVars.s_scaleScalarHash, prefab.transform.localScale.x); }
            zdo.Set(EncounterStone.EncounterKey, def.Location);
            zdo.Set(EncounterStone.PendingKey, true);
            zdo.Set(EncounterStone.LocationPosKey, locationPos);
            zdo.Set(EncounterStone.BiomeKey, (int)biome);
            zdo.Set(EncounterStone.LocationNameKey, locationName ?? string.Empty);
            zdo.Set(EncounterStone.LocationInnerKey, location != null ? location.m_interiorRadius : 0f);
            zdo.Set(EncounterStone.LocationOuterKey, location != null ? location.m_exteriorRadius : 0f);
            StoneRegistry.Register(zdo.m_uid);
            return zdo;
        }
    }
}
