#nullable disable
using System.Collections.Generic;
using UnityEngine;

namespace ValheimEncounters
{
    internal static class StoneSettle
    {
        internal const float ClearRadius = 5f;
        internal const float LargeSize = 20f;
        private const float MaxSlope = 35f;
        private const float MaxFireStep = 2f;
        private static readonly Vector3 StoneBox = new Vector3(2f, 1.5f, 2f);
        private static readonly Vector3 FireBox = new Vector3(1f, 1f, 1f);
        internal const float FrontDepth = 3f;
        private const float FrontMaxRise = 1.5f;
        private static readonly float[] ArenaScales = { 0.75f, 1f, 1.25f, 1.5f };

        private static int groundMask, solidMask, overheadMask;

        internal struct Input
        {
            internal Vector3 Center;
            internal float Inner, Outer;
            internal string Location;
            internal float BaseArena;
            internal Quaternion Fallback;
        }

        internal class Candidate
        {
            internal Vector3 Spot, Fire;
            internal Quaternion Rot;
            internal bool Rejected;
            internal string Why = "";
            internal float Score;
            internal int Blocked, Overhead, Front;
            internal float Slope, FireStep, Rise;
            internal int Ring;
        }

        internal class Result
        {
            internal Vector3 Spot;
            internal Quaternion Rot;
            internal float ArenaRadius;
            internal int OpenLevel;
            internal Candidate Best;
            internal readonly List<Candidate> All = new List<Candidate>();
            internal readonly List<float> Rings = new List<float>();
        }

        private static void Masks()
        {
            if (groundMask != 0) { return; }
            groundMask = LayerMask.GetMask("terrain");
            solidMask = LayerMask.GetMask("Default", "static_solid", "Default_small", "piece", "vehicle");
            overheadMask = LayerMask.GetMask("Default", "static_solid", "Default_small", "piece", "vehicle", "terrain");
        }

        internal static Result Choose(Input input)
        {
            Masks();
            Result result = new Result();
            Vector3 c = input.Center;

            float inner = Mathf.Max(input.Inner, 4f);
            float outer = Mathf.Max(input.Outer, inner);
            bool large = Mathf.Max(inner, outer) >= LargeSize;
            result.Rings.Add(inner + 4f);
            result.Rings.Add(inner + 9f);
            if (large)
            {
                result.Rings.Add(Mathf.Max(inner + 14f, (inner + outer) * 0.5f + 4f));
                result.Rings.Add(outer + 4f);
            }
            result.Rings.Sort();

            for (int ring = 0; ring < result.Rings.Count; ring++)
            {
                float r = Mathf.Min(result.Rings[ring], 70f);
                int points = Mathf.Clamp(Mathf.CeilToInt(2f * Mathf.PI * r / 8f), 8, 24);
                float start = ring * 0.5f * (360f / points);
                for (int i = 0; i < points; i++)
                {
                    float angle = start + i * (360f / points);
                    Vector3 probe = c + Quaternion.Euler(0f, angle, 0f) * Vector3.forward * r;
                    Candidate cand = Evaluate(probe, c, ring);
                    result.All.Add(cand);
                }
            }

            List<Candidate> ok = result.All.FindAll(x => !x.Rejected);
            ok.Sort((a, b) => a.Score.CompareTo(b.Score));
            if (large)
            {
                for (int i = 0; i < Mathf.Min(4, ok.Count); i++)
                {
                    int level = OpenLevel(ok[i].Spot, input.BaseArena, out _);
                    ok[i].Score -= level * 1.5f;
                }
                ok.Sort((a, b) => a.Score.CompareTo(b.Score));
            }
            result.Best = ok.Count > 0 ? ok[0] : null;

            if (result.Best == null) { return result; }

            result.Spot = result.Best.Spot;
            result.Rot = result.Best.Rot;
            result.OpenLevel = OpenLevel(result.Spot, input.BaseArena, out result.ArenaRadius);
            return result;
        }

        private static Candidate Evaluate(Vector3 probe, Vector3 center, int ring)
        {
            Candidate cand = new Candidate { Ring = ring };
            if (!Ground(probe, out Vector3 spot, out Vector3 normal)) { cand.Spot = probe; cand.Rejected = true; cand.Why = "no ground"; return cand; }
            cand.Spot = spot;
            if (spot.y < ZoneSystem.instance.m_waterLevel + 0.3f) { cand.Rejected = true; cand.Why = "water"; return cand; }
            cand.Slope = Vector3.Angle(normal, Vector3.up);
            if (cand.Slope > MaxSlope) { cand.Rejected = true; cand.Why = "steep"; return cand; }

            cand.Rot = EncounterPlacement.FacingCenter(spot, center, Quaternion.identity);
            Vector3 fireProbe = EncounterArena.FireSpot(spot, cand.Rot);
            if (!Ground(fireProbe, out Vector3 fire, out _)) { cand.Rejected = true; cand.Why = "no fire ground"; return cand; }
            cand.Fire = fire;
            cand.FireStep = Mathf.Abs(fire.y - spot.y);
            if (cand.FireStep > MaxFireStep) { cand.Rejected = true; cand.Why = "fire step"; return cand; }
            if (fire.y < ZoneSystem.instance.m_waterLevel + 0.3f) { cand.Rejected = true; cand.Why = "fire in water"; return cand; }

            cand.Blocked = Blocked(spot + Vector3.up * (StoneBox.y + 0.1f), StoneBox, cand.Rot)
                         + Blocked(fire + Vector3.up * (FireBox.y + 0.1f), FireBox, cand.Rot);
            cand.Overhead = Overhead(spot, spot) + Overhead(fire, spot);
            cand.Front = Front(spot, cand.Rot);
            cand.Rise = Mathf.Abs(spot.y - center.y);

            cand.Score = cand.Blocked * 10f
                       + cand.Front * 10f
                       + cand.Overhead
                       + cand.Slope / 10f
                       + cand.FireStep * 2f
                       + Mathf.Max(0f, cand.Rise - 3f)
                       + ring * 0.5f;
            return cand;
        }

        internal static bool Ground(Vector3 probe, out Vector3 spot, out Vector3 normal)
        {
            Masks();
            if (Physics.Raycast(probe + Vector3.up * 80f, Vector3.down, out RaycastHit hit, 250f, groundMask))
            {
                spot = hit.point;
                normal = hit.normal;
                return true;
            }
            spot = probe;
            normal = Vector3.up;
            return false;
        }

        private static int Blocked(Vector3 center, Vector3 half, Quaternion rot)
        {
            int blocked = 0;
            foreach (Collider col in Physics.OverlapBox(center, half, rot, solidMask))
            {
                if (col.GetComponentInParent<Character>() != null) { continue; }
                Component d = col.GetComponentInParent<IDestructible>() as Component;
                if (d != null && EncounterArena.ClearableNature(d, includeOurRewards: true)) { continue; }
                blocked++;
            }
            return blocked;
        }

        private static int Overhead(Vector3 point, Vector3 stone)
        {
            int score = 0;
            if (Physics.Raycast(point + Vector3.up * 0.3f, Vector3.up, out RaycastHit hit, 30f, overheadMask))
            {
                Component d = hit.collider.GetComponentInParent<IDestructible>() as Component;
                bool clearable = d != null && EncounterArena.ClearableNature(d, includeOurRewards: true)
                                 && (d is TreeBase || Utils.DistanceXZ(d.transform.position, stone) <= ClearRadius);
                score += clearable ? 1 : 8;
            }

            HashSet<Component> seen = new HashSet<Component>();
            foreach (Collider col in Physics.OverlapSphere(point, 12f, solidMask))
            {
                Component d = col.GetComponentInParent<IDestructible>() as Component;
                if (d == null || !seen.Add(d) || !(d is TreeBase || d is MineRock || d is MineRock5 || d is Destructible)) { continue; }
                if (d.GetComponentInParent<Character>() != null) { continue; }
                if (!Covers(d, point)) { continue; }
                bool clearable = EncounterArena.ClearableNature(d, includeOurRewards: true)
                                 && (d is TreeBase || Utils.DistanceXZ(d.transform.position, stone) <= ClearRadius);
                score += clearable ? 1 : 6;
            }
            return score;
        }

        private static int Front(Vector3 spot, Quaternion rot)
        {
            Vector3 face = rot * Vector3.back;
            int count = Blocked(spot + face * (0.5f + FrontDepth / 2f) + Vector3.up * 1.35f, new Vector3(1f, 1.25f, FrontDepth / 2f), rot);
            for (float d = 1f; d <= FrontDepth + 0.01f; d += 1f)
            {
                if (Ground(spot + face * d, out Vector3 g, out _) && g.y - spot.y > FrontMaxRise) { count++; break; }
            }
            return count;
        }

        internal static List<TreeBase> CanopyTrees(Vector3 stone, Vector3 fire)
        {
            Masks();
            List<TreeBase> trees = new List<TreeBase>();
            foreach (Vector3 point in new[] { stone, fire })
            {
                foreach (Collider col in Physics.OverlapSphere(point, 14f, solidMask))
                {
                    TreeBase tree = col.GetComponentInParent<TreeBase>();
                    if (tree == null || trees.Contains(tree) || !EncounterArena.ClearableNature(tree, includeOurRewards: true)) { continue; }
                    if (Covers(tree, point)) { trees.Add(tree); }
                }
            }
            return trees;
        }

        private static bool Covers(Component obj, Vector3 point)
        {
            Renderer[] renderers = obj.GetComponentsInChildren<Renderer>();
            if (renderers.Length == 0) { return false; }
            Bounds b = renderers[0].bounds;
            for (int i = 1; i < renderers.Length; i++) { b.Encapsulate(renderers[i].bounds); }
            if (b.max.y < point.y + 2.5f) { return false; }
            if (Utils.DistanceXZ(obj.transform.position, point) < 0.8f) { return false; }
            return point.x > b.min.x + 0.3f && point.x < b.max.x - 0.3f && point.z > b.min.z + 0.3f && point.z < b.max.z - 0.3f;
        }

        internal static int OpenLevel(Vector3 spot, float baseArena, out float radius)
        {
            Masks();
            int level = 0;
            radius = baseArena * ArenaScales[0];
            for (int i = 0; i < ArenaScales.Length; i++)
            {
                float r = baseArena * ArenaScales[i];
                int points = Mathf.Clamp(Mathf.CeilToInt(2f * Mathf.PI * r / 4f), 12, 36);
                int good = 0;
                for (int p = 0; p < points; p++)
                {
                    Vector3 probe = spot + Quaternion.Euler(0f, p * 360f / points, 0f) * Vector3.forward * r;
                    if (!Ground(probe, out Vector3 g, out _)) { continue; }
                    if (g.y < ZoneSystem.instance.m_waterLevel || Mathf.Abs(g.y - spot.y) > 4f) { continue; }
                    if (Blocked(g + Vector3.up * 1.6f, new Vector3(0.6f, 1.5f, 0.6f), Quaternion.identity) > 0) { continue; }
                    good++;
                }
                if (good < points * 0.8f) { break; }
                level = i;
                radius = r;
            }
            return level;
        }
    }
}
