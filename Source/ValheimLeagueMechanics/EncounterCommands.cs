#nullable disable
using System.Collections.Generic;
using System.Linq;
using Jotunn.Entities;
using UnityEngine;

namespace ValheimEncounters
{
    internal class SpawnStoneCommand : ConsoleCommand
    {
        public override string Name => "ve_spawnstone";
        public override string Help => "Spawns an encounter stone in front of you. Optional: biome (Meadows, BlackForest, Swamp, ...) or location name";
        public override bool IsCheat => true;

        public override List<string> CommandOptionList()
        {
            return EncounterDefinitions.BiomeNames.Select(b => b.Name).ToList();
        }

        public override void Run(string[] args)
        {
            Player player = Player.m_localPlayer;
            if (player == null || EncounterPrefab.Prefab == null) { return; }

            EncounterDefinition def = args.Length > 0
                ? EncounterDefinitions.ForBiome(args[0], out _) ?? EncounterDefinitions.For(args[0])
                : EncounterDefinitions.All.FirstOrDefault();
            if (def == null) { return; }

            Vector3 forward = player.transform.forward;
            Vector3 pos = player.transform.position + forward * 4f;
            GameObject stone = Object.Instantiate(EncounterPrefab.Prefab, pos, Quaternion.LookRotation(-forward));
            EncounterPlacement.Stamp(stone, def);
        }
    }
}
