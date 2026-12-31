#nullable disable
using System.Collections.Generic;
using System.Linq;
using HarmonyLib;
using SoftReferenceableAssets;
using UnityEngine;

namespace ValheimEncounters
{
    internal static class SkyBuild
    {
        private static readonly HashSet<string> Stripped = new HashSet<string>
        {
            "ZNetView", "ZSyncTransform", "ZSyncAnimation", "TerrainModifier", "Location", "LocationProxy", "DungeonGenerator",
            "Room", "RoomConnection", "Teleport", "RandomSpawn", "RandomObject", "Destructible", "MineRock", "MineRock5",
            "WearNTear", "StaticPhysics", "Piece", "Pickable", "PickableItem", "Fireplace", "Container", "RuneStone",
            "EncounterStone", "SpawnArea", "CreatureSpawner", "OfferingBowl", "Vegvisir", "ItemDrop", "Fish", "Rigidbody",
            "DropOnDestroyed", "CinderSpawner", "Beehive", "Ship", "Door", "Bed"
        };

        internal static GameObject LoadRoom(string name, out DungeonDB.RoomData data)
        {
            data = DungeonDB.instance != null ? DungeonDB.instance.GetRoom(name.GetStableHashCode()) : null;
            if (data == null) { Jotunn.Logger.LogWarning($"[Sky] no dungeon room named '{name}'"); return null; }
            data.m_prefab.Load();
            return data.m_prefab.Asset;
        }

        internal static GameObject LoadLocation(string name, out SoftReference<GameObject> reference)
        {
            reference = default;
            ZoneSystem.ZoneLocation location = ZoneSystem.instance != null ? ZoneSystem.instance.m_locations.FirstOrDefault(l => l != null && l.m_prefabName == name) : null;
            if (location == null) { Jotunn.Logger.LogWarning($"[Sky] no location named '{name}'"); return null; }
            reference = location.m_prefab;
            reference.Load();
            return reference.Asset;
        }

        internal static GameObject LocalCopy(GameObject source, Vector3 pos, Quaternion rot, float scale, string name)
        {
            GameObject holder = new GameObject("VE_hold");
            holder.SetActive(false);
            GameObject copy = Object.Instantiate(source, holder.transform);
            copy.name = name;

            foreach (ZNetView view in copy.GetComponentsInChildren<ZNetView>(true))
            {
                if (view != null && view.gameObject != copy) { Object.DestroyImmediate(view.gameObject); }
            }
            Strip(copy);

            copy.transform.SetParent(null, false);
            copy.transform.SetPositionAndRotation(pos, rot);
            copy.transform.localScale = Vector3.one * scale;
            Object.Destroy(holder);
            copy.SetActive(true);
            return copy;
        }

        private static readonly Color RuneBlue = new Color(0.25f, 0.55f, 1f);

        internal static void GlowBlue(GameObject go)
        {
            foreach (Renderer r in go.GetComponentsInChildren<Renderer>(true))
            {
                Material[] mats = r.materials;
                foreach (Material m in mats)
                {
                    if (m == null || !m.HasProperty("_EmissionColor")) { continue; }
                    Color glow = m.GetColor("_EmissionColor");
                    float strength = Mathf.Max(glow.r, glow.g, glow.b);
                    if (strength > 0f) { m.SetColor("_EmissionColor", RuneBlue * strength); }
                }
                r.materials = mats;
            }
            foreach (Light light in go.GetComponentsInChildren<Light>(true)) { light.color = RuneBlue; }
        }

        internal static void Strip(GameObject go)
        {
            for (int pass = 0; pass < 3; pass++)
            {
                foreach (Component c in go.GetComponentsInChildren<Component>(true))
                {
                    if (c != null && Stripped.Contains(c.GetType().Name)) { Object.DestroyImmediate(c); }
                }
            }
        }

        private static readonly string[] GroundRocks = { "rock2_mountain", "rocks", "rocks2", "levelterrain", "levelterrain2" };

        internal static GameObject Door(GameObject location, Vector3 pos, Quaternion rot, float scale, EncounterStone stone, bool up, bool bare = false)
        {
            GameObject door = LocalCopy(location, pos, rot, scale, up ? "VE_SkyDoor_ground" : "VE_SkyDoor_sky");
            Transform interior = door.transform.Find("Interior");
            if (interior != null) { Object.Destroy(interior.gameObject); }
            Transform exterior = door.transform.Find("exterior");
            if (bare && exterior != null)
            {
                foreach (string name in GroundRocks)
                {
                    Transform rock = exterior.Find(name);
                    if (rock != null) { Object.Destroy(rock.gameObject); }
                }
            }

            Transform gateway = door.transform.Find("Gateway");
            if (gateway == null) { Jotunn.Logger.LogWarning("[Sky] the door location has no Gateway"); return door; }
            SkyDoor sky = gateway.gameObject.AddComponent<SkyDoor>();
            sky.Stone = stone;
            sky.Up = up;
            return door;
        }

        internal const string CaveKeyName = "VE_sky_cave";
        private static readonly int CaveKey = CaveKeyName.GetStableHashCode();

        internal static Vector3 CaveOf(ZDO zdo) => zdo.GetVec3(CaveKey, Vector3.zero);

        internal static List<ZDOID> SpawnNetworked(GameObject room, Vector3 pos, Quaternion rot, Vector3 stone)
        {
            List<ZDOID> ids = new List<ZDOID>();
            Vector3 origin = room.transform.position;
            Quaternion inverse = Quaternion.Inverse(room.transform.rotation);
            foreach (ZNetView view in room.GetComponentsInChildren<ZNetView>(false))
            {
                if (view == null || !view.gameObject.activeSelf || view.gameObject == room) { continue; }
                if (view.GetComponent<SpawnArea>() != null || view.GetComponent<TriggerSpawner>() != null) { continue; }
                if (ZNetScene.instance == null || ZNetScene.instance.GetPrefab(Utils.GetPrefabName(view.gameObject.name)) == null) { continue; }
                Vector3 at = pos + rot * (inverse * (view.transform.position - origin));
                Quaternion turn = rot * (inverse * view.transform.rotation);
                GameObject go = Object.Instantiate(view.gameObject, at, turn);
                ZNetView spawned = go.GetComponent<ZNetView>();
                if (spawned != null && spawned.GetZDO() != null)
                {
                    spawned.GetZDO().Set(CaveKey, stone);
                    ids.Add(spawned.GetZDO().m_uid);
                }
            }
            return ids;
        }

        [HarmonyPatch(typeof(CreatureSpawner), nameof(CreatureSpawner.UpdateSpawner))]
        private static class SpawnOnce
        {
            [HarmonyPrefix]
            private static bool Prefix(CreatureSpawner __instance)
            {
                ZDO zdo = __instance.m_nview != null ? __instance.m_nview.GetZDO() : null;
                return zdo == null || zdo.GetConnectionType() != ZDOExtraData.ConnectionType.Spawned || CaveOf(zdo) == Vector3.zero;
            }
        }

        [HarmonyPatch(typeof(CreatureSpawner), nameof(CreatureSpawner.Spawn))]
        private static class MarkSpawned
        {
            [HarmonyPostfix]
            private static void Postfix(CreatureSpawner __instance, ZNetView __result)
            {
                ZDO from = __instance.m_nview != null ? __instance.m_nview.GetZDO() : null;
                ZDO to = __result != null ? __result.GetZDO() : null;
                if (from == null || to == null) { return; }
                Vector3 cave = CaveOf(from);
                if (cave != Vector3.zero) { to.Set(CaveKey, cave); }
            }
        }

        internal static bool Stack(GameObject below, Vector3 pos, Quaternion rot, GameObject room, out Vector3 at, out Quaternion turn)
        {
            at = pos; turn = rot;
            RoomConnection top = below.GetComponentsInChildren<RoomConnection>(true).OrderByDescending(c => c.transform.localPosition.y).FirstOrDefault();
            RoomConnection bottom = room.GetComponentsInChildren<RoomConnection>(true).OrderBy(c => c.transform.localPosition.y).FirstOrDefault();
            if (top == null || bottom == null) { return false; }
            Vector3 joinPos = pos + rot * top.transform.localPosition;
            Quaternion joinRot = rot * top.transform.localRotation * Quaternion.Euler(0f, 180f, 0f);
            turn = joinRot * Quaternion.Inverse(bottom.transform.localRotation);
            at = joinPos - turn * bottom.transform.localPosition;
            return true;
        }

        internal static Vector3 Floor(Vector3 from, float depth, float fallback)
        {
            float best = float.NegativeInfinity;
            foreach (RaycastHit hit in Physics.RaycastAll(from, Vector3.down, depth))
            {
                if (hit.collider == null || hit.collider.isTrigger) { continue; }
                if (hit.collider.GetComponentInParent<Character>() != null) { continue; }
                if (hit.point.y > best) { best = hit.point.y; }
            }
            return new Vector3(from.x, best > float.NegativeInfinity ? best : fallback, from.z);
        }
    }
}
