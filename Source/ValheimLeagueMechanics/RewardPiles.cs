#nullable disable
using System.Collections.Generic;
using UnityEngine;

namespace ValheimEncounters
{
    internal static class RewardPiles
    {
        internal const int Tier20 = 1;
        internal const int Tier50 = 2;

        internal const float Threshold20 = 0.2f;
        internal const float Threshold50 = 0.5f;

        private const float RingClearance = 1.5f;
        private const float StoneClearance = 2.5f;
        private const float FireClearance = 1.5f;
        private const float NextToTree = 1.8f;

        private static readonly Dictionary<int, KeyValuePair<float, float>> sizes = new Dictionary<int, KeyValuePair<float, float>>();

        internal static void NoteSize(GameObject prefab)
        {
            MeshFilter mesh = prefab.GetComponent<MeshFilter>();
            if (mesh == null || mesh.sharedMesh == null) { return; }
            Bounds b = mesh.sharedMesh.bounds;
            Vector3 scale = prefab.transform.localScale;
            sizes[prefab.name.GetStableHashCode()] = new KeyValuePair<float, float>(Mathf.Max(b.extents.x * scale.x, b.extents.z * scale.z), b.max.y * scale.y);
        }

        private static float RadiusOf(GameObject prefab)
        {
            return sizes.TryGetValue(prefab.name.GetStableHashCode(), out KeyValuePair<float, float> size) ? size.Key : 0f;
        }

        internal static float DepthOf(int prefabHash)
        {
            return sizes.TryGetValue(prefabHash, out KeyValuePair<float, float> size) ? Mathf.Max(RiseDepth, size.Value + 0.3f) : RiseDepth;
        }

        internal static List<ZDOID> SpawnInArena(string prefabName, int count, Vector3 center, float arenaRadius, Vector3? fire, List<KeyValuePair<Vector3, float>> keepClear = null)
        {
            List<ZDOID> ids = new List<ZDOID>();
            GameObject prefab = ZNetScene.instance != null ? ZNetScene.instance.GetPrefab(prefabName) : null;
            if (prefab == null || ZoneSystem.instance == null) { return ids; }

            float size = RadiusOf(prefab);
            float minR = StoneClearance + size;
            float maxR = Mathf.Max(minR + 0.5f, arenaRadius - RingClearance - size);
            for (int i = 0; i < count; i++)
            {
                Vector3 spot = center;
                bool clear = false;
                for (int attempt = 0; attempt < 30; attempt++)
                {
                    float r = Mathf.Sqrt(Random.Range(minR * minR, maxR * maxR));
                    float a = Random.Range(0f, 2f * Mathf.PI);
                    spot = center + new Vector3(Mathf.Cos(a) * r, 0f, Mathf.Sin(a) * r);
                    if (fire.HasValue && Flat(spot - fire.Value) < FireClearance + size) { continue; }
                    if (keepClear != null && keepClear.Exists(c => Flat(spot - c.Key) < c.Value)) { continue; }
                    if (size > 0f && attempt < 25 && Player.IsPlayerInRange(spot, size + 1f)) { continue; }
                    clear = true;
                    break;
                }
                if (!clear && keepClear != null) { continue; }
                ZDOID id = Spawn(prefab, spot);
                if (id != ZDOID.None) { ids.Add(id); }
            }
            return ids;
        }

        internal static ZDOID SpawnNextTo(string prefabName, Vector3 tree, Vector3 front, Vector3? fire)
        {
            GameObject prefab = ZNetScene.instance != null ? ZNetScene.instance.GetPrefab(prefabName) : null;
            if (prefab == null) { return ZDOID.None; }
            float size = RadiusOf(prefab);
            Vector3 spot = tree;
            for (int attempt = 0; attempt < 30; attempt++)
            {
                float a = Random.Range(0f, 2f * Mathf.PI);
                Vector3 side = new Vector3(Mathf.Cos(a), 0f, Mathf.Sin(a));
                spot = tree + side * (NextToTree + size);
                if (size <= 0f) { break; }
                if (Vector3.Dot(side, front) > 0f || Player.IsPlayerInRange(spot, size + 1f)) { continue; }
                if (fire.HasValue && Flat(spot - fire.Value) < FireClearance + size) { continue; }
                break;
            }
            return Spawn(prefab, spot);
        }

        internal const float RiseDepth = 2.5f;
        internal const float RiseSeconds = 1.5f;

        private static ZDOID Spawn(GameObject prefab, Vector3 spot)
        {
            spot.y = ZoneSystem.instance.GetGroundHeight(spot) - DepthOf(prefab.name.GetStableHashCode());
            GameObject pile = Object.Instantiate(prefab, spot, Quaternion.Euler(0f, Random.Range(0f, 360f), 0f));
            ZNetView view = pile.GetComponent<ZNetView>();
            return view != null && view.GetZDO() != null ? view.GetZDO().m_uid : ZDOID.None;
        }

        private static float Flat(Vector3 v)
        {
            v.y = 0f;
            return v.magnitude;
        }
    }
}
