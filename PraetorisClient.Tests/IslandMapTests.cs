using System;
using System.Collections.Generic;
using System.Linq;
using PraetorisClient.Islands;
using Xunit;

namespace PraetorisClient.Tests
{
    public class IslandMapTests
    {
        private const float Cell = 32f;

        private static bool InCircle(float x, float z, float cx, float cz, float r) =>
            (x - cx) * (x - cx) + (z - cz) * (z - cz) <= r * r;

        /// <summary>Two round islands and one rock of a single cell.</summary>
        private static bool TwoIslands(float x, float z) =>
            InCircle(x, z, -1000f, 0f, 300f) || InCircle(x, z, 1200f, 500f, 200f) || (x == 0f && z == 2000f);

        [Fact]
        public void FindsEachLandmassOnceAndSkipsSmallRocks()
        {
            IslandMap map = IslandMap.Build(TwoIslands, 1234, Cell, 3000f);

            Assert.Equal(2, map.Islands.Count);
            Assert.True(map.TryGetIsland(-1000f, 0f, out IslandInfo west));
            Assert.True(map.TryGetIsland(1200f, 500f, out IslandInfo east));
            Assert.NotEqual(west.Id, east.Id);
            Assert.False(map.TryGetIsland(0f, 2000f, out _, 0f));
        }

        [Fact]
        public void IslandRecordsMatchTheShape()
        {
            IslandMap map = IslandMap.Build(TwoIslands, 1, Cell, 3000f);
            Assert.True(map.TryGetIsland(-1000f, 0f, out IslandInfo west));

            Assert.InRange(west.CenterX, -1000f - Cell, -1000f + Cell);
            Assert.InRange(west.CenterZ, -Cell, Cell);
            Assert.InRange(west.MinX, -1300f - Cell, -1300f + Cell);
            Assert.InRange(west.MaxX, -700f - Cell, -700f + Cell);
            double area = west.CellCount * Cell * Cell;
            Assert.InRange(area, Math.PI * 300 * 300 * 0.9, Math.PI * 300 * 300 * 1.1);
        }

        [Fact]
        public void WaterNearACoastUsesTheNearestIsland()
        {
            IslandMap map = IslandMap.Build(TwoIslands, 1, Cell, 3000f);
            Assert.True(map.TryGetIsland(-1000f, 0f, out IslandInfo west));

            // 100 m off the west island's east coast (a pier).
            Assert.True(map.TryGetIsland(-600f, 0f, out IslandInfo pier));
            Assert.Equal(west.Id, pier.Id);

            // 400 m out to sea: no island.
            Assert.False(map.TryGetIsland(-300f, 0f, out _));
            Assert.False(map.TryGetIsland(-600f, 0f, out _, 0f));
        }

        [Fact]
        public void CellsOutsideTheDiscAreWater()
        {
            IslandMap map = IslandMap.Build((x, z) => true, 1, Cell, 500f);

            Assert.Single(map.Islands);
            Assert.False(map.TryGetIsland(480f, 480f, out _, 0f));
            Assert.True(map.TryGetIsland(0f, 0f, out _, 0f));
        }

        [Fact]
        public void TwoCellsOfWaterDoNotSplitAnIsland()
        {
            // Two 5x5 squares with two 32 m columns of water between them (a river under 64 m wide).
            bool Land(float x, float z) =>
                z >= 0f && z <= 128f && ((x >= 0f && x <= 128f) || (x >= 224f && x <= 352f));
            IslandMap map = IslandMap.Build(Land, 1, Cell, 1000f);

            Assert.Single(map.Islands);
            Assert.True(map.TryGetIsland(176f, 64f, out _, 0f));
        }

        [Fact]
        public void ThreeCellsOfWaterSeparateIslands()
        {
            bool Land(float x, float z) =>
                z >= 0f && z <= 128f && ((x >= 0f && x <= 128f) || (x >= 256f && x <= 384f));
            IslandMap map = IslandMap.Build(Land, 1, Cell, 1000f);

            Assert.Equal(2, map.Islands.Count);
            Assert.Equal(25, map.Islands[0].CellCount);
        }

        [Fact]
        public void LakesBelongToTheirIsland()
        {
            // A ring of land 640 m across with a lake 320 m across in the middle.
            bool Land(float x, float z) => InCircle(x, z, 0f, 0f, 320f) && !InCircle(x, z, 0f, 0f, 160f);
            IslandMap map = IslandMap.Build(Land, 1, Cell, 1000f);

            Assert.Single(map.Islands);
            Assert.True(map.TryGetIsland(0f, 0f, out _, 0f));
        }

        [Fact]
        public void LandmassesUnderSixteenCellsAreSkipped()
        {
            bool Land(float x, float z) =>
                (x >= 0f && x <= 96f && z >= 0f && z <= 96f) || (x >= 400f && x <= 480f && z >= 0f && z <= 64f);
            IslandMap map = IslandMap.Build(Land, 1, Cell, 1000f);

            Assert.Single(map.Islands);
            Assert.Equal(16, map.Islands[0].CellCount);
            Assert.False(map.TryGetIsland(448f, 32f, out _, 0f));
        }

        [Fact]
        public void NamesAreStableForTheSameWorld()
        {
            IslandMap first = IslandMap.Build(ManyIslands(40), 777, Cell, 8000f);
            IslandMap second = IslandMap.Build(ManyIslands(40), 777, Cell, 8000f);

            Assert.Equal(first.Islands.Select(i => i.Name), second.Islands.Select(i => i.Name));
        }

        [Fact]
        public void NamesChangeWithTheSeed()
        {
            IslandMap first = IslandMap.Build(ManyIslands(40), 1, Cell, 8000f);
            IslandMap second = IslandMap.Build(ManyIslands(40), 2, Cell, 8000f);

            Assert.NotEqual(first.Islands.Select(i => i.Name), second.Islands.Select(i => i.Name));
        }

        [Fact]
        public void NamesAreUniqueEvenWhenTheWordListRunsOut()
        {
            // 30 x 30 = 900 islands, more than the 576 word pairs.
            IslandMap map = IslandMap.Build(ManyIslands(30), 99, Cell, 6000f);

            Assert.Equal(900, map.Islands.Count);
            Assert.Equal(map.Islands.Count, map.Islands.Select(i => i.Name).Distinct().Count());
            Assert.All(map.Islands, i => Assert.False(string.IsNullOrWhiteSpace(i.Name)));
        }

        [Fact]
        public void NamesUseTheWordList()
        {
            IslandMap map = IslandMap.Build(ManyIslands(10), 5, Cell, 4000f);
            HashSet<string> pairs = new HashSet<string>(
                from root in IslandNames.Roots
                from word in IslandNames.SmallWords.Concat(IslandNames.LargeWords)
                select root + word);

            Assert.All(map.Islands, i => Assert.Contains(i.Name, pairs));
        }

        [Fact]
        public void LargeIslandsGetLargeLandWords()
        {
            IslandMap map = IslandMap.Build((x, z) => InCircle(x, z, 0f, 0f, 2000f), 3, Cell, 3000f);

            IslandInfo island = Assert.Single(map.Islands);
            Assert.True(island.CellCount >= IslandNames.LargeIslandCells);
            Assert.Contains(IslandNames.LargeWords, word => island.Name.EndsWith(word, StringComparison.Ordinal));
        }

        [Fact]
        public void HashDoesNotDependOnTheRuntime()
        {
            // Fixed values: a change here changes every island name in every world.
            Assert.Equal(3795608245u, IslandNames.Hash(0, 0, 0));
            Assert.Equal(IslandNames.Hash(12345, 678, 657), IslandNames.Hash(12345, 678, 657));
        }

        [Fact]
        public void SmallIslandPlaceIsTheIslandName()
        {
            IslandMap map = IslandMap.Build(TwoIslands, 1, Cell, 3000f);
            Assert.True(map.TryGetIsland(1200f, 500f, out IslandInfo east));

            // The east island is 400 m wide: two ports 1024 m apart cannot both stand on it.
            Assert.True(map.TryGetPlaceName(1390f, 500f, 1024f, out string name));
            Assert.Equal(east.Name, name);
        }

        [Fact]
        public void LargeIslandPlacesAreUniqueWhenFarEnoughApart()
        {
            IslandMap map = IslandMap.Build((x, z) => InCircle(x, z, 0f, 0f, 3000f), 8, Cell, 4000f);
            IslandInfo island = Assert.Single(map.Islands);

            // Coastal points every 5 degrees, 20 m out to sea.
            List<(float X, float Z, string Name)> places = new List<(float X, float Z, string Name)>();
            for (int degrees = 0; degrees < 360; degrees += 5)
            {
                double radians = degrees * Math.PI / 180.0;
                float x = (float)(Math.Sin(radians) * 3020.0);
                float z = (float)(Math.Cos(radians) * 3020.0);
                Assert.True(map.TryGetPlaceName(x, z, 1024f, out string name));
                Assert.EndsWith(", " + island.Name, name);
                places.Add((x, z, name));
            }

            HashSet<string> harbours = new HashSet<string>(
                from root in IslandNames.Roots from word in IslandNames.HarbourWords select root + word + ", " + island.Name);
            Assert.All(places, p => Assert.Contains(p.Name, harbours));
            foreach ((float X, float Z, string Name) a in places)
            {
                foreach ((float X, float Z, string Name) b in places)
                {
                    float dx = a.X - b.X, dz = a.Z - b.Z;
                    if (dx * dx + dz * dz >= 1024f * 1024f) Assert.NotEqual(a.Name, b.Name);
                }
            }
        }

        [Fact]
        public void PlaceNamesAreStable()
        {
            IslandMap first = IslandMap.Build((x, z) => InCircle(x, z, 0f, 0f, 3000f), 8, Cell, 4000f);
            IslandMap second = IslandMap.Build((x, z) => InCircle(x, z, 0f, 0f, 3000f), 8, Cell, 4000f);

            for (int degrees = 0; degrees < 360; degrees += 15)
            {
                double radians = degrees * Math.PI / 180.0;
                float x = (float)(Math.Sin(radians) * 3000.0);
                float z = (float)(Math.Cos(radians) * 3000.0);
                Assert.True(first.TryGetPlaceName(x, z, 1024f, out string a));
                Assert.True(second.TryGetPlaceName(x, z, 1024f, out string b));
                Assert.Equal(a, b);
            }
        }

        [Fact]
        public void InlandPlaceUsesTheNearestCoast()
        {
            IslandMap map = IslandMap.Build((x, z) => InCircle(x, z, 0f, 0f, 3000f), 8, Cell, 4000f);

            HashSet<string> coastal = new HashSet<string>();
            for (int degrees = 0; degrees < 360; degrees++)
            {
                double radians = degrees * Math.PI / 180.0;
                Assert.True(map.TryGetPlaceName((float)(Math.Sin(radians) * 2990.0), (float)(Math.Cos(radians) * 2990.0), 1024f, out string coast));
                coastal.Add(coast);
            }

            Assert.True(map.TryGetPlaceName(0f, 2400f, 1024f, out string inland));
            Assert.Contains(inland, coastal);
            Assert.True(map.TryGetPlaceName(0f, 0f, 1024f, out string middle));
            Assert.Contains(middle, coastal);
        }

        [Fact]
        public void PlaceNameInOpenWaterIsFalse()
        {
            IslandMap map = IslandMap.Build(TwoIslands, 1, Cell, 3000f);

            Assert.False(map.TryGetPlaceName(0f, -2500f, 1024f, out string name));
            Assert.Equal("", name);
        }

        /// <summary>A square of count x count round islands, 160 m across, 256 m apart (three cells of sea between).</summary>
        private static Func<float, float, bool> ManyIslands(int count)
        {
            const float spacing = 256f;
            float start = -spacing * (count - 1) / 2f;
            return (x, z) =>
            {
                int i = (int)Math.Round((x - start) / spacing);
                int j = (int)Math.Round((z - start) / spacing);
                if (i < 0 || j < 0 || i >= count || j >= count) return false;
                return InCircle(x, z, start + i * spacing, start + j * spacing, 80f);
            };
        }
    }
}
