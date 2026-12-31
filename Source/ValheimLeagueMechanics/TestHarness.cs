#nullable disable
using System.Collections;
using System.Collections.Generic;
using System.Globalization;
using Jotunn.Entities;
using Jotunn.Managers;
using UnityEngine;

namespace ValheimEncounters
{
    internal static class TestHarness
    {
        internal static void Register()
        {
            CommandManager.Instance.AddConsoleCommand(new TestLocationCommand());
        }

        private class TestLocationCommand : ConsoleCommand
        {
            public override string Name => "ve_testlocation";
            public override string Help => "ve_testlocation <LocationName> spawns the location at a fresh test site and settles a stone for it";
            public override bool IsCheat => true;
            public override void Run(string[] args)
            {
                if (args.Length < 1 || EncountersFeature.Runner == null) { return; }
                EncountersFeature.Runner.StartCoroutine(TestOne(args[0]));
            }
        }

        private static string F(Vector3 v) { return string.Format(CultureInfo.InvariantCulture, "{0:0.00},{1:0.00},{2:0.00}", v.x, v.y, v.z); }

        private static void Done(string status, string name, string detail)
        {
            Jotunn.Logger.LogInfo($"[Test] {status}|{name}|{detail}");
        }

        private static Location Spawned(string name, Vector3 site)
        {
            Location best = null;
            float bestDist = 80f;
            foreach (Location l in Object.FindObjectsOfType<Location>())
            {
                if (Utils.GetPrefabName(l.gameObject) != name) { continue; }
                float d = Utils.DistanceXZ(l.transform.position, site);
                if (d < bestDist) { bestDist = d; best = l; }
            }
            return best;
        }

        private static IEnumerator TestOne(string name)
        {
            Player player = Player.m_localPlayer;
            if (player == null || ZoneSystem.instance == null || !ZNet.instance.IsServer()) { Done("fail", name, "not in a local world"); yield break; }
            ZoneSystem.ZoneLocation zl = ZoneSystem.instance.GetLocation(name);
            if (zl == null) { Done("fail", name, "unknown location"); yield break; }

            TestFlags.PauseScanner = true;
            TestFlags.ShowCandidates = true;
            float size = Mathf.Max(zl.m_interiorRadius, zl.m_exteriorRadius);
            if (!TestSites.Next(size, out Vector3 site)) { Done("fail", name, "no test site left"); yield break; }

            player.TeleportTo(site + Vector3.up * 3f, player.transform.rotation, true);
            float until = Time.time + 45f;
            while (Time.time < until && (player.IsTeleporting() || !ZNetScene.instance.IsAreaReady(site))) { yield return new WaitForSeconds(0.5f); }
            if (Time.time >= until) { Done("fail", name, "site did not load"); yield break; }
            yield return new WaitForSeconds(1f);

            if (!ZoneSystem.instance.TestSpawnLocation(name, site, true)) { Done("fail", name, "spawn refused"); yield break; }
            yield return null;
            yield return new WaitForSeconds(0.5f);

            Location loc = Spawned(name, site);
            Vector3 center = loc != null ? loc.transform.position : site;
            Heightmap.Biome biome = WorldGenerator.instance.GetBiome(center.x, center.z);
            EncounterDefinition def = EncounterDefinitions.ForBiome(biome) ?? EncounterDefinitions.ForBiome(Heightmap.Biome.Meadows);
            if (def == null) { Done("fail", name, "no encounter definition"); yield break; }

            ZDO zdo = PlacementScanner.Place(def, center, zl, name, biome);
            if (zdo == null) { Done("fail", name, "stone not created"); yield break; }
            until = Time.time + 40f;
            while (Time.time < until && zdo.IsValid() && zdo.GetBool(EncounterStone.PendingKey, false)) { yield return new WaitForSeconds(0.5f); }
            if (!zdo.IsValid() || ZDOMan.instance.GetZDO(zdo.m_uid) == null) { Done("nospot", name, F(center)); yield break; }
            if (zdo.GetBool(EncounterStone.PendingKey, false)) { Done("fail", name, "stone never settled at " + F(center)); yield break; }
            yield return new WaitForSeconds(1f);

            Done("done", name, string.Format(CultureInfo.InvariantCulture, "{0}|{1}|{2:0.#}|{3:0.#}|{4:0.#}|{5}",
                F(center), F(zdo.GetPosition()), zl.m_interiorRadius, zl.m_exteriorRadius,
                (EncounterDefinitions.For(zdo.GetString(EncounterStone.EncounterKey, string.Empty))?.ArenaRadius ?? 0f), zdo.GetInt(EncounterStone.OpenLevelKey, 0)));
        }
    }

    internal static class TestSites
    {
        private static int next;
        private const float Spacing = 256f;

        internal static bool Next(float size, out Vector3 site)
        {
            float water = ZoneSystem.instance.m_waterLevel;
            for (int tries = 0; tries < 20000; tries++)
            {
                Vector2 p = Spiral(next++) * Spacing + new Vector2(1200f, 1200f);
                if (p.magnitude > 9500f) { continue; }
                float h = WorldGenerator.instance.GetHeight(p.x, p.y);
                if (h < water + 3f || h > water + 90f) { continue; }
                if (!Flat(p, size + 12f, 14f)) { continue; }
                if (NearLocation(p)) { continue; }
                site = new Vector3(p.x, h, p.y);
                return true;
            }
            site = Vector3.zero;
            return false;
        }

        private static bool Flat(Vector2 p, float radius, float maxDelta)
        {
            float min = float.MaxValue, max = float.MinValue;
            for (int i = 0; i < 8; i++)
            {
                Vector2 q = p + new Vector2(Mathf.Cos(i * Mathf.PI / 4f), Mathf.Sin(i * Mathf.PI / 4f)) * radius;
                float h = WorldGenerator.instance.GetHeight(q.x, q.y);
                if (h < ZoneSystem.instance.m_waterLevel + 1f) { return false; }
                min = Mathf.Min(min, h);
                max = Mathf.Max(max, h);
            }
            return max - min <= maxDelta;
        }

        private static bool NearLocation(Vector2 p)
        {
            Vector2s zone = ZoneSystem.GetZone(new Vector3(p.x, 0f, p.y));
            return ZoneSystem.instance.m_locationInstances.ContainsKey(zone);
        }

        private static Vector2 Spiral(int n)
        {
            if (n == 0) { return Vector2.zero; }
            int k = Mathf.CeilToInt((Mathf.Sqrt(n + 1) - 1f) / 2f);
            int t = 2 * k + 1;
            int m = t * t;
            t -= 1;
            if (n >= m - t) { return new Vector2(k - (m - n), -k); }
            m -= t;
            if (n >= m - t) { return new Vector2(-k, -k + (m - n)); }
            m -= t;
            if (n >= m - t) { return new Vector2(-k + (m - n), k); }
            return new Vector2(k, k - (m - n - t));
        }
    }

    internal static class SettleMarkers
    {
        private const float Lifetime = 40f;
        private static Material material;

        internal static void Show(StoneSettle.Input input, StoneSettle.Result result)
        {
            GameObject root = new GameObject("VE_SettleMarkers");
            foreach (StoneSettle.Candidate c in result.All)
            {
                Color color = c == result.Best ? Color.green
                    : c.Rejected ? Color.red
                    : Color.Lerp(Color.yellow, new Color(1f, 0.4f, 0f), Mathf.Clamp01(c.Score / 20f));
                Sphere(root.transform, c.Spot + Vector3.up * (c == result.Best ? 4.5f : 0.6f), c == result.Best ? 1f : 0.7f, color);
            }
            Circle(root.transform, input.Center, Mathf.Max(input.Inner, 0.5f), Color.cyan);
            Circle(root.transform, input.Center, Mathf.Max(input.Outer, 0.5f), Color.white);
            Circle(root.transform, result.Spot, input.BaseArena, Color.red);
            Circle(root.transform, result.Spot, StoneSettle.ClearRadius, Color.green);
            Object.Destroy(root, Lifetime);
        }

        private static Material Mat(Color color)
        {
            if (material == null)
            {
                Shader shader = Shader.Find("Sprites/Default") ?? Shader.Find("Unlit/Color") ?? Shader.Find("Standard");
                material = new Material(shader);
            }
            Material m = new Material(material) { color = color };
            return m;
        }

        private static void Sphere(Transform parent, Vector3 pos, float size, Color color)
        {
            GameObject s = GameObject.CreatePrimitive(PrimitiveType.Sphere);
            Object.DestroyImmediate(s.GetComponent<Collider>());
            s.transform.SetParent(parent, false);
            s.transform.position = pos;
            s.transform.localScale = Vector3.one * size;
            s.GetComponent<Renderer>().material = Mat(color);
        }

        private static void Circle(Transform parent, Vector3 center, float radius, Color color)
        {
            GameObject go = new GameObject("ring");
            go.transform.SetParent(parent, false);
            LineRenderer line = go.AddComponent<LineRenderer>();
            int points = Mathf.Clamp(Mathf.CeilToInt(radius * 4f), 24, 240);
            line.positionCount = points;
            line.loop = true;
            line.widthMultiplier = 0.25f;
            line.material = Mat(color);
            line.startColor = line.endColor = color;
            for (int i = 0; i < points; i++)
            {
                Vector3 p = center + Quaternion.Euler(0f, i * 360f / points, 0f) * Vector3.forward * radius;
                p.y = StoneSettle.Ground(p, out Vector3 g, out _) ? g.y + 0.3f : center.y + 0.3f;
                line.SetPosition(i, p);
            }
        }
    }
}
