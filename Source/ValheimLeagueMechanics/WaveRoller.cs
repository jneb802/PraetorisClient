#nullable disable
using System.Collections.Generic;
using System.Linq;
using UnityEngine;
using ValheimFortress;

namespace ValheimEncounters
{
    internal static class WaveRoller
    {
        internal static VFChallengeDefinition Roll(EncounterDefinition def, List<EncounterWave> waves, VFChallengeDefinition basis, out string waveKills, out string summary)
        {
            List<List<VFHoardEntry>> phases = new List<List<VFHoardEntry>>();
            List<VFCreatureRule> rules = basis?.CreatureRules != null ? new List<VFCreatureRule>(basis.CreatureRules) : new List<VFCreatureRule>();
            List<int> kills = new List<int>();
            List<string> parts = new List<string>();
            int total = 0;
            Heightmap.Biome biome = basis != null ? basis.Biome : Heightmap.Biome.Meadows;

            foreach (EncounterWave wave in waves)
            {
                List<WaveCreature> picked = new List<WaveCreature>();
                if (wave?.Options != null && wave.Options.Count > 0) { picked.AddRange(wave.Options[Random.Range(0, wave.Options.Count)] ?? new List<WaveCreature>()); }
                if (wave?.Always != null) { picked.AddRange(wave.Always); }

                List<VFHoardEntry> phase = new List<VFHoardEntry>();
                foreach (WaveCreature line in picked)
                {
                    if (line == null || string.IsNullOrEmpty(line.Creature) || line.Amount <= 0) { continue; }
                    string key = FortressCreatures.Ensure(line.Creature, biome);
                    if (key == null) { continue; }
                    phase.Add(new VFHoardEntry { Creature = key, Amount = (short)Mathf.Min(short.MaxValue, line.Amount) });
                    total += line.Amount;
                    VFCreatureRule rule = RuleFor(line, key, phases.Count + 1);
                    if (rule != null) { rules.Add(rule); }
                }
                if (phase.Count == 0)
                {
                    Jotunn.Logger.LogWarning($"[Waves] {def.Location}: wave {phases.Count + 1} rolled no creatures and is skipped");
                    continue;
                }
                phases.Add(phase);
                kills.Add(total);
                parts.Add($"W{phases.Count} " + string.Join(" + ", picked.Where(l => l != null && l.Amount > 0).Select(Describe)));
            }

            waveKills = string.Join(",", kills);
            summary = string.Join(" | ", parts);
            return new VFChallengeDefinition
            {
                Biome = biome,
                Difficulty = basis != null ? basis.Difficulty : (short)1,
                ExplicitPhases = phases,
                CreatureRules = rules.Count > 0 ? rules : null,
                EnableCreatureDrops = basis != null && basis.EnableCreatureDrops,
                CreatureDropOverrides = basis?.CreatureDropOverrides,
                FixedRewards = basis?.FixedRewards,
                WaveStartMessage = basis?.WaveStartMessage,
                WaveEndMessage = basis?.WaveEndMessage,
                BetweenWavePhrases = basis?.BetweenWavePhrases,
                OrderedPhrases = basis != null && basis.OrderedPhrases,
                SpawnPortalVisuals = basis != null && basis.SpawnPortalVisuals,
                DrawMapOverlay = basis != null && basis.DrawMapOverlay,
                HoldRewardsUntilClaimed = basis != null && basis.HoldRewardsUntilClaimed
            };
        }

        private static VFCreatureRule RuleFor(WaveCreature line, string key, int wave)
        {
            int? min = line.Stars ?? line.MinStars;
            int? max = line.Stars ?? line.MaxStars;
            bool health = line.HealthMultiplier.HasValue && line.HealthMultiplier.Value > 0f && line.HealthMultiplier.Value != 1f;
            if (!min.HasValue && !max.HasValue && !health && line.Modifiers == null) { return null; }
            return new VFCreatureRule
            {
                Waves = new List<int> { wave },
                Creatures = new List<string> { key },
                MinStars = min,
                MaxStars = max,
                HealthMultiplier = health ? line.HealthMultiplier : null,
                Modifiers = line.Modifiers
            };
        }

        private static string Describe(WaveCreature line)
        {
            string stars = line.Stars.HasValue ? $" {line.Stars}*" : line.MinStars.HasValue ? $" min {line.MinStars}*" : string.Empty;
            return $"{line.Amount} {line.Creature}{stars}";
        }

        internal static int[] ParseKills(string text)
        {
            if (string.IsNullOrEmpty(text)) { return new int[0]; }
            return text.Split(',').Select(t => int.TryParse(t, out int n) ? n : int.MaxValue).ToArray();
        }

        internal static float Share(EncounterDefinition def, int i)
        {
            if (def.Waves == null || i < 0 || i >= def.Waves.Count) { return 0f; }
            float sum = def.Waves.Sum(w => w != null && w.Percent > 0f ? w.Percent : 0f);
            if (sum <= 0f) { return 100f / def.Waves.Count; }
            EncounterWave wave = def.Waves[i];
            return wave != null && wave.Percent > 0f ? 100f * wave.Percent / sum : 0f;
        }

        internal static void SpawnItems(string prefabName, int amount, Vector3 at)
        {
            if (amount <= 0) { return; }
            GameObject prefab = ObjectDB.instance != null ? ObjectDB.instance.GetItemPrefab(prefabName) : null;
            ItemDrop drop = prefab != null ? prefab.GetComponent<ItemDrop>() : null;
            if (drop == null)
            {
                Jotunn.Logger.LogWarning($"[Rewards] '{prefabName}' is not an item; {amount} not paid");
                return;
            }
            int stack = Mathf.Max(1, drop.m_itemData.m_shared.m_maxStackSize);
            while (amount > 0)
            {
                int n = Mathf.Min(stack, amount);
                Vector2 offset = Random.insideUnitCircle * 0.8f;
                GameObject go = Object.Instantiate(prefab, at + new Vector3(offset.x, 0f, offset.y), Quaternion.Euler(0f, Random.Range(0f, 360f), 0f));
                ItemDrop spawned = go.GetComponent<ItemDrop>();
                if (spawned != null) { spawned.SetStack(n); }
                amount -= n;
            }
        }
    }
}
