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
        internal const int DefaultMinCells = 4;
        internal const float DefaultCoastSearch = 192f;

        private static readonly string[] Directions =
            { "North", "Northeast", "East", "Southeast", "South", "Southwest", "West", "Northwest" };

        private readonly ushort[] _labels;
        private readonly List<IslandInfo> _islands;
        private readonly Dictionary<long, Dictionary<long, string>> _placeNames = new Dictionary<long, Dictionary<long, string>>();
        private readonly object _placeNamesLock = new object();

        private IslandMap(float cellSize, int size, ushort[] labels, List<IslandInfo> islands)
        {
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
        /// Landmasses with fewer than <paramref name="minCells"/> cells get no island.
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

            int[] component = new int[count];
            int[] stack = new int[count];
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
            return new IslandMap(cellSize, size, labels, islands);
        }

        /// <summary>The island at the position. In water, the nearest island cell within <paramref name="coastSearch"/> metres.</summary>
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
        /// <paramref name="minSpacing"/> metres apart. An island too small for two such places gives its own name.
        /// A larger island gives its name and the compass side of the coastal block that holds the place; blocks are
        /// <paramref name="minSpacing"/> / sqrt(2) metres wide, so two places can never share one. When one side has
        /// more than one block, the blocks after the first (clockwise) get a number.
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
            if (!blocks.TryGetValue(key, out string? name))
            {
                // An inland cell: its block has no coast. Use the side of the island the cell is on.
                name = island.Name + " " + Directions[Sector(CellX(cell) - island.CenterX, CellZ(cell) - island.CenterZ)];
            }

            placeName = name;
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
            Dictionary<long, (float X, float Z)> coastal = new Dictionary<long, (float X, float Z)>();
            int minI = ToIndex(island.MinX), maxI = ToIndex(island.MaxX);
            int minJ = ToIndex(island.MinZ), maxJ = ToIndex(island.MaxZ);
            for (int i = minI; i <= maxI; i++)
            {
                for (int j = minJ; j <= maxJ; j++)
                {
                    int cell = i * Size + j;
                    if (_labels[cell] != label) continue;
                    if (LabelAt(i + 1, j) == label && LabelAt(i - 1, j) == label &&
                        LabelAt(i, j + 1) == label && LabelAt(i, j - 1) == label) continue;
                    long key = BlockKey(cell, blockSize);
                    if (coastal.ContainsKey(key)) continue;
                    int bx = (int)(key >> 32);
                    int bz = (int)(key & 0xffffffffL);
                    coastal[key] = ((bx + 0.5f) * blockSize, (bz + 0.5f) * blockSize);
                }
            }

            // Group by compass side, then number them clockwise inside each side.
            List<(long Key, int Sector, double Angle)> ordered = new List<(long Key, int Sector, double Angle)>();
            foreach (KeyValuePair<long, (float X, float Z)> entry in coastal)
            {
                float dx = entry.Value.X - island.CenterX;
                float dz = entry.Value.Z - island.CenterZ;
                ordered.Add((entry.Key, Sector(dx, dz), (Bearing(dx, dz) + 22.5) % 360.0));
            }

            ordered.Sort((a, b) =>
            {
                int compare = a.Sector.CompareTo(b.Sector);
                if (compare != 0) return compare;
                compare = a.Angle.CompareTo(b.Angle);
                return compare != 0 ? compare : a.Key.CompareTo(b.Key);
            });

            Dictionary<long, string> names = new Dictionary<long, string>();
            int previousSector = -1;
            int number = 0;
            foreach ((long Key, int Sector, double Angle) block in ordered)
            {
                number = block.Sector == previousSector ? number + 1 : 1;
                previousSector = block.Sector;
                string name = island.Name + " " + Directions[block.Sector];
                names[block.Key] = number == 1 ? name : name + " " + number;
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

        /// <summary>Compass bearing in degrees: 0 = north (+z), 90 = east (+x).</summary>
        private static double Bearing(float dx, float dz)
        {
            double degrees = Math.Atan2(dx, dz) * 180.0 / Math.PI;
            return degrees < 0 ? degrees + 360.0 : degrees;
        }

        private static int Sector(float dx, float dz) => (int)Math.Floor((Bearing(dx, dz) + 22.5) / 45.0) % 8;
    }
}
