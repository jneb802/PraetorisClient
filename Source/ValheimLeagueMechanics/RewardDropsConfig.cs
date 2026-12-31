#nullable disable
using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using BepInEx;
using Jotunn.Entities;
using Jotunn.Managers;
using UnityEngine;

namespace ValheimEncounters
{
    internal static class RewardDropsConfig
    {
        private const string FileName = "RewardDrops.yaml";

        internal class Entry
        {
            internal string Item;
            internal int Min;
            internal int Max;
        }

        private static readonly Dictionary<string, Entry> entries = new Dictionary<string, Entry>();

        private const string EarlyClaimKey = "EarlyClaimPercent";
        private const float DefaultEarlyClaimPercent = 90f;
        private static float earlyClaimPercent = DefaultEarlyClaimPercent;
        internal static float EarlyClaimFraction { get { return Mathf.Clamp(earlyClaimPercent, 0f, 100f) / 100f; } }
        private static float? parsedEarlyClaim;

        private static readonly Dictionary<string, Entry> overrides = new Dictionary<string, Entry>
        {
            { "VE_MineRock_Copper_Damaged", new Entry { Item = "CopperOre", Min = 5, Max = 8 } },
            { "VE_MineRock_Tin_Damaged", new Entry { Item = "TinOre", Min = 2, Max = 4 } }
        };

        internal static CustomRPC Rpc;
        private static FileSystemWatcher watcher;

        private static string FilePath { get { return Path.Combine(Path.Combine(Paths.ConfigPath, "ValheimEncounters"), FileName); } }

        internal static void Load(IEnumerable<string> rewardPrefabs)
        {
            entries.Clear();
            Dictionary<string, Entry> fromFile = File.Exists(FilePath) ? Parse(File.ReadAllText(FilePath)) : new Dictionary<string, Entry>();
            bool changed = !File.Exists(FilePath) || !parsedEarlyClaim.HasValue;
            earlyClaimPercent = parsedEarlyClaim ?? DefaultEarlyClaimPercent;

            foreach (string prefab in rewardPrefabs)
            {
                Entry entry;
                if (fromFile.TryGetValue(prefab, out entry)) { entries[prefab] = entry; continue; }
                entry = overrides.ContainsKey(prefab) ? overrides[prefab] : CurrentDrops(prefab);
                if (entry == null) { continue; }
                entries[prefab] = entry;
                changed = true;
            }
            foreach (KeyValuePair<string, Entry> extra in fromFile)
            {
                if (!entries.ContainsKey(extra.Key)) { entries[extra.Key] = extra.Value; }
            }

            if (changed) { Save(); }
            Apply();
            Watch();
        }

        private static void Watch()
        {
            if (watcher != null) { return; }
            try
            {
                Directory.CreateDirectory(Path.GetDirectoryName(FilePath));
                watcher = new FileSystemWatcher(Path.GetDirectoryName(FilePath), FileName)
                {
                    NotifyFilter = NotifyFilters.LastWrite | NotifyFilters.Size,
                    SynchronizingObject = ThreadingHelper.SynchronizingObject,
                    EnableRaisingEvents = true
                };
                watcher.Changed += (sender, args) => Reload();
                watcher.Created += (sender, args) => Reload();
            }
            catch (Exception ex) { Jotunn.Logger.LogWarning("Could not watch " + FilePath + ": " + ex.Message); }
        }

        private static void Reload()
        {
            if (!IsAuthority()) { return; }
            Dictionary<string, Entry> fromFile;
            try { fromFile = Parse(File.ReadAllText(FilePath)); }
            catch (Exception ex) { Jotunn.Logger.LogWarning("Could not read " + FilePath + ": " + ex.Message); return; }

            foreach (KeyValuePair<string, Entry> entry in fromFile) { entries[entry.Key] = entry.Value; }
            earlyClaimPercent = parsedEarlyClaim ?? DefaultEarlyClaimPercent;
            Apply();
            Jotunn.Logger.LogInfo($"Reloaded {FileName} ({fromFile.Count} entries)");

            if (ZNet.instance != null && ZNet.instance.IsServer() && Rpc != null) { Rpc.SendPackage(ZNet.instance.m_peers, Package()); }
        }

        private static bool IsAuthority()
        {
            return ZNet.instance == null || ZNet.instance.IsServer();
        }

        internal static void Apply()
        {
            foreach (KeyValuePair<string, Entry> pair in entries)
            {
                GameObject item = PrefabManager.Instance.GetPrefab(pair.Value.Item);
                if (item == null) { Jotunn.Logger.LogWarning($"{FileName}: unknown item {pair.Value.Item} for {pair.Key}"); continue; }
                DropTable table = EncounterPrefab.ExactDrops(item, pair.Value.Min, Mathf.Max(pair.Value.Min, pair.Value.Max));

                GameObject prefab = PrefabManager.Instance.GetPrefab(pair.Key);
                DropOnDestroyed drops = prefab != null ? prefab.GetComponent<DropOnDestroyed>() : null;
                if (drops != null) { drops.m_dropWhenDestroyed = table; }
            }

            foreach (DropOnDestroyed loaded in UnityEngine.Object.FindObjectsByType<DropOnDestroyed>(FindObjectsSortMode.None))
            {
                if (loaded == null || loaded.GetComponent<DropOnDestroyed>() != loaded) { continue; }
                Entry entry;
                if (entries.TryGetValue(Utils.GetPrefabName(loaded.gameObject), out entry))
                {
                    GameObject item = PrefabManager.Instance.GetPrefab(entry.Item);
                    if (item != null) { loaded.m_dropWhenDestroyed = EncounterPrefab.ExactDrops(item, entry.Min, Mathf.Max(entry.Min, entry.Max)); }
                }
            }
        }

        private static Entry CurrentDrops(string prefabName)
        {
            GameObject prefab = PrefabManager.Instance.GetPrefab(prefabName);
            DropOnDestroyed drops = prefab != null ? prefab.GetComponent<DropOnDestroyed>() : null;
            if (drops == null || drops.m_dropWhenDestroyed == null || drops.m_dropWhenDestroyed.m_drops.Count == 0) { return null; }

            List<DropTable.DropData> data = drops.m_dropWhenDestroyed.m_drops;
            return new Entry
            {
                Item = data[0].m_item != null ? data[0].m_item.name : string.Empty,
                Min = data.Sum(d => d.m_stackMin),
                Max = data.Sum(d => d.m_dontScale && d.m_stackMax > d.m_stackMin ? d.m_stackMax - 1 : d.m_stackMax)
            };
        }

        internal static ZPackage Package()
        {
            ZPackage pkg = new ZPackage();
            pkg.Write(entries.Count);
            foreach (KeyValuePair<string, Entry> pair in entries)
            {
                pkg.Write(pair.Key);
                pkg.Write(pair.Value.Item ?? string.Empty);
                pkg.Write(pair.Value.Min);
                pkg.Write(pair.Value.Max);
            }
            pkg.Write(earlyClaimPercent);
            return pkg;
        }

        internal static System.Collections.IEnumerator OnServerReceive(long sender, ZPackage pkg)
        {
            yield break;
        }

        internal static System.Collections.IEnumerator OnClientReceive(long sender, ZPackage pkg)
        {
            int count = pkg.ReadInt();
            entries.Clear();
            for (int i = 0; i < count; i++)
            {
                string prefab = pkg.ReadString();
                entries[prefab] = new Entry { Item = pkg.ReadString(), Min = pkg.ReadInt(), Max = pkg.ReadInt() };
            }
            earlyClaimPercent = pkg.ReadSingle();
            Apply();
            Jotunn.Logger.LogInfo($"Received reward drops from the server ({count} entries)");
            yield break;
        }

        private static void Save()
        {
            StringBuilder sb = new StringBuilder();
            sb.AppendLine("# ValheimEncounters reward drops (server side, hot reloaded).");
            sb.AppendLine("#");
            sb.AppendLine("# " + EarlyClaimKey + ": a run can be claimed at its stone for full rewards once this percent of its");
            sb.AppendLine("# planned creatures is killed and every boss is dead; the stragglers are removed.");
            sb.AppendLine(EarlyClaimKey + ": " + earlyClaimPercent.ToString("0.##", CultureInfo.InvariantCulture));
            sb.AppendLine();
            sb.AppendLine("# One entry per reward prefab: the item it drops and how many (min..max, exact, not scaled).");
            foreach (KeyValuePair<string, Entry> pair in entries.OrderBy(p => p.Key))
            {
                sb.AppendLine();
                sb.AppendLine(pair.Key + ":");
                sb.AppendLine("  item: " + pair.Value.Item);
                sb.AppendLine("  min: " + pair.Value.Min.ToString(CultureInfo.InvariantCulture));
                sb.AppendLine("  max: " + pair.Value.Max.ToString(CultureInfo.InvariantCulture));
            }
            try
            {
                Directory.CreateDirectory(Path.GetDirectoryName(FilePath));
                File.WriteAllText(FilePath, sb.ToString());
            }
            catch (Exception ex) { Jotunn.Logger.LogWarning("Could not write " + FilePath + ": " + ex.Message); }
        }

        private static Dictionary<string, Entry> Parse(string text)
        {
            Dictionary<string, Entry> result = new Dictionary<string, Entry>();
            parsedEarlyClaim = null;
            Entry current = null;
            foreach (string raw in text.Split('\n'))
            {
                string line = raw.Split('#')[0].TrimEnd('\r', ' ', '\t');
                if (line.Trim().Length == 0) { continue; }

                int colon = line.IndexOf(':');
                if (colon < 0) { continue; }
                string key = line.Substring(0, colon).Trim();
                string value = line.Substring(colon + 1).Trim();

                if (!char.IsWhiteSpace(line[0]) && key == EarlyClaimKey)
                {
                    float percent;
                    if (float.TryParse(value.TrimEnd('%'), NumberStyles.Float, CultureInfo.InvariantCulture, out percent)) { parsedEarlyClaim = percent; }
                    current = null;
                    continue;
                }
                if (!char.IsWhiteSpace(line[0]))
                {
                    current = new Entry();
                    result[key] = current;
                    continue;
                }
                if (current == null) { continue; }

                int number;
                switch (key.ToLowerInvariant())
                {
                    case "item": current.Item = value; break;
                    case "min": if (int.TryParse(value, NumberStyles.Integer, CultureInfo.InvariantCulture, out number)) { current.Min = number; } break;
                    case "max": if (int.TryParse(value, NumberStyles.Integer, CultureInfo.InvariantCulture, out number)) { current.Max = number; } break;
                }
            }
            return result.Where(p => !string.IsNullOrEmpty(p.Value.Item)).ToDictionary(p => p.Key, p => p.Value);
        }
    }
}
