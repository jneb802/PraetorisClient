#nullable disable
using System;
using System.Collections;
using System.Collections.Generic;
using System.Reflection;
using UnityEngine;

namespace ValheimEncounters
{
    internal static class FortressCreatures
    {
        private static readonly Dictionary<string, (string[] Prefabs, string Type)> Extras = new Dictionary<string, (string[], string)>(StringComparer.OrdinalIgnoreCase)
        {
            ["Bjorn"] = (new[] { "Bjorn" }, "rare"),
            ["Geirrhafa"] = (new[] { "cca_Fenring_Cultist_Hildir", "Fenring_Cultist_Hildir" }, "unique"),
        };

        private static readonly Type ValuesType = Type.GetType("ValheimFortress.CreatureValues, ValheimFortress")
                                               ?? Type.GetType("ValheimFortress.Challenge.CreatureValues, ValheimFortress");
        private static readonly FieldInfo ListField = Type.GetType("ValheimFortress.Data.Monsters, ValheimFortress")?
                                                          .GetField("SpawnableCreatures", BindingFlags.Public | BindingFlags.Static);

        internal static string Ensure(string name, Heightmap.Biome biome)
        {
            IDictionary list = ListField?.GetValue(null) as IDictionary;
            if (list == null || ValuesType == null || string.IsNullOrEmpty(name)) { return name; }
            if (list.Contains(name)) { return name; }

            if (Extras.TryGetValue(name, out var extra))
            {
                foreach (string prefab in extra.Prefabs)
                {
                    if (Prefab(prefab) != null) { return Add(list, name, prefab, extra.Type, biome); }
                }
                Jotunn.Logger.LogWarning($"[Waves] '{name}': none of its prefabs ({string.Join(", ", extra.Prefabs)}) exist; skipped");
                return null;
            }

            foreach (DictionaryEntry entry in list)
            {
                if (string.Equals(PrefabName(entry.Value), name, StringComparison.OrdinalIgnoreCase)) { return (string)entry.Key; }
            }
            GameObject go = Prefab(name);
            Character character = go != null ? go.GetComponent<Character>() : null;
            if (character != null) { return Add(list, name, go.name, character.IsBoss() ? "unique" : "rare", biome); }

            Jotunn.Logger.LogWarning($"[Waves] '{name}' is not a Fortress creature or a creature prefab; skipped");
            return null;
        }

        private static string Add(IDictionary list, string key, string prefab, string type, Heightmap.Biome biome)
        {
            object values = Activator.CreateInstance(ValuesType);
            Set(values, "spawnCost", (short)10);
            Set(values, "prefabName", prefab);
            Set(values, "spawnType", type);
            Set(values, "biome", biome);
            Set(values, "enabled", false);
            Set(values, "dropsEnabled", false);
            list[key] = values;
            Jotunn.Logger.LogInfo($"[Waves] added '{key}' ({prefab}, {type}) to Valheim Fortress's creatures");
            return key;
        }

        private static GameObject Prefab(string name) => ZNetScene.instance != null ? ZNetScene.instance.GetPrefab(name) : null;
        private static string PrefabName(object values) => ValuesType.GetProperty("prefabName")?.GetValue(values) as string;
        private static void Set(object target, string property, object value) => ValuesType.GetProperty(property)?.SetValue(target, value);
    }
}
