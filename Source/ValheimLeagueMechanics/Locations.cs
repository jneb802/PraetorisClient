#nullable disable
using Jotunn.Configs;

namespace ValheimEncounters
{
    internal static class Locations
    {
        internal const string CombatMeadowsEncounter = "VE_Combat_Meadows_Encounter";

        internal static LocationConfig CombatMeadowsConfig()
        {
            return new LocationConfig
            {
                Biome = Heightmap.Biome.Meadows,
                Quantity = 200,
                ExteriorRadius = 20f,

                MinDistance = 0f,
                MaxDistance = 0f,

                MinAltitude = 0f,
                MaxAltitude = 100f,

                InForest = true,
                ForestTresholdMin = 0f,
                ForestTrasholdMax = 0.5f,

                MinDistanceFromSimilar = 0f,

                SnapToWater = true,
                ClearArea = true,
                RandomRotation = true,
            };
        }
    }
}
