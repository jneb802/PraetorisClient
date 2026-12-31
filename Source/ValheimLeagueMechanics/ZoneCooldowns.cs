#nullable disable
using System.Collections.Generic;
using System.IO;
using BepInEx;

namespace ValheimEncounters
{
    internal static class ZoneCooldowns
    {
        internal const long CooldownSeconds = 12 * 60 * 60;

        private static readonly Dictionary<Vector2s, long> placedAt = new Dictionary<Vector2s, long>();
        private static string loadedFor;

        internal static void Reset() { placedAt.Clear(); loadedFor = null; }

        internal static long Remaining(Vector2s zone)
        {
            EnsureLoaded();
            if (!placedAt.TryGetValue(zone, out long at)) { return 0; }
            long left = at + CooldownSeconds - StoneRegistry.NowUnix();
            return left > 0 ? left : 0;
        }

        internal static void MarkPlaced(Vector2s zone)
        {
            EnsureLoaded();
            placedAt[zone] = StoneRegistry.NowUnix();
            Save();
        }

        internal static void ClearAll() { EnsureLoaded(); placedAt.Clear(); Save(); }

        private static string PathFor(string world)
        {
            return Path.Combine(Paths.ConfigPath, "ValheimEncounters", "zones_" + world + ".txt");
        }

        private static void EnsureLoaded()
        {
            string world = ZNet.instance != null ? ZNet.instance.GetWorldName() : null;
            if (string.IsNullOrEmpty(world) || world == loadedFor) { return; }
            loadedFor = world;
            placedAt.Clear();
            string path = PathFor(world);
            if (!File.Exists(path)) { return; }
            foreach (string line in File.ReadAllLines(path))
            {
                string[] p = line.Split(',');
                if (p.Length == 3 && short.TryParse(p[0], out short x) && short.TryParse(p[1], out short y) && long.TryParse(p[2], out long at))
                {
                    placedAt[new Vector2s(x, y)] = at;
                }
            }
        }

        private static void Save()
        {
            if (loadedFor == null) { return; }
            string path = PathFor(loadedFor);
            Directory.CreateDirectory(Path.GetDirectoryName(path));
            List<string> lines = new List<string>(placedAt.Count);
            foreach (KeyValuePair<Vector2s, long> kv in placedAt) { lines.Add(kv.Key.x + "," + kv.Key.y + "," + kv.Value); }
            File.WriteAllLines(path, lines.ToArray());
        }
    }
}
