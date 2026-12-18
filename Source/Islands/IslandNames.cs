using System.Collections.Generic;

namespace PraetorisClient.Islands
{
    /// <summary>
    /// Norse-style island names: a root and an island word, for example "Ravn" + "holm" = "Ravnholm".
    /// The names come only from the world seed and the island grid, so every machine gives the same names.
    /// </summary>
    internal static class IslandNames
    {
        /// <summary>Islands with at least this many cells use the words for large land (32 m cells: about 2 km²).</summary>
        internal const int LargeIslandCells = 2000;

        internal static readonly string[] Roots =
        {
            "Ravn", "Grim", "Ulf", "Eik", "Bjorn", "Thor", "Frey", "Sig", "Hald", "Ask", "Brand", "Dag",
            "Eld", "Geir", "Gunn", "Ing", "Jarl", "Kol", "Lind", "Mjol", "Njal", "Odd", "Orm", "Rand",
            "Run", "Sol", "Stein", "Svan", "Vald", "Varg", "Aur", "Dun", "Egil", "Falk", "Gald", "Hval",
            "Hrim", "Kald", "Lyng", "Mor", "Nord", "Reyn", "Skog", "Sval", "Tind", "Vind", "Alf", "Hjort",
            "Kvit", "Myr", "Sand", "Skjold", "Storm", "Troll", "Frost", "Hrafn", "Skald", "Seid", "Bran", "Bard",
            "Hag", "Kar", "Ljot", "Yng"
        };

        internal static readonly string[] SmallWords = { "holm", "ey", "oy", "nes", "sker" };

        internal static readonly string[] LargeWords = { "land", "heim", "gard", "mark" };

        /// <summary>Words for a harbour on a larger island: "Ulf" + "vik" = "Ulfvik".</summary>
        internal static readonly string[] HarbourWords = { "vik", "havn", "sund", "fjord", "strand", "bukt" };

        /// <summary>
        /// Gives each island a name. Islands are taken in id order (scan order). Each starts at a word pair chosen by a
        /// hash of the seed and its first cell, and moves to the next free pair when that one is taken. No two islands in
        /// one call get the same name.
        /// </summary>
        internal static void Assign(IReadOnlyList<IslandInfo> islands, int seed, int gridSize)
        {
            HashSet<string> used = new HashSet<string>();
            foreach (IslandInfo island in islands)
            {
                bool large = island.CellCount >= LargeIslandCells;
                string[] primary = large ? LargeWords : SmallWords;
                string[] secondary = large ? SmallWords : LargeWords;
                uint hash = Hash(seed, island.AnchorCell, gridSize);
                string? name = Pick(primary, hash, used) ?? Pick(secondary, hash, used);
                if (name == null)
                {
                    // Every pair is taken (more than 576 islands): number the first pair.
                    string root = Roots[hash % (uint)Roots.Length] + primary[(hash / (uint)Roots.Length) % (uint)primary.Length];
                    int number = 2;
                    do name = root + " " + number++; while (used.Contains(name));
                }

                used.Add(name);
                island.Name = name;
            }
        }

        /// <summary>
        /// A harbour name for one coastal block of an island, not in <paramref name="used"/> (the names already given on
        /// that island). Adds the name to <paramref name="used"/>.
        /// </summary>
        internal static string Harbour(int seed, int anchorCell, long block, HashSet<string> used)
        {
            uint hash = Hash(seed, anchorCell, (int)(block >> 32));
            Mix(ref hash, (int)(block & 0xffffffffL));
            string? name = Pick(HarbourWords, hash, used);
            if (name == null)
            {
                string root = Roots[hash % (uint)Roots.Length] + HarbourWords[(hash / (uint)Roots.Length) % (uint)HarbourWords.Length];
                int number = 2;
                do name = root + " " + number++; while (used.Contains(name));
            }

            used.Add(name);
            return name;
        }

        private static string? Pick(string[] words, uint hash, HashSet<string> used)
        {
            int total = Roots.Length * words.Length;
            int start = (int)(hash % (uint)total);
            for (int step = 0; step < total; step++)
            {
                int index = (start + step) % total;
                string name = Roots[index % Roots.Length] + words[index / Roots.Length];
                if (!used.Contains(name)) return name;
            }

            return null;
        }

        /// <summary>FNV-1a over the three values. It does not use string.GetHashCode, which can differ between runtimes.</summary>
        internal static uint Hash(int seed, int anchorCell, int gridSize)
        {
            uint hash = 2166136261;
            Mix(ref hash, seed);
            Mix(ref hash, anchorCell);
            Mix(ref hash, gridSize);
            return hash;
        }

        private static void Mix(ref uint hash, int value)
        {
            for (int shift = 0; shift < 32; shift += 8)
            {
                hash ^= (uint)(value >> shift) & 0xff;
                hash *= 16777619;
            }
        }
    }
}
