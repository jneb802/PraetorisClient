#nullable disable
using System.Collections.Generic;
using System.Linq;
using HarmonyLib;
using UnityEngine;

namespace ValheimEncounters
{
    internal static class ClosedWorld
    {
        private const float SameStone = 3f;
        private const float OldCreatureRange = 66f;
        private static readonly int RunnerHash = "VF_api_challenge_runner".GetStableHashCode();
        private static readonly int FortressActive = "shrine_challenge_active".GetStableHashCode();
        private static readonly int FortressCreature = "VFDrops".GetStableHashCode();

        [HarmonyPatch(typeof(ZNet), "ServerLoadWorld")]
        private static class AfterLoad
        {
            [HarmonyPostfix]
            private static void Postfix()
            {
                if (ZNet.m_loadError || ZDOMan.instance == null) { return; }
                try { AbandonAll(); }
                catch (System.Exception ex) { Jotunn.Logger.LogError($"[Closed] could not end the runs of the last session: {ex}"); }
            }
        }

        internal static void AbandonAll()
        {
            List<ZDO> stones = new List<ZDO>(), pieces = new List<ZDO>(), piles = new List<ZDO>(), cave = new List<ZDO>();
            foreach (ZDO zdo in ZDOMan.instance.m_objectsByID.Values)
            {
                if (zdo.GetPrefab() == EncounterPrefab.Hash)
                {
                    RewardPayout.Restore(zdo);
                    int state = zdo.GetInt(EncounterStone.StateKey, EncounterStone.StateIdle);
                    if (state == EncounterStone.StateActive || state == EncounterStone.StateSinking) { stones.Add(zdo); }
                }
                else if (SkyBuild.CaveOf(zdo) != Vector3.zero) { cave.Add(zdo); }
                else if (zdo.GetVec3(ArenaPiece.OwnerPosKey, Vector3.zero) != Vector3.zero) { pieces.Add(zdo); }
                else if (zdo.GetVec3(EncounterStone.PileKey, Vector3.zero) != Vector3.zero) { piles.Add(zdo); }
            }

            List<ZDO> kept = stones.Where(KeepsCave).ToList();
            List<ZDO> old = cave.Where(z => !kept.Any(s => Utils.DistanceXZ(SkyBuild.CaveOf(z), s.GetPosition()) < SameStone)).ToList();
            foreach (ZDO part in old) { Remove(part); }
            if (old.Count > 0) { Jotunn.Logger.LogInfo($"[Closed] removed {old.Count} cave part(s)"); }

            foreach (ZDO stone in stones)
            {
                Vector3 at = stone.GetPosition();
                stone.SetOwner(ZDOMan.GetSessionID());
                List<ZDO> near = Near(at);

                stone.Set(EncounterStone.PropsKey, Ids(pieces.Where(z => Belongs(z, ArenaPiece.OwnerPosKey, at))));
                stone.Set(EncounterStone.RewardsKey, Ids(piles.Where(z => Belongs(z, EncounterStone.PileKey, at))));
                stone.Set(EncounterStone.SkyPiecesKey, Ids(near.Where(z => IsSkyPiece(z, stone, at))));
                stone.Set(EncounterStone.HandleKey, string.Empty);

                if (kept.Contains(stone))
                {
                    string parts = Ids(cave.Where(z => z.IsValid() && Utils.DistanceXZ(SkyBuild.CaveOf(z), at) < SameStone && !IsCreature(z)));
                    stone.Set(EncounterStone.SkyNetKey, parts.Length > 0 ? parts : "none");
                    EndFortressRun(stone, at, near);
                    EndCaveFight(stone, live: false);
                    Jotunn.Logger.LogInfo($"[Closed] the cave at {at} stays: a player logged off in it");
                    continue;
                }

                if (stone.GetInt(EncounterStone.StateKey, EncounterStone.StateIdle) == EncounterStone.StateActive)
                {
                    stone.Set(EncounterStone.ClosedKey, true);
                    EndFortressRun(stone, at, near);
                    Jotunn.Logger.LogInfo($"[Closed] the run at {at} was cut off by the world closing: it will be abandoned");
                }
                if (stone.GetInt(EncounterStone.SkyStageKey, 0) != 0) { ClearCave(stone, at, near); }
            }
        }

        private static bool KeepsCave(ZDO stone) =>
            stone.GetInt(EncounterStone.StateKey, EncounterStone.StateIdle) == EncounterStone.StateActive && stone.GetInt(EncounterStone.SkyStageKey, 0) != 0
            && EncounterDefinitions.For(stone.GetString(EncounterStone.EncounterKey, string.Empty))?.SkyArena != null && CaveKeep.TakeSaved(stone, StoneRegistry.NowUnix());

        private static bool IsCreature(ZDO zdo)
        {
            GameObject prefab = ZNetScene.instance != null ? ZNetScene.instance.GetPrefab(zdo.GetPrefab()) : null;
            return prefab != null && prefab.GetComponent<Character>() != null;
        }

        internal static void EndCaveFight(ZDO stone, bool live)
        {
            Vector3 at = stone.GetPosition();
            int gone = 0;
            foreach (ZDO zdo in Near(at))
            {
                if (!zdo.IsValid() || !InCave(stone, at, zdo.GetPosition())) { continue; }
                GameObject prefab = ZNetScene.instance != null ? ZNetScene.instance.GetPrefab(zdo.GetPrefab()) : null;
                Character creature = prefab != null ? prefab.GetComponent<Character>() : null;
                bool spawner = prefab != null && (prefab.GetComponent<CreatureSpawner>() != null || prefab.GetComponent<SpawnArea>() != null);
                bool wild = creature != null ? !(creature is Player) && creature.m_faction != Character.Faction.PlayerSpawned && !zdo.GetBool(ZDOVars.s_tamed, creature.m_tamed)
                                             : zdo.GetInt(FortressCreature, -1) != -1 && !zdo.GetBool(ZDOVars.s_tamed);
                if (zdo.GetPrefab() != RunnerHash && !spawner && !(wild && SkyBuild.CaveOf(zdo) == Vector3.zero)) { continue; }
                Remove(zdo, live);
                gone++;
            }
            stone.Set(EncounterStone.SkyHandleKey, string.Empty);
            stone.RemoveLong(EncounterStone.SkyOutAtKey.GetStableHashCode());
            int stage = stone.GetInt(EncounterStone.SkyStageKey, 0);
            if (stage == EncounterStone.SkyOpen || stage == EncounterStone.SkyFight)
            {
                stone.Set(EncounterStone.SkyAbandonedKey, true);
                stone.Set(EncounterStone.SkyStageKey, EncounterStone.SkyEnding);
            }
            Jotunn.Logger.LogInfo($"[Sky] the fight in the cave at {at} is over ({gone} run(s), creature(s) and spawner(s) removed); the cave stays");
        }

        internal static void RemoveCave(ZDO stone)
        {
            Vector3 at = stone.GetPosition();
            stone.SetOwner(ZDOMan.GetSessionID());
            List<ZDO> near = Near(at);
            foreach (ZDO part in near.Where(z => z.IsValid() && Belongs(z, SkyBuild.CaveKeyName, at)).ToList()) { Remove(part, live: true); }
            ClearCave(stone, at, near.Where(z => z.IsValid() && !Belongs(z, SkyBuild.CaveKeyName, at)).ToList(), live: true);
            stone.Set(EncounterStone.ClosedKey, true);
        }

        private static void EndFortressRun(ZDO stone, Vector3 at, List<ZDO> near)
        {
            List<ZDO> runs = near.Where(z => z.IsValid() && z.GetPrefab() == RunnerHash
                                             && (Utils.DistanceXZ(z.GetPosition(), at) < SameStone || InCave(stone, at, z.GetPosition()))).ToList();
            if (runs.Count == 0) { return; }
            foreach (ZDO run in runs) { Remove(run); }
            if (near.Any(z => z.IsValid() && z.GetBool(FortressActive))) { return; }
            int gone = 0;
            foreach (ZDO zdo in near)
            {
                if (!zdo.IsValid() || zdo.GetInt(FortressCreature, -1) == -1 || zdo.GetBool(ZDOVars.s_tamed)) { continue; }
                if (Utils.DistanceXZ(zdo.GetPosition(), at) > OldCreatureRange) { continue; }
                Remove(zdo);
                gone++;
            }
            Jotunn.Logger.LogInfo($"[Closed] removed the Fortress run and {gone} creature(s) at {at}");
        }

        private static void ClearCave(ZDO stone, Vector3 at, List<ZDO> near, bool live = false)
        {
            Vector3 ground = stone.GetVec3(EncounterStone.SkyGroundKey, at + Vector3.up * 0.5f);
            int moved = 0;
            foreach (ZDO zdo in near)
            {
                if (!zdo.IsValid() || !InCave(stone, at, zdo.GetPosition())) { continue; }
                GameObject prefab = ZNetScene.instance != null ? ZNetScene.instance.GetPrefab(zdo.GetPrefab()) : null;
                if (prefab == null) { continue; }
                Character creature = prefab.GetComponent<Character>();
                bool tame = creature != null && (zdo.GetBool(ZDOVars.s_tamed, creature.m_tamed) || creature.m_faction == Character.Faction.PlayerSpawned);
                bool tomb = prefab.GetComponent<TombStone>() != null;
                if (tame || tomb || prefab.GetComponent<ItemDrop>() != null)
                {
                    float turn = moved++ * 2.4f;
                    Vector3 to = ground + new Vector3(Mathf.Cos(turn), 0.5f, Mathf.Sin(turn));
                    zdo.SetOwner(ZDOMan.GetSessionID());
                    zdo.SetPosition(to);
                    if (tomb) { zdo.Set(ZDOVars.s_spawnPoint, to); }
                }
                else if (creature != null && !(creature is Player) || prefab.GetComponent<CreatureSpawner>() != null || prefab.GetComponent<SpawnArea>() != null)
                {
                    Remove(zdo, live);
                }
            }
            if (moved > 0) { Jotunn.Logger.LogInfo($"[Closed] moved {moved} item(s), tombstone(s) or tame creature(s) from the cave to the ground at {ground}"); }
            EncounterStone.RemoveSkyKeys(stone);
            stone.Set(EncounterStone.SkyClosedKey, true);
        }

        internal static bool InCave(ZDO stone, Vector3 at, Vector3 p)
        {
            if (stone.GetInt(EncounterStone.SkyStageKey, 0) == 0) { return false; }
            SkyArenaSettings sky = EncounterDefinitions.For(stone.GetString(EncounterStone.EncounterKey, string.Empty))?.SkyArena ?? new SkyArenaSettings();
            return new CaveMark { Stone = at, Height = sky.Height }.InBox(p);
        }

        private static bool IsSkyPiece(ZDO zdo, ZDO stone, Vector3 at)
        {
            if (!zdo.IsValid() || zdo.GetInt(SkyRewards.FilledKey, -1) == -1) { return false; }
            SkyReward sky = EncounterDefinitions.For(stone.GetString(EncounterStone.EncounterKey, string.Empty))?.SkyReward;
            Vector3 p = zdo.GetPosition();
            return sky != null && Utils.DistanceXZ(p, at) < 1f && Mathf.Abs(p.y - at.y - sky.Height) < 1f;
        }

        private static bool Belongs(ZDO zdo, string key, Vector3 at) => zdo.IsValid() && Utils.DistanceXZ(zdo.GetVec3(key, Vector3.zero), at) < SameStone;

        private static string Ids(IEnumerable<ZDO> zdos) => EncounterArena.Encode(zdos.Select(z => z.m_uid).ToList());

        private static List<ZDO> Near(Vector3 at)
        {
            List<ZDO> found = new List<ZDO>();
            HashSet<ZoneSystem.SectorIndex> visited = new HashSet<ZoneSystem.SectorIndex>();
            Vector2s zone = ZoneSystem.GetZone(at);
            for (int x = -2; x <= 2; x++)
            {
                for (int y = -2; y <= 2; y++) { ZDOMan.instance.FindObjects(new Vector2s(zone.x + x, zone.y + y), found, visited); }
            }
            return found;
        }

        private static void Remove(ZDO zdo, bool live = false)
        {
            if (!live) { ZDOMan.instance.HandleDestroyedZDO(zdo.m_uid); return; }
            zdo.SetOwner(ZDOMan.GetSessionID());
            ZDOMan.instance.DestroyZDO(zdo);
        }
    }
}
