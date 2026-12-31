#nullable disable
using System.Collections.Generic;

namespace ValheimEncounters
{
    internal static class LocationRules
    {
        internal static readonly HashSet<string> Blacklist = new HashSet<string>
        {
            "StartTemple",
            "Eikthyrnir", "GDKing", "Bonemass", "Dragonqueen", "GoblinKing", "Mistlands_DvergrBossEntrance1", "FaderLocation",
            "DN_Bossroom", "Hildir_plainsfortress",
        };

        internal static bool Allowed(ZoneSystem.ZoneLocation location, string name)
        {
            if (location == null || string.IsNullOrEmpty(name)) { return false; }
            if (location.m_iconAlways || location.m_iconPlaced) { return false; }
            if (location.m_snapToWater || location.m_biome == Heightmap.Biome.Ocean) { return false; }
            return !Blacklist.Contains(name);
        }
    }
}
