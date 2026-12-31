#nullable disable
using System;
using System.Collections;
using System.Collections.Generic;
using UnityEngine;

namespace ValheimEncounters
{
    internal static class StoneRegistry
    {
        internal const float IntervalSeconds = 60f;
        private const double SpentGraceSeconds = 5 * 60;

        private static readonly HashSet<ZDOID> stones = new HashSet<ZDOID>();
        private static readonly List<ZDOID> scratch = new List<ZDOID>();
        private static bool built;
        private static bool building;

        internal static bool Ready { get { return built; } }
        internal static IEnumerable<ZDOID> All { get { return stones; } }
        internal static bool Has(ZDOID id) { return stones.Contains(id); }

        internal static long NowUnix() { return DateTimeOffset.UtcNow.ToUnixTimeSeconds(); }

        internal static int UsableIn(Heightmap.Biome biome)
        {
            int n = 0;
            foreach (ZDOID id in stones)
            {
                ZDO zdo = ZDOMan.instance.GetZDO(id);
                if (zdo == null || zdo.GetInt(EncounterStone.StateKey, EncounterStone.StateIdle) == EncounterStone.StateSpent || EncounterStone.RunOver(zdo)) { continue; }
                if (BiomeOf(zdo) == biome) { n++; }
            }
            return n;
        }

        internal static Heightmap.Biome BiomeOf(ZDO zdo)
        {
            int saved = zdo.GetInt(EncounterStone.BiomeKey, 0);
            if (saved != 0) { return (Heightmap.Biome)saved; }
            Vector3 p = zdo.GetPosition();
            return WorldGenerator.instance.GetBiome(p.x, p.z);
        }

        internal static int DestroyAll()
        {
            int n = 0;
            foreach (ZDOID id in stones)
            {
                ZDO zdo = ZDOMan.instance.GetZDO(id);
                if (zdo == null) { continue; }
                ZDO fire = ZDOMan.instance.GetZDO(zdo.GetConnectionZDOID(ZDOExtraData.ConnectionType.Spawned));
                if (fire != null) { fire.SetOwner(ZDOMan.GetSessionID()); ZDOMan.instance.DestroyZDO(fire); }
                zdo.SetOwner(ZDOMan.GetSessionID());
                ZDOMan.instance.DestroyZDO(zdo);
                n++;
            }
            stones.Clear();
            return n;
        }

        internal static void Reset()
        {
            stones.Clear();
            built = false;
            building = false;
        }

        internal static void Register(ZDOID id)
        {
            if (id != ZDOID.None && IsServer()) { stones.Add(id); }
        }

        internal static void Tick()
        {
            if (!IsServer() || ZDOMan.instance == null || EncounterPrefab.Prefab == null) { return; }
            if (!built)
            {
                if (!building && EncountersFeature.Runner != null)
                {
                    building = true;
                    EncountersFeature.Runner.StartCoroutine(Build());
                }
                return;
            }
            CleanSpent();
        }

        private static IEnumerator Build()
        {
            List<ZDO> found = new List<ZDO>();
            int index = 0;
            while (!ZDOMan.instance.GetAllZDOsWithPrefabIterative(EncounterPrefab.Name, found, ref index)) { yield return null; }
            foreach (ZDO zdo in found) { stones.Add(zdo.m_uid); }
            built = true;
            building = false;
            Jotunn.Logger.LogInfo($"[Stones] {stones.Count} encounter stone(s) in the world");
            CleanSpent();
        }

        private static void CleanSpent()
        {
            long now = NowUnix();
            scratch.Clear();
            foreach (ZDOID id in stones)
            {
                ZDO zdo = ZDOMan.instance.GetZDO(id);
                if (zdo == null) { scratch.Add(id); continue; }
                if (zdo.GetInt(EncounterStone.StateKey, EncounterStone.StateIdle) != EncounterStone.StateSpent) { continue; }
                long spentAt = zdo.GetLong(EncounterStone.SpentAtKey, 0L);
                if (now - spentAt < SpentGraceSeconds && !TestFlags.SkipGrace) { continue; }
                Jotunn.Logger.LogInfo($"[Stones] Removing used stone at {zdo.GetPosition()}");
                zdo.SetOwner(ZDOMan.GetSessionID());
                ZDOMan.instance.DestroyZDO(zdo);
                scratch.Add(id);
            }
            foreach (ZDOID id in scratch) { stones.Remove(id); }
            scratch.Clear();
        }

        private static bool IsServer() { return ZNet.instance != null && ZNet.instance.IsServer(); }
    }
}
