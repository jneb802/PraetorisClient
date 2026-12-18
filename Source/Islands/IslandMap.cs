using System;
using System.Collections.Generic;

namespace PraetorisClient.Islands
{
    /// <summary>One landmass of the world: an island or a continent.</summary>
    public sealed class IslandInfo
    {
        internal IslandInfo(int id, int anchorCell, int cellCount, float centerX, float centerZ,
            float minX, float minZ, float maxX, float maxZ)
        {
            Id = id;
            AnchorCell = anchorCell;
            CellCount = cellCount;
            CenterX = centerX;
            CenterZ = centerZ;
            MinX = minX;
            MinZ = minZ;
            MaxX = maxX;
            MaxZ = maxZ;
        }

        /// <summary>The island's index in <see cref="IslandMap.Islands"/>: the order in which the scan found it.</summary>
        public int Id { get; }

        /// <summary>The island's first cell in scan order. It comes from the grid only, so it is the same on every machine.</summary>
        internal int AnchorCell { get; }

        public int CellCount { get; }

        /// <summary>The island cell nearest to the island's centroid. It is always on the island.</summary>
        public float CenterX { get; }
        public float CenterZ { get; }

        /// <summary>The centres of the outermost cells.</summary>
        public float MinX { get; }
        public float MinZ { get; }
        public float MaxX { get; }
        public float MaxZ { get; }

        public string Name { get; internal set; } = "";
    }

    /// <summary>
    /// The landmasses of a world on a square grid of cells, found with one 4-neighbour flood fill.
    /// The map uses only the land test it is given; it has no Unity or Valheim types, so unit tests can build it.
    /// </summary>
    internal sealed class IslandMap
    {
        internal const float DefaultCellSize = 32f;
        internal const float DefaultRadius = 10500f;
        internal const int DefaultMinCells = 16;
        internal const float DefaultCoastSearch = 192f;

        private readonly ushort[] _labels;
        private readonly List<IslandInfo> _islands;
        private readonly Dictionary<long, Dictionary<long, string>> _placeNames = new Dictionary<long, Dictionary<long, string>>();
        private readonly object _placeNamesLock = new object();

        private readonly int _seed;

        private IslandMap(float cellSize, int size, ushort[] labels, List<IslandInfo> islands, int seed)
        {
            _seed = seed;
            CellSize = cellSize;
            Size = size;
            _labels = labels;
            _islands = islands;
        }

        internal float CellSize { get; }

        /// <summary>The grid is Size x Size cells. Cell (i, j) has its centre at ((i - Half) * CellSize, (j - Half) * CellSize).</summary>
        internal int Size { get; }

        private int Half => Size / 2;

        internal IReadOnlyList<IslandInfo> Islands => _islands;

        /// <summary>Bytes held by the map after the build (labels and island records, without the strings).</summary>
        internal long ApproximateBytes => _labels.Length * 2L + _islands.Count * 64L;

        /// <summary>
        /// Builds the map. <paramref name="isLand"/> receives a cell centre (x, z) and must return the same answer for the
        /// same input on every machine. Cells outside the disc of <paramref name="radius"/> are water.
        /// Then a water gap of one cell between land (a river, a narrow channel) is closed, and water that no open sea
        /// reaches (a lake) becomes land of its island. Landmasses with fewer than <paramref name="minCells"/> cells
        /// get no island.
        /// </summary>
        internal static IslandMap Build(Func<float, float, bool> isLand, int seed, float cellSize = DefaultCellSize,
            float radius = DefaultRadius, int minCells = DefaultMinCells)
        {
            if (isLand == null) throw new ArgumentNullException(nameof(isLand));
            if (!(cellSize > 0f)) throw new ArgumentOutOfRangeException(nameof(cellSize));
            if (!(radius > 0f)) throw new ArgumentOutOfRangeException(nameof(radius));

            int half = (int)Math.Ceiling(radius / cellSize);
            int size = half * 2 + 1;
            int count = size * size;
            float radiusSquared = radius * radius;

            bool[] land = new bool[count];
            for (int i = 0; i < size; i++)
            {
                float x = (i - half) * cellSize;
                for (int j = 0; j < size; j++)
                {
                    float z = (j - half) * cellSize;
                    if (x * x + z * z > radiusSquared) continue;
                    land[i * size + j] = isLand(x, z);
                }
            }

            int[] stack = new int[count];
            land = CloseOneCellGaps(land, size);
            FillLakes(land, size, stack);

            int[] component = new int[count];
            List<int> componentSizes = new List<int> { 0 };
            for (int start = 0; start < count; start++)
            {
                if (!land[start] || component[start] != 0) continue;
                int label = componentSizes.Count;
                int cells = 0;
                int top = 0;
                stack[top++] = start;
                component[start] = label;
                while (top > 0)
                {
                    int cell = stack[--top];
                    cells++;
                    int ci = cell / size;
                    int cj = cell - ci * size;
                    if (ci + 1 < size) Push(cell + size);
                    if (ci > 0) Push(cell - size);
                    if (cj + 1 < size) Push(cell + 1);
                    if (cj > 0) Push(cell - 1);
                }

                componentSizes.Add(cells);

                void Push(int next)
                {
                    if (!land[next] || component[next] != 0) return;
                    component[next] = label;
                    stack[top++] = next;
                }
            }

            // Keep landmasses with enough cells, in the order the scan found them (ascending first cell).
            int[] islandOfComponent = new int[componentSizes.Count];
            int kept = 0;
            for (int label = 1; label < componentSizes.Count; label++)
            {
                if (componentSizes[label] >= minCells && kept < ushort.MaxValue)
                    islandOfComponent[label] = ++kept;
            }

            ushort[] labels = new ushort[count];
            int[] anchors = new int[kept + 1];
            double[] sumX = new double[kept + 1];
            double[] sumZ = new double[kept + 1];
            int[] cellCounts = new int[kept + 1];
            int[] minI = new int[kept + 1];
            int[] minJ = new int[kept + 1];
            int[] maxI = new int[kept + 1];
            int[] maxJ = new int[kept + 1];
            for (int k = 1; k <= kept; k++)
            {
                anchors[k] = -1;
                minI[k] = int.MaxValue;
                minJ[k] = int.MaxValue;
                maxI[k] = int.MinValue;
                maxJ[k] = int.MinValue;
            }

            for (int cell = 0; cell < count; cell++)
            {
                int label = component[cell];
                if (label == 0) continue;
                int island = islandOfComponent[label];
                if (island == 0) continue;
                labels[cell] = (ushort)island;
                int ci = cell / size;
                int cj = cell - ci * size;
                if (anchors[island] < 0) anchors[island] = cell;
                cellCounts[island]++;
                sumX[island] += ci;
                sumZ[island] += cj;
                if (ci < minI[island]) minI[island] = ci;
                if (cj < minJ[island]) minJ[island] = cj;
                if (ci > maxI[island]) maxI[island] = ci;
                if (cj > maxJ[island]) maxJ[island] = cj;
            }

            // The island cell nearest to each centroid.
            double[] meanI = new double[kept + 1];
            double[] meanJ = new double[kept + 1];
            double[] best = new double[kept + 1];
            int[] centerCell = new int[kept + 1];
            for (int k = 1; k <= kept; k++)
            {
                meanI[k] = sumX[k] / cellCounts[k];
                meanJ[k] = sumZ[k] / cellCounts[k];
                best[k] = double.MaxValue;
            }

            for (int cell = 0; cell < count; cell++)
            {
                int island = labels[cell];
                if (island == 0) continue;
                int ci = cell / size;
                int cj = cell - ci * size;
                double di = ci - meanI[island];
                double dj = cj - meanJ[island];
                double d = di * di + dj * dj;
                if (d < best[island])
                {
                    best[island] = d;
                    centerCell[island] = cell;
                }
            }

            List<IslandInfo> islands = new List<IslandInfo>(kept);
            for (int k = 1; k <= kept; k++)
            {
                int ci = centerCell[k] / size;
                int cj = centerCell[k] - ci * size;
                islands.Add(new IslandInfo(k - 1, anchors[k], cellCounts[k],
                    (ci - half) * cellSize, (cj - half) * cellSize,
                    (minI[k] - half) * cellSize, (minJ[k] - half) * cellSize,
                    (maxI[k] - half) * cellSize, (maxJ[k] - half) * cellSize));
            }

            IslandNames.Assign(islands, seed, size);
            return new IslandMap(cellSize, size, labels, islands, seed);
        }

        /// <summary>The island at the position. In water, the nearest island cell within <paramref name="coastSearch"/> metres.</summary>
        /// <summary>
        /// Morphological closing with the 4-neighbour cross: a cell becomes land when it or a side neighbour is land, and
        /// stays land only when it and all its side neighbours are land after that step. A one-cell water gap closes; a
        /// coast keeps its shape.
        /// </summary>
        internal static bool[] CloseOneCellGaps(bool[] land, int size)
        {
            int count = size * size;
            bool[] grown = new bool[count];
            for (int cell = 0; cell < count; cell++)
            {
                if (land[cell]) { grown[cell] = true; continue; }
                int i = cell / size;
                int j = cell - i * size;
                grown[cell] = (i + 1 < size && land[cell + size]) || (i > 0 && land[cell - size]) ||
                              (j + 1 < size && land[cell + 1]) || (j > 0 && land[cell - 1]);
            }

            bool[] closed = new bool[count];
            for (int cell = 0; cell < count; cell++)
            {
                if (!grown[cell]) continue;
                int i = cell / size;
                int j = cell - i * size;
                closed[cell] = i + 1 < size && grown[cell + size] && i > 0 && grown[cell - size] &&
                               j + 1 < size && grown[cell + 1] && j > 0 && grown[cell - 1];
                if (land[cell]) closed[cell] = true;
            }

            return closed;
        }

        /// <summary>Water that does not connect to the grid edge through water (a lake) becomes land.</summary>
        internal static void FillLakes(bool[] land, int size, int[] stack)
        {
            int count = size * size;
            bool[] sea = new bool[count];
            int top = 0;
            for (int k = 0; k < size; k++)
            {
                Seed(k);
                Seed((size - 1) * size + k);
                Seed(k * size);
                Seed(k * size + size - 1);
            }

            while (top > 0)
            {
                int cell = stack[--top];
                int i = cell / size;
                int j = cell - i * size;
                if (i + 1 < size) Seed(cell + size);
                if (i > 0) Seed(cell - size);
                if (j + 1 < size) Seed(cell + 1);
                if (j > 0) Seed(cell - 1);
            }

            for (int cell = 0; cell < count; cell++)
            {
                if (!sea[cell]) land[cell] = true;
            }

            void Seed(int cell)
            {
                if (land[cell] || sea[cell]) return;
                sea[cell] = true;
                stack[top++] = cell;
            }
        }

        internal bool TryGetIsland(float x, float z, out IslandInfo island, float coastSearch = DefaultCoastSearch)
        {
            island = null!;
            int cell = FindCell(x, z, coastSearch);
            if (cell < 0) return false;
            island = _islands[_labels[cell] - 1];
            return true;
        }

        /// <summary>The island label of a cell: 0 for water, else the island id + 1.</summary>
        internal int LabelAt(int i, int j) => i < 0 || j < 0 || i >= Size || j >= Size ? 0 : _labels[i * Size + j];

        /// <summary>
        /// A name for a place on an island that is unique in the world when places stand at least
        /// <paramref name="minSpacing"/> metres apart. An island too small for two such places gives its own name
        /// ("Ravnholm"). On a larger island each coastal block of <paramref name="minSpacing"/> / sqrt(2) metres (two
        /// places can never share one) has its own harbour name, unique on the island, followed by the island name
        /// ("Ulfvik, Ravnland"). An inland position uses the nearest coastal block.
        /// </summary>
        internal bool TryGetPlaceName(float x, float z, float minSpacing, out string placeName, float coastSearch = DefaultCoastSearch)
        {
            placeName = "";
            if (!(minSpacing > 0f)) return false;
            int cell = FindCell(x, z, coastSearch);
            if (cell < 0) return false;
            IslandInfo island = _islands[_labels[cell] - 1];

            float width = island.MaxX - island.MinX + CellSize;
            float depth = island.MaxZ - island.MinZ + CellSize;
            if (width * width + depth * depth < minSpacing * minSpacing)
            {
                placeName = island.Name;
                return true;
            }

            float blockSize = minSpacing / (float)Math.Sqrt(2.0);
            Dictionary<long, string> blocks = BlockNames(island, blockSize);
            long key = BlockKey(cell, blockSize);
            if (!blocks.TryGetValue(key, out string? harbour))
            {
                // An inland cell: the nearest coastal block, by block centre; ties go to the lower key.
                float bestDistance = float.MaxValue;
                long bestKey = long.MaxValue;
                foreach (long candidate in blocks.Keys)
                {
                    float dx = BlockCenter((int)(candidate >> 32), blockSize) - CellX(cell);
                    float dz = BlockCenter((int)(candidate & 0xffffffffL), blockSize) - CellZ(cell);
                    float d = dx * dx + dz * dz;
                    if (d < bestDistance || (d == bestDistance && candidate < bestKey))
                    {
                        bestDistance = d;
                        bestKey = candidate;
                    }
                }

                if (bestKey == long.MaxValue) return false;
                harbour = blocks[bestKey];
            }

            placeName = harbour + ", " + island.Name;
            return true;
        }

        private Dictionary<long, string> BlockNames(IslandInfo island, float blockSize)
        {
            long cacheKey = ((long)island.Id << 32) ^ BitConverter.ToInt32(BitConverter.GetBytes(blockSize), 0);
            lock (_placeNamesLock)
            {
                if (_placeNames.TryGetValue(cacheKey, out Dictionary<long, string>? cached)) return cached;
            }

            // Coastal blocks: blocks that hold an island cell next to water.
            ushort label = (ushort)(island.Id + 1);
            SortedSet<long> coastal = new SortedSet<long>();
            int minI = ToIndex(island.MinX), maxI = ToIndex(island.MaxX);
            int minJ = ToIndex(island.MinZ), maxJ = ToIndex(island.MaxZ);
            for (int i = minI; i <= maxI; i++)
            {
                for (int j = minJ; j <= maxJ; j++)
                {
                    if (_labels[i * Size + j] != label) continue;
                    if (LabelAt(i + 1, j) == label && LabelAt(i - 1, j) == label &&
                        LabelAt(i, j + 1) == label && LabelAt(i, j - 1) == label) continue;
                    coastal.Add(BlockKey(i * Size + j, blockSize));
                }
            }

            // In key order, each block takes a harbour name from a hash of the seed, the island and the block.
            Dictionary<long, string> names = new Dictionary<long, string>();
            HashSet<string> used = new HashSet<string>();
            foreach (long key in coastal)
            {
                names[key] = IslandNames.Harbour(_seed, island.AnchorCell, key, used);
            }

            lock (_placeNamesLock)
            {
                _placeNames[cacheKey] = names;
            }

            return names;
        }

        private int FindCell(float x, float z, float coastSearch)
        {
            int ci = (int)Math.Round(x / CellSize) + Half;
            int cj = (int)Math.Round(z / CellSize) + Half;
            if (LabelAt(ci, cj) != 0) return ci * Size + cj;

            // Nearest island cell by distance from the position; ties go to the lower cell index.
            int reach = (int)Math.Ceiling(coastSearch / CellSize);
            float limit = coastSearch * coastSearch;
            int bestCell = -1;
            float bestDistance = float.MaxValue;
            for (int i = ci - reach; i <= ci + reach; i++)
            {
                for (int j = cj - reach; j <= cj + reach; j++)
                {
                    if (LabelAt(i, j) == 0) continue;
                    float dx = (i - Half) * CellSize - x;
                    float dz = (j - Half) * CellSize - z;
                    float d = dx * dx + dz * dz;
                    if (d > limit) continue;
                    int cell = i * Size + j;
                    if (d < bestDistance || (d == bestDistance && cell < bestCell))
                    {
                        bestDistance = d;
                        bestCell = cell;
                    }
                }
            }

            return bestCell;
        }

        private int ToIndex(float coordinate) => (int)Math.Round(coordinate / CellSize) + Half;

        private float CellX(int cell) => (cell / Size - Half) * CellSize;

        private float CellZ(int cell) => (cell % Size - Half) * CellSize;

        private long BlockKey(int cell, float blockSize)
        {
            int bx = (int)Math.Floor(CellX(cell) / blockSize);
            int bz = (int)Math.Floor(CellZ(cell) / blockSize);
            return ((long)bx << 32) | (uint)bz;
        }

        private static float BlockCenter(int block, float blockSize) => (block + 0.5f) * blockSize;
    }
}
