#nullable disable
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;

namespace ValheimEncounters
{
    internal static class EncounterArena
    {
        internal const string LiftRpc = "VE_Lift";

        internal static int ClearArea(Vector3 center, float radius, float damage, int toolTier, bool includeOurRewards = false)
        {
            Vector3 bottom = center + Vector3.down * 5f;
            Vector3 top = center + Vector3.up * 30f;
            HashSet<object> done = new HashSet<object>();
            int hits = 0;
            float radiusSqr = radius * radius;

            foreach (Collider collider in Physics.OverlapCapsule(bottom, top, radius))
            {
                if (collider == null) { continue; }
                IDestructible target = collider.GetComponentInParent<IDestructible>();
                Component component = target as Component;
                if (component == null || !ClearableNature(component, includeOurRewards)) { continue; }

                Vector3 point = collider.bounds.center;
                Vector3 flat = point - center;
                flat.y = 0f;
                if (flat.sqrMagnitude > radiusSqr) { continue; }

                bool perPart = component is MineRock5 || component is MineRock;
                if (!done.Add(perPart ? (object)collider : component)) { continue; }

                Hit(target, collider, point, Vector3.down, damage, toolTier);
                hits++;
            }
            return hits;
        }

        internal static void Hit(IDestructible target, Collider collider, Vector3 point, Vector3 dir, float damage, int toolTier)
        {
            HitData hit = new HitData();
            hit.m_damage.m_chop = damage;
            hit.m_damage.m_pickaxe = damage;
            hit.m_damage.m_blunt = damage;
            hit.m_toolTier = (short)toolTier;
            hit.m_point = point;
            hit.m_dir = dir;
            hit.m_hitCollider = collider;
            target.Damage(hit);
        }

        internal static bool ClearableNature(Component component, bool includeOurRewards = false)
        {
            if (component.GetComponentInParent<Character>() != null) { return false; }
            if (component.GetComponentInParent<WearNTear>() != null || component.GetComponentInParent<Piece>() != null) { return false; }
            if (component.GetComponentInParent<ArenaPiece>() != null || component.GetComponentInParent<EncounterStone>() != null) { return false; }
            ZNetView view = component.GetComponentInParent<ZNetView>();
            if (view == null || !view.IsValid()) { return false; }
            return includeOurRewards || !Utils.GetPrefabName(view.gameObject).StartsWith("VE_", System.StringComparison.Ordinal);
        }

        internal static List<ZDOID> SpawnArena(EncounterDefinition def, Vector3 center, ZDOID stone)
        {
            List<ZDOID> ids = new List<ZDOID>();
            if (ZNetScene.instance == null || ZoneSystem.instance == null) return ids;

            float radius = def.ArenaRadius;
            List<float> rootAngles = SpawnSapRoots(def, center, ids, stone);

            if (rootAngles.Count == 0)
            {
                int count = Mathf.Max(def.ArenaTreeCount, Mathf.RoundToInt(2f * Mathf.PI * radius / Mathf.Max(0.5f, def.TreeSpacing)));
                float step = 2f * Mathf.PI / Mathf.Max(1, count);
                float treeStart = Random.Range(0f, 2f * Mathf.PI);
                for (int i = 0; i < count; i++) { SpawnTree(def, center, radius, treeStart + step * i, ids, stone); }
                SpawnOuterRings(def, center, ids, stone);
                return ids;
            }

            rootAngles.Sort();
            for (int i = 0; i < rootAngles.Count; i++)
            {
                float from = rootAngles[i];
                float to = i + 1 < rootAngles.Count ? rootAngles[i + 1] : rootAngles[0] + 2f * Mathf.PI;
                float arc = (to - from) * radius;
                float usable = arc - 2f * def.SapRootGapMargin;
                if (usable <= 0f) continue;

                int count = Mathf.Max(1, Mathf.RoundToInt(usable / Mathf.Max(1f, def.TreeSpacing)));
                for (int k = 0; k < count; k++)
                {
                    float along = def.SapRootGapMargin + usable * (k + 0.5f) / count;
                    SpawnTree(def, center, radius, from + along / radius, ids, stone);
                }
            }
            SpawnOuterRings(def, center, ids, stone);
            return ids;
        }

        private static List<float> SpawnSapRoots(EncounterDefinition def, Vector3 center, List<ZDOID> ids, ZDOID stone)
        {
            List<float> angles = new List<float>();
            if (def.SapRootPrefabs == null || def.SapRootPrefabs.Count == 0 || def.SapRootCount <= 0) return angles;

            List<GameObject> prefabs = def.SapRootPrefabs
                .Select(name => EncounterPrefab.ArenaTree(name))
                .Where(prefab => prefab != null)
                .ToList();
            if (prefabs.Count == 0)
            {
                Jotunn.Logger.LogWarning("None of the sap root prefabs were found: " + string.Join(", ", def.SapRootPrefabs.ToArray()));
                return angles;
            }

            float start = Random.Range(0f, 2f * Mathf.PI);
            for (int i = 0; i < def.SapRootCount; i++)
            {
                float angle = start + 2f * Mathf.PI * i / def.SapRootCount;
                Vector3 p = center + new Vector3(Mathf.Cos(angle), 0f, Mathf.Sin(angle)) * def.ArenaRadius;
                if (!Ground(def, p, out float ground)) continue;

                GameObject root = Object.Instantiate(prefabs[Random.Range(0, prefabs.Count)],
                    new Vector3(p.x, ground - def.SinkDepth, p.z), Quaternion.Euler(0f, 270f - angle * Mathf.Rad2Deg, 0f));
                ZNetView view = root.GetComponent<ZNetView>();
                if (view == null || view.GetZDO() == null) continue;

                ArenaPiece.Tag(view.GetZDO(), stone, center);
                ids.Add(view.GetZDO().m_uid);
                angles.Add(angle);
            }
            return angles;
        }

        private static void SpawnOuterRings(EncounterDefinition def, Vector3 center, List<ZDOID> ids, ZDOID stone)
        {
            float start = Random.Range(0f, 2f * Mathf.PI);
            for (int ring = 1; ring < def.ArenaRingCount; ring++)
            {
                float radius = def.ArenaRadius + ring * def.ArenaRingStep;
                int count = Mathf.Max(1, Mathf.RoundToInt(2f * Mathf.PI * radius / Mathf.Max(0.5f, def.TreeSpacing)));
                float step = 2f * Mathf.PI / count;
                for (int i = 0; i < count; i++) { SpawnTree(def, center, radius, start + step * i, ids, stone); }
            }
        }

        private static void SpawnTree(EncounterDefinition def, Vector3 center, float radius, float angle, List<ZDOID> ids, ZDOID stone)
        {
            if (def.ArenaTrees == null || def.ArenaTrees.Count == 0) { return; }

            Vector3 dir = new Vector3(Mathf.Cos(angle), 0f, Mathf.Sin(angle));
            Vector3 p = center + dir * radius;
            if (!Ground(def, p, out float ground)) { return; }

            GameObject prefab = EncounterPrefab.ArenaTree(def.ArenaTrees[Random.Range(0, def.ArenaTrees.Count)]);
            if (prefab == null) { return; }

            float lean = def.TreeLeanDegrees * Mathf.Deg2Rad;
            Vector3 tiltedUp = Vector3.up * Mathf.Cos(lean) - dir * Mathf.Sin(lean);
            Quaternion rot = Quaternion.FromToRotation(Vector3.up, tiltedUp) * Quaternion.Euler(0f, Random.Range(0f, 360f), 0f);

            GameObject tree = Object.Instantiate(prefab, new Vector3(p.x, ground - def.SinkDepth, p.z), rot);
            ZNetView view = tree.GetComponent<ZNetView>();
            if (view != null && view.GetZDO() != null) { ArenaPiece.Tag(view.GetZDO(), stone, center); ids.Add(view.GetZDO().m_uid); }
        }

        private static bool Ground(EncounterDefinition def, Vector3 p, out float ground)
        {
            ground = ZoneSystem.instance.GetGroundHeight(p);
            float lowest = def.ArenaWaterDepth > 0f
                ? ZoneSystem.instance.m_waterLevel - def.ArenaWaterDepth
                : ZoneSystem.instance.m_waterLevel + 0.5f;
            return ground >= lowest;
        }

        internal const float FireSide = 1.5f;
        internal const float FireFront = -1.5f;
        internal static Vector3 FireSpot(Vector3 stonePos, Quaternion stoneRot)
        {
            return stonePos + stoneRot * new Vector3(FireSide, 0f, FireFront);
        }

        internal static ZDOID SpawnFire(EncounterDefinition def, Transform stone, ZDOID stoneId, bool sunk = true)
        {
            GameObject prefab = EncounterPrefab.FirePrefab;
            if (prefab == null || ZoneSystem.instance == null) { return ZDOID.None; }

            Vector3 p = FireSpot(stone.position, stone.rotation);
            float ground = ZoneSystem.instance.GetGroundHeight(p);
            GameObject fire = Object.Instantiate(prefab, new Vector3(p.x, ground - (sunk ? def.SinkDepth : 0f), p.z), stone.rotation);

            ZNetView view = fire.GetComponent<ZNetView>();
            ZDO zdo = view != null ? view.GetZDO() : null;
            if (zdo == null) { return ZDOID.None; }

            ArenaPiece.Tag(zdo, stoneId, stone.position);
            return zdo.m_uid;
        }

        internal static void SinkAndRemove(ZDOID id, Vector3 position, float depth, float seconds)
        {
            Lift(new List<ZDOID> { id }, -depth, seconds, null, position);
            if (EncountersFeature.Runner != null) { EncountersFeature.Runner.StartCoroutine(RemoveAfter(id, seconds + 0.5f)); }
            else { Destroy(new List<ZDOID> { id }); }
        }

        private static IEnumerator RemoveAfter(ZDOID id, float seconds)
        {
            yield return new WaitForSeconds(seconds);
            Destroy(new List<ZDOID> { id });
        }

        internal static int SweepTagged(ZDOID stone, Vector3 center)
        {
            if (ZDOMan.instance == null) { return 0; }
            string tag = Encode(new List<ZDOID> { stone });
            List<ZDO> found = new List<ZDO>();
            Vector2s zone = ZoneSystem.GetZone(center);
            for (int dx = -1; dx <= 1; dx++)
            {
                for (int dz = -1; dz <= 1; dz++)
                {
                    sweepBuffer.Clear();
                    sweepVisited.Clear();
                    ZDOMan.instance.FindObjects(new Vector2s(zone.x + dx, zone.y + dz), sweepBuffer, sweepVisited);
                    foreach (ZDO zdo in sweepBuffer)
                    {
                        if (zdo != null && zdo.IsValid() && zdo.GetString(ArenaPiece.OwnerKey, string.Empty) == tag) { found.Add(zdo); }
                    }
                }
            }
            sweepBuffer.Clear();
            Destroy(found.Select(z => z.m_uid).ToList());
            return found.Count;
        }

        private static readonly List<ZDO> sweepBuffer = new List<ZDO>();
        private static readonly HashSet<ZoneSystem.SectorIndex> sweepVisited = new HashSet<ZoneSystem.SectorIndex>();

        internal static bool IsArenaTree(ZDOID id)
        {
            ZDO zdo = ZDOMan.instance != null ? ZDOMan.instance.GetZDO(id) : null;
            GameObject prefab = zdo != null && ZNetScene.instance != null ? ZNetScene.instance.GetPrefab(zdo.GetPrefab()) : null;
            return prefab != null && prefab.name.StartsWith(EncounterPrefab.ArenaTreePrefix, System.StringComparison.Ordinal);
        }

        internal static void Lift(List<ZDOID> ids, float deltaY, float seconds, string effect, Vector3 effectPos, float noCollideSeconds = 0f)
        {
            if (ZRoutedRpc.instance == null) { return; }

            ZPackage pkg = new ZPackage();
            pkg.Write(ids.Count);
            foreach (ZDOID id in ids) { pkg.Write(id); }
            pkg.Write(deltaY);
            pkg.Write(seconds);
            pkg.Write(effect ?? string.Empty);
            pkg.Write(effectPos);
            pkg.Write(noCollideSeconds);

            ZRoutedRpc.instance.InvokeRoutedRPC(ZRoutedRpc.Everybody, LiftRpc, pkg);
        }

        internal static void RPC_Lift(long sender, ZPackage pkg)
        {
            int count = pkg.ReadInt();
            List<ZDOID> ids = new List<ZDOID>(count);
            for (int i = 0; i < count; i++) { ids.Add(pkg.ReadZDOID()); }
            float deltaY = pkg.ReadSingle();
            float seconds = pkg.ReadSingle();
            string effect = pkg.ReadString();
            Vector3 effectPos = pkg.ReadVector3();
            float noCollideSeconds = pkg.ReadSingle();

            if (ZNetScene.instance == null || EncountersFeature.Runner == null) { return; }

            if (noCollideSeconds > 0f)
            {
                foreach (ZDOID id in ids)
                {
                    GameObject go = ZNetScene.instance.FindInstance(id);
                    if (go != null) { EncountersFeature.Runner.StartCoroutine(NoCollide(go, noCollideSeconds)); }
                }
            }

            if (effect.Length > 0) { Effects.PlaySound(effect, effectPos); }

            foreach (ZDOID id in ids)
            {
                GameObject go = ZNetScene.instance.FindInstance(id);
                if (go == null) { continue; }
                EncountersFeature.Runner.StartCoroutine(Move(go.transform, deltaY, seconds));
            }
        }

        internal static float SinkSteady(List<ZDOID> ids, float depth, float speed, List<float> ramps, float factor, Vector3 center, bool felled = false)
        {
            speed = Mathf.Max(0.1f, speed);
            factor = Mathf.Max(1f, factor);
            List<float> sorted = (ramps ?? new List<float>()).Where(t => t > 0f).OrderBy(t => t).ToList();
            float seconds = SecondsToSink(depth, speed, sorted, factor);
            if (ZRoutedRpc.instance == null || ids.Count == 0) { return seconds; }

            ZPackage pkg = new ZPackage();
            pkg.Write(ids.Count);
            foreach (ZDOID id in ids) { pkg.Write(id); }
            pkg.Write(depth);
            pkg.Write(speed);
            pkg.Write(sorted.Count);
            foreach (float t in sorted) { pkg.Write(t); }
            pkg.Write(factor);
            pkg.Write(center);
            pkg.Write(felled);
            ZRoutedRpc.instance.InvokeRoutedRPC(ZRoutedRpc.Everybody, SinkSteadyRpc, pkg);
            return seconds;
        }

        internal const string SinkSteadyRpc = "VE_SinkSteady";

        internal static void RPC_SinkSteady(long sender, ZPackage pkg)
        {
            int count = pkg.ReadInt();
            List<ZDOID> ids = new List<ZDOID>(count);
            for (int i = 0; i < count; i++) { ids.Add(pkg.ReadZDOID()); }
            float depth = pkg.ReadSingle();
            float speed = pkg.ReadSingle();
            int rampCount = pkg.ReadInt();
            List<float> ramps = new List<float>(rampCount);
            for (int i = 0; i < rampCount; i++) { ramps.Add(pkg.ReadSingle()); }
            float factor = pkg.ReadSingle();
            Vector3 center = pkg.ReadVector3();
            bool felled = pkg.ReadBool();
            if (ZNetScene.instance == null || EncountersFeature.Runner == null) { return; }

            List<Renderer> renderers = new List<Renderer>();
            HashSet<Renderer> keepWhole = new HashSet<Renderer>();
            List<GameObject> trees = new List<GameObject>();
            float radius = 0f;
            foreach (ZDOID id in ids)
            {
                GameObject go = ZNetScene.instance.FindInstance(id);
                if (go == null) { continue; }
                EncountersFeature.Runner.StartCoroutine(SinkMove(go.transform, depth, speed, ramps, factor));
                trees.Add(go);
                Renderer[] own = go.GetComponentsInChildren<Renderer>();
                renderers.AddRange(own);
                if (TreeSeeThrough.KeepWhole(go)) { keepWhole.UnionWith(own); }
                radius = Mathf.Max(radius, Flat(go.transform.position - center).magnitude);
            }
            if (felled && trees.Count > 0) { Effects.PlayFellEffects(trees, center, radius); }
            if (renderers.Count > 0) { EncountersFeature.Runner.StartCoroutine(TreeSeeThrough.SeeThroughWhileInside(renderers, keepWhole, center, radius)); }
        }

        private static Vector3 Flat(Vector3 v) { v.y = 0f; return v; }
        private static IEnumerator NoCollide(GameObject go, float seconds)
        {
            List<Collider> off = new List<Collider>();
            foreach (Collider c in go.GetComponentsInChildren<Collider>())
            {
                if (c == null || c.isTrigger || !c.enabled) { continue; }
                c.enabled = false;
                off.Add(c);
            }
            yield return new WaitForSeconds(seconds);
            foreach (Collider c in off) { if (c != null) { c.enabled = true; } }
        }

        private static IEnumerator SinkMove(Transform target, float depth, float speed, List<float> ramps, float factor)
        {
            Vector3 from = target.position;
            float elapsed = 0f;
            float sunk = 0f;
            while (sunk < depth)
            {
                if (target == null) { yield break; }
                elapsed += Time.deltaTime;
                sunk = Mathf.Min(depth, SunkAfter(elapsed, speed, ramps, factor));
                target.position = from + Vector3.down * sunk;
                yield return null;
            }
        }

        private static float SunkAfter(float t, float speed, List<float> ramps, float factor)
        {
            float sunk = 0f, from = 0f, rate = speed;
            foreach (float ramp in ramps)
            {
                if (t <= ramp) { return sunk + rate * (t - from); }
                sunk += rate * (ramp - from);
                from = ramp;
                rate *= factor;
            }
            return sunk + rate * (t - from);
        }

        private static float SecondsToSink(float depth, float speed, List<float> ramps, float factor)
        {
            float sunk = 0f, from = 0f, rate = speed;
            foreach (float ramp in ramps)
            {
                float leg = rate * (ramp - from);
                if (sunk + leg >= depth) { return from + (depth - sunk) / rate; }
                sunk += leg;
                from = ramp;
                rate *= factor;
            }
            return from + (depth - sunk) / rate;
        }

        private static IEnumerator Move(Transform target, float deltaY, float seconds)
        {

            Vector3 from = target.position;
            Vector3 to = from + Vector3.up * deltaY;
            float elapsed = 0f;
            seconds = Mathf.Max(0.01f, seconds);

            while (elapsed < seconds)
            {
                if (target == null) { yield break; }
                elapsed += Time.deltaTime;
                target.position = Vector3.Lerp(from, to, Mathf.SmoothStep(0f, 1f, elapsed / seconds));
                yield return null;
            }
            if (target != null) { target.position = to; }
        }

        internal static void Commit(IEnumerable<ZDOID> ids)
        {
            foreach (ZDOID id in ids)
            {
                GameObject go = ZNetScene.instance != null ? ZNetScene.instance.FindInstance(id) : null;
                ZNetView view = go != null ? go.GetComponent<ZNetView>() : null;
                if (view == null || !view.IsValid()) { continue; }
                if (!view.IsOwner()) { view.ClaimOwnership(); }
                view.GetZDO().SetPosition(go.transform.position);
            }
        }

        internal static void Destroy(IEnumerable<ZDOID> ids)
        {
            foreach (ZDOID id in ids)
            {
                GameObject go = ZNetScene.instance != null ? ZNetScene.instance.FindInstance(id) : null;
                if (go != null)
                {
                    ZNetView view = go.GetComponent<ZNetView>();
                    if (view != null && view.IsValid() && !view.IsOwner()) { view.ClaimOwnership(); }
                    ZNetScene.instance.Destroy(go);
                    continue;
                }

                ZDO zdo = ZDOMan.instance != null ? ZDOMan.instance.GetZDO(id) : null;
                if (zdo != null)
                {
                    zdo.SetOwner(ZDOMan.GetSessionID());
                    ZDOMan.instance.DestroyZDO(zdo);
                }
            }
        }

        internal static string Encode(List<ZDOID> ids)
        {
            List<string> parts = new List<string>(ids.Count);
            foreach (ZDOID id in ids) { parts.Add(id.UserID + ":" + id.ID); }
            return string.Join(",", parts.ToArray());
        }

        internal static List<ZDOID> Decode(string text)
        {
            List<ZDOID> ids = new List<ZDOID>();
            if (string.IsNullOrEmpty(text)) { return ids; }
            foreach (string part in text.Split(','))
            {
                string[] pair = part.Split(':');
                long user;
                uint number;
                if (pair.Length == 2 && long.TryParse(pair[0], out user) && uint.TryParse(pair[1], out number))
                {
                    ids.Add(new ZDOID(user, number));
                }
            }
            return ids;
        }
    }
}
