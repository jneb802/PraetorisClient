#nullable disable
using System.Collections.Generic;
using HarmonyLib;
using UnityEngine;

namespace ValheimEncounters
{
    internal static class ArenaTerrain
    {
        private const float GameLimit = 8f;

        private static readonly AccessTools.FieldRef<TerrainComp, bool> Initialized = AccessTools.FieldRefAccess<TerrainComp, bool>("m_initialized");
        private static readonly AccessTools.FieldRef<TerrainComp, int> Width = AccessTools.FieldRefAccess<TerrainComp, int>("m_width");
        private static readonly AccessTools.FieldRef<TerrainComp, int> Operations = AccessTools.FieldRefAccess<TerrainComp, int>("m_operations");
        private static readonly AccessTools.FieldRef<TerrainComp, bool[]> Modified = AccessTools.FieldRefAccess<TerrainComp, bool[]>("m_modifiedHeight");
        private static readonly AccessTools.FieldRef<TerrainComp, float[]> Level = AccessTools.FieldRefAccess<TerrainComp, float[]>("m_levelDelta");
        private static readonly AccessTools.FieldRef<TerrainComp, float[]> Smooth = AccessTools.FieldRefAccess<TerrainComp, float[]>("m_smoothDelta");
        private static readonly AccessTools.FieldRef<TerrainComp, Heightmap> Hmap = AccessTools.FieldRefAccess<TerrainComp, Heightmap>("m_hmap");
        private static readonly AccessTools.FieldRef<TerrainComp, Vector3> LastOpPoint = AccessTools.FieldRefAccess<TerrainComp, Vector3>("m_lastOpPoint");
        private static readonly AccessTools.FieldRef<TerrainComp, float> LastOpRadius = AccessTools.FieldRefAccess<TerrainComp, float>("m_lastOpRadius");
        private static readonly AccessTools.FieldRef<Heightmap, List<float>> Heights = AccessTools.FieldRefAccess<Heightmap, List<float>>("m_heights");
        private static readonly System.Reflection.MethodInfo SaveMethod = AccessTools.Method(typeof(TerrainComp), "Save");

        internal static byte[] Flatten(Vector3 center, float radius, float blend, float maxChange, IEnumerable<GameObject> loose)
        {
            List<TerrainComp> compilers = Compilers(center, radius);
            if (compilers.Count == 0) { return null; }
            float target = ZoneSystem.instance.GetGroundHeight(center);
            float inner = Mathf.Max(0f, radius - Mathf.Max(0.01f, blend));
            maxChange = Mathf.Min(Mathf.Max(0f, maxChange), GameLimit);

            ZPackage copy = new ZPackage();
            copy.Write(compilers.Count);
            var changes = new Dictionary<(TerrainComp, int), float>();
            foreach (TerrainComp comp in compilers)
            {
                Heightmap hmap = Hmap(comp);
                List<float> heights = Heights(hmap);
                int pitch = Width(comp) + 1;
                var points = new List<int>();
                for (int z = 0; z < pitch; z++)
                {
                    for (int x = 0; x < pitch; x++)
                    {
                        float d = Utils.DistanceXZ(center, Vertex(hmap, x, z));
                        if (d > radius) { continue; }
                        int i = z * pitch + x;
                        if (i < heights.Count) { points.Add(i); }
                    }
                }
                copy.Write(comp.transform.position);
                copy.Write(points.Count);
                foreach (int i in points)
                {
                    copy.Write(i);
                    copy.Write(Modified(comp)[i]);
                    copy.Write(Level(comp)[i]);
                    copy.Write(Smooth(comp)[i]);

                    float d = Utils.DistanceXZ(center, Vertex(hmap, i % pitch, i / pitch));
                    float t = d <= inner ? 1f : Mathf.Clamp01((radius - d) / (radius - inner));
                    float change = Mathf.Clamp(t * (target - heights[i]), -maxChange, maxChange);
                    float before = Level(comp)[i];
                    Level(comp)[i] = Mathf.Clamp(before + change, -GameLimit, GameLimit);
                    Modified(comp)[i] = true;
                    changes[(comp, i)] = Level(comp)[i] - before;
                }
                Save(comp);
            }
            MoveWithGround(loose, changes);
            ClutterSystem.instance?.ResetGrass(center, radius);
            return copy.GetArray();
        }

        internal static bool Restore(byte[] data, Vector3 center, float radius, IEnumerable<GameObject> loose)
        {
            if (data == null || data.Length == 0) { return true; }
            ZPackage copy = new ZPackage(data);
            int count = copy.ReadInt();
            var pending = new List<(TerrainComp comp, List<(int i, bool mod, float level, float smooth)> points)>();
            for (int c = 0; c < count; c++)
            {
                Vector3 at = copy.ReadVector3();
                int n = copy.ReadInt();
                var points = new List<(int, bool, float, float)>(n);
                for (int p = 0; p < n; p++) { points.Add((copy.ReadInt(), copy.ReadBool(), copy.ReadSingle(), copy.ReadSingle())); }
                TerrainComp comp = TerrainComp.FindTerrainCompiler(at);
                if (comp == null || !Initialized(comp)) { return false; }
                pending.Add((comp, points));
            }

            var changes = new Dictionary<(TerrainComp, int), float>();
            foreach (var (comp, points) in pending)
            {
                foreach (var (i, mod, level, smooth) in points)
                {
                    if (i >= Level(comp).Length) { continue; }
                    changes[(comp, i)] = level - Level(comp)[i];
                    Modified(comp)[i] = mod;
                    Level(comp)[i] = level;
                    Smooth(comp)[i] = smooth;
                }
                Save(comp);
            }
            MoveWithGround(loose, changes);
            ClutterSystem.instance?.ResetGrass(center, radius);
            return true;
        }

        private static List<TerrainComp> Compilers(Vector3 center, float radius)
        {
            var maps = new List<Heightmap>();
            Heightmap.FindHeightmap(center, radius + 1f, maps);
            var result = new List<TerrainComp>();
            foreach (Heightmap hmap in maps)
            {
                if (hmap == null || hmap.IsDistantLod) { continue; }
                TerrainComp comp = hmap.GetAndCreateTerrainCompiler();
                if (comp != null && Initialized(comp) && !result.Contains(comp)) { result.Add(comp); }
            }
            return result;
        }

        private static Vector3 Vertex(Heightmap hmap, int x, int z)
        {
            Vector3 v = hmap.transform.position;
            v.x += (x - hmap.m_width / 2) * hmap.m_scale;
            v.z += (z - hmap.m_width / 2) * hmap.m_scale;
            return v;
        }

        private static void Save(TerrainComp comp)
        {
            comp.GetComponent<ZNetView>()?.ClaimOwnership();
            Operations(comp)++;
            LastOpPoint(comp) = Vector3.zero;
            LastOpRadius(comp) = 0f;
            SaveMethod.Invoke(comp, new object[] { false });
            Hmap(comp).Poke();
        }

        private static void MoveWithGround(IEnumerable<GameObject> loose, Dictionary<(TerrainComp, int), float> changes)
        {
            if (loose == null) { return; }
            foreach (GameObject go in loose)
            {
                if (go == null) { continue; }
                Vector3 pos = go.transform.position;
                TerrainComp comp = TerrainComp.FindTerrainCompiler(pos);
                if (comp == null) { continue; }
                Heightmap hmap = Hmap(comp);
                int pitch = Width(comp) + 1;
                int x = Mathf.Clamp(Mathf.RoundToInt((pos.x - hmap.transform.position.x) / hmap.m_scale) + hmap.m_width / 2, 0, pitch - 1);
                int z = Mathf.Clamp(Mathf.RoundToInt((pos.z - hmap.transform.position.z) / hmap.m_scale) + hmap.m_width / 2, 0, pitch - 1);
                if (!changes.TryGetValue((comp, z * pitch + x), out float dy) || Mathf.Abs(dy) < 0.01f) { continue; }

                ZNetView view = go.GetComponent<ZNetView>();
                if (view != null && view.IsValid()) { view.ClaimOwnership(); }
                pos.y += dy;
                go.transform.position = pos;
                Rigidbody body = go.GetComponent<Rigidbody>();
                if (body != null) { body.position = pos; body.velocity = Vector3.zero; }
                if (view != null && view.IsValid()) { view.GetZDO().SetPosition(pos); }
            }
        }
    }
}
