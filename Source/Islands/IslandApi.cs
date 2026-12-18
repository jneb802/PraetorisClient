using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Threading.Tasks;
using HarmonyLib;
using UnityEngine;

namespace PraetorisClient.Islands
{
    /// <summary>
    /// Public island API for other mods. Call it without a hard dependency, for example through
    /// <c>Chainloader.PluginInfos["warpalicious.PraetorisClient"]</c> and reflection on
    /// <c>PraetorisClient.Islands.IslandApi</c>. All methods return false when no world is loaded or the position is
    /// not on (or near) an island. Results are the same on the server and on every client for the same world.
    /// </summary>
    public static class IslandApi
    {
        /// <summary>Changes when a method signature changes.</summary>
        public const int Version = 1;

        /// <summary>The island at the position. In water, the nearest island within 192 m.</summary>
        public static bool TryGetIsland(Vector3 position, out int islandId, out string islandName)
        {
            islandId = -1;
            islandName = "";
            IslandMap? map = IslandDetection.Get();
            if (map == null || !map.TryGetIsland(position.x, position.z, out IslandInfo island)) return false;
            islandId = island.Id;
            islandName = island.Name;
            return true;
        }

        public static bool TryGetIslandName(Vector3 position, out string islandName) =>
            TryGetIsland(position, out _, out islandName);

        /// <summary>
        /// A place name that is unique in the world for places at least <paramref name="minSpacing"/> metres apart
        /// (for example ports). A small island gives its own name ("Ravnholm"); on a larger one each stretch of coast
        /// has its own harbour name, followed by the island name ("Ulfvik, Ravnland").
        /// </summary>
        public static bool TryGetPlaceName(Vector3 position, float minSpacing, out string placeName)
        {
            placeName = "";
            IslandMap? map = IslandDetection.Get();
            return map != null && map.TryGetPlaceName(position.x, position.z, minSpacing, out placeName);
        }

        /// <summary>The island at the position, with no coast search: -1 in water. For map tools.</summary>
        public static int GetIslandIdAt(Vector3 position)
        {
            IslandMap? map = IslandDetection.Get();
            return map != null && map.TryGetIsland(position.x, position.z, out IslandInfo island, 0f) ? island.Id : -1;
        }

        /// <summary>All islands of the loaded world, in id order. Empty when no world is loaded.</summary>
        public static IReadOnlyList<IslandInfo> GetIslands()
        {
            IslandMap? map = IslandDetection.Get();
            return map != null ? map.Islands : Array.Empty<IslandInfo>();
        }
    }

    /// <summary>Builds the island map once per world load, on a worker thread when it can.</summary>
    internal static class IslandDetection
    {
        private const int WaitMilliseconds = 30000;
        private static readonly object Gate = new object();
        private static WorldGenerator? _world;
        private static Task<IslandMap?>? _build;
        private static bool _loggedWait;

        /// <summary>A new or closed world: forget the old map.</summary>
        internal static void Reset()
        {
            lock (Gate)
            {
                _world = null;
                _build = null;
                _loggedWait = false;
            }
        }

        /// <summary>Starts the build on a worker thread if it has not started for the current world.</summary>
        internal static void StartInBackground() => Begin(true);

        /// <summary>The map if its build has finished; never waits. For per-frame callers such as the minimap label.</summary>
        internal static IslandMap? GetIfReady()
        {
            WorldGenerator? world = WorldGenerator.instance;
            Task<IslandMap?>? build;
            lock (Gate)
            {
                build = ReferenceEquals(_world, world) ? _build : null;
            }

            return build != null && build.Status == TaskStatus.RanToCompletion ? build.Result : null;
        }

        internal static IslandMap? Get()
        {
            Task<IslandMap?>? build = Begin(false);
            if (build == null) return null;
            if (!build.IsCompleted)
            {
                if (!_loggedWait)
                {
                    _loggedWait = true;
                    PraetorisClientPlugin.Log.LogInfo("Island detection: a query waits for the build to finish.");
                }

                if (!build.Wait(WaitMilliseconds)) return null;
            }

            return build.Status == TaskStatus.RanToCompletion ? build.Result : null;
        }

        private static Task<IslandMap?>? Begin(bool background)
        {
            WorldGenerator? world = WorldGenerator.instance;
            if (world == null || world.m_world == null || world.m_world.m_menu) return null;
            lock (Gate)
            {
                if (_build != null && ReferenceEquals(_world, world)) return _build;
                _world = world;
                _loggedWait = false;
                if (background)
                {
                    _build = Task.Run(() => Build(world));
                }
                else
                {
                    TaskCompletionSource<IslandMap?> done = new TaskCompletionSource<IslandMap?>();
                    done.SetResult(Build(world));
                    _build = done.Task;
                }

                return _build;
            }
        }

        private static IslandMap? Build(WorldGenerator world)
        {
            try
            {
                float waterLevel = ZoneSystem.instance != null ? ZoneSystem.instance.m_waterLevel : 30f;
                long before = GC.GetTotalMemory(false);
                Stopwatch clock = Stopwatch.StartNew();
                IslandMap map = IslandMap.Build((x, z) => IsLand(world, x, z, waterLevel), world.m_world.m_seed);
                clock.Stop();
                long after = GC.GetTotalMemory(false);
                int grid = map.Size;
                long peak = (long)grid * grid * (4 + 4 + 4 + 2);
                PraetorisClientPlugin.Log.LogInfo(
                    $"Island detection: {map.Islands.Count} islands on a {grid}x{grid} grid of {map.CellSize:F0} m cells " +
                    $"in {clock.ElapsedMilliseconds} ms (seed {world.m_world.m_seed}, thread {(Task.CurrentId.HasValue ? "worker" : "main")}); " +
                    $"kept {map.ApproximateBytes / 1024} KB, temporary arrays {peak / 1024} KB, managed heap change {(after - before) / 1024} KB.");
                return map;
            }
            catch (Exception error)
            {
                PraetorisClientPlugin.Log.LogError($"Island detection failed: {error}");
                return null;
            }
        }

        /// <summary>
        /// Water shallower than this is land: the dark shore and marsh that the game map draws next to an island.
        /// </summary>
        private const float ShoreDepth = 2f;

        /// <summary>
        /// A cell is land when the generated terrain is above the water level, or under less than
        /// <see cref="ShoreDepth"/> m of water. This is what the game map shows as land. The terrain height includes
        /// rivers and the sea that the game cuts at the Ashlands and Deep North borders.
        /// </summary>
        private static bool IsLand(WorldGenerator world, float x, float z, float waterLevel) =>
            world.GetHeight(x, z) > waterLevel - ShoreDepth;
    }

    [HarmonyPatch(typeof(WorldGenerator), nameof(WorldGenerator.Initialize))]
    internal static class IslandWorldInitializePatch
    {
        private static void Postfix() => IslandDetection.Reset();
    }

    [HarmonyPatch(typeof(WorldGenerator), nameof(WorldGenerator.Deitialize))]
    internal static class IslandWorldDeinitializePatch
    {
        private static void Postfix() => IslandDetection.Reset();
    }

    /// <summary>A client builds the map on a worker thread once its player spawns, after the server's config is synced.</summary>
    [HarmonyPatch(typeof(Game), nameof(Game.SpawnPlayer))]
    internal static class IslandSpawnPatch
    {
        private static void Postfix()
        {
            if (ZNet.instance != null && !ZNet.instance.IsDedicated()) IslandDetection.StartInBackground();
        }
    }
}
