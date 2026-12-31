#nullable disable
using System.Collections.Generic;
using System.Linq;
using HarmonyLib;
using UnityEngine;

namespace ValheimEncounters
{
    internal static class RewardPayout
    {
        private const string Rpc = "VE_AskPayout";
        private const string RollsRpc = "VE_AskRolls";
        internal const string RollsResultRpc = "VE_RollsResult";
        internal const string LedgerKey = "VE_ledger";
        internal const float IntervalSeconds = 2f;
        private const long OwnerGraceSeconds = 15;

        internal const int Rolled = 1, ExtraHit = 2, SkyHit = 4;
        internal const int Ground = 0, Sky = 1, Extra = 2;

        private class Record
        {
            internal readonly PayoutLedger Ledger = new PayoutLedger();
            internal readonly Dictionary<long, long> Owners = new Dictionary<long, long>();
            internal string Location = string.Empty;
            internal bool Ran;
            internal int Peak;
            internal Vector3 GroundSpot, DoorSpot, CaveSpot;
        }

        private static readonly Dictionary<ZDOID, Record> records = new Dictionary<ZDOID, Record>();

        private static bool Server => ZNet.instance != null && ZNet.instance.IsServer() && ZDOMan.instance != null;

        internal static void Reset() { records.Clear(); }

        internal static void RequestRolls(ZDOID stone)
        {
            if (Server) { AnswerRolls(ZDOMan.GetSessionID(), stone); return; }
            ZPackage pkg = new ZPackage();
            pkg.Write(stone);
            ZNet.instance?.GetServerRPC()?.Invoke(RollsRpc, pkg);
        }

        internal static void Request(ZDOID stone, int kind, int paid = 0, int earned = 0, bool inCave = false)
        {
            if (Server) { Pay(ZDOMan.GetSessionID(), stone, kind, paid, earned, inCave); return; }
            ZPackage pkg = new ZPackage();
            pkg.Write(stone);
            pkg.Write(kind);
            pkg.Write(paid);
            pkg.Write(earned);
            pkg.Write(inCave);
            ZNet.instance?.GetServerRPC()?.Invoke(Rpc, pkg);
        }

        internal static void RPC_RollsResult(long sender, ZDOID stone, int rolls)
        {
            GameObject go = ZNetScene.instance != null ? ZNetScene.instance.FindInstance(stone) : null;
            EncounterStone found = go != null ? go.GetComponent<EncounterStone>() : null;
            if (found != null) { found.SetRolls(rolls); }
        }

        [HarmonyPatch(typeof(ZNet), "OnNewConnection")]
        private static class Listen
        {
            [HarmonyPostfix]
            private static void Postfix(ZNet __instance, ZNetPeer peer)
            {
                if (!__instance.IsServer()) { return; }
                peer.m_rpc.Register<ZPackage>(Rpc, (rpc, pkg) => Receive(peer, () => Pay(peer.m_uid, pkg.ReadZDOID(), pkg.ReadInt(), pkg.ReadInt(), pkg.ReadInt(), pkg.ReadBool())));
                peer.m_rpc.Register<ZPackage>(RollsRpc, (rpc, pkg) => Receive(peer, () => AnswerRolls(peer.m_uid, pkg.ReadZDOID())));
            }
        }

        private static void Receive(ZNetPeer peer, System.Action handle)
        {
            if (!Server || !peer.IsReady()) { return; }
            try { handle(); }
            catch (System.Exception ex) { Warn($"a request from {peer.m_playerName} could not be handled: {ex}"); }
        }

        private static float nextWarning;
        private static void Warn(string text)
        {
            if (Time.realtimeSinceStartup < nextWarning) { return; }
            nextWarning = Time.realtimeSinceStartup + 1f;
            Jotunn.Logger.LogWarning("[Rewards] " + text);
        }

        private static Record Allowed(long sender, ZDOID stone)
        {
            ZDO zdo = ZDOMan.instance.GetZDO(stone);
            string who = ZNet.instance.GetPeer(sender)?.m_playerName ?? "the server";
            if (zdo != null && zdo.GetPrefab() != EncounterPrefab.Hash) { Warn($"refused {who}: {stone} is not an encounter stone"); return null; }
            if (!records.TryGetValue(stone, out Record record))
            {
                if (zdo == null) { Warn($"refused {who}: there is no stone {stone}"); return null; }
                if (!StoneRegistry.Has(stone) && !IsAdmin(sender)) { Warn($"refused {who}: the stone at {zdo.GetPosition()} was not placed by the server"); return null; }
                StoneRegistry.Register(stone);
                record = records[stone] = new Record();
            }
            if (zdo != null) { See(record, zdo); }
            if (!record.Ran) { Warn($"refused {who}: the stone {stone} has not been started"); return null; }
            bool owner = zdo != null && zdo.GetOwner() == sender
                         || record.Owners.TryGetValue(sender, out long seen) && StoneRegistry.NowUnix() - seen <= OwnerGraceSeconds;
            if (!owner) { Warn($"refused {who}: does not run the stone {stone}"); return null; }
            return record;
        }

        private static bool IsAdmin(long uid)
        {
            if (uid == ZDOMan.GetSessionID()) { return true; }
            ZNetPeer peer = ZNet.instance.GetPeer(uid);
            return peer?.m_socket != null && ZNet.instance.IsAdmin(peer.m_socket.GetHostName());
        }

        private static void See(Record record, ZDO zdo)
        {
            if (record.Location.Length == 0) { record.Location = zdo.GetString(EncounterStone.EncounterKey, string.Empty); }

            bool active = zdo.GetInt(EncounterStone.StateKey, EncounterStone.StateIdle) == EncounterStone.StateActive;
            if (record.Ledger.Players == 0 && (active || zdo.GetString(EncounterStone.ParticipantsKey, string.Empty).Length > 0))
            {
                int connected = ZNet.instance.GetPeers().Count(p => p.IsReady()) + (ZNet.instance.IsDedicated() ? 0 : 1);
                record.Peak = Mathf.Max(record.Peak, connected);
            }
            if (!active) { return; }

            record.Ran = true;
            int payers = zdo.GetInt(EncounterStone.PayersKey, 0);
            if (record.Ledger.Players == 0 && payers > 0) { record.Ledger.Players = Mathf.Clamp(payers, 1, Mathf.Max(1, record.Peak)); }
            if (zdo.GetOwner() != 0L) { record.Owners[zdo.GetOwner()] = StoneRegistry.NowUnix(); }

            record.GroundSpot = zdo.GetPosition() + zdo.GetRotation() * Vector3.forward * 2f + Vector3.up * 0.5f;
            record.DoorSpot = zdo.GetVec3(EncounterStone.SkyGroundKey, zdo.GetPosition()) + Vector3.up * 0.5f;
            SkyArenaSettings sky = EncounterDefinitions.For(record.Location)?.SkyArena;
            record.CaveSpot = sky != null ? EncounterStone.SkyPayoutSpot(zdo.GetPosition(), zdo.GetRotation(), sky) : record.DoorSpot;
        }

        internal static void Tick()
        {
            if (!Server) { return; }
            foreach (ZDOID id in StoneRegistry.All)
            {
                ZDO zdo = ZDOMan.instance.GetZDO(id);
                if (zdo == null || zdo.GetPrefab() != EncounterPrefab.Hash) { continue; }
                if (!records.TryGetValue(id, out Record record)) { record = records[id] = new Record(); }
                See(record, zdo);
            }
        }

        internal static void Restore(ZDO stone)
        {
            Record record = records[stone.m_uid] = new Record();
            PayoutLedger ledger = record.Ledger;
            int state = stone.GetInt(EncounterStone.StateKey, EncounterStone.StateIdle);
            bool known = ledger.Decode(stone.GetString(LedgerKey, string.Empty));
            if (state != EncounterStone.StateIdle)
            {
                if (state == EncounterStone.StateSpent) { ledger.Close(); }
                if (!known) { ledger.Rolls = stone.GetInt(EncounterStone.RollsKey, 0); ledger.Players = stone.GetInt(EncounterStone.PayersKey, 0); }
                ledger.Paid = Mathf.Max(ledger.Paid, PayoutLedger.Floor(stone.GetInt(EncounterStone.PaidKey, 0)));
                ledger.SkyPaid |= stone.GetBool(EncounterStone.SkyClaimedKey, false);
                ledger.Cap = PayoutLedger.Floor(stone.GetInt(EncounterStone.EarnedKey, 0));
            }
            See(record, stone);
        }

        [HarmonyPatch(typeof(ZDOMan), nameof(ZDOMan.PrepareSave))]
        private static class OnSave
        {
            [HarmonyPrefix]
            private static void Prefix()
            {
                try { if (Server) { Save(); } }
                catch (System.Exception ex) { Jotunn.Logger.LogError($"[Rewards] could not save what the stones have paid: {ex}"); }
            }
        }

        private static void Save()
        {
            foreach (KeyValuePair<ZDOID, Record> pair in records)
            {
                ZDO zdo = ZDOMan.instance.GetZDO(pair.Key);
                if (zdo == null || zdo.GetPrefab() != EncounterPrefab.Hash) { continue; }
                See(pair.Value, zdo);
                bool changed = Keep(zdo, LedgerKey, pair.Value.Ledger.Encode());
                if (pair.Value.Location.Length > 0) { changed |= Keep(zdo, EncounterStone.EncounterKey, pair.Value.Location); }
                if (changed) { ZDOMan.instance.SetDirtySector(zdo); }
            }
        }

        private static bool Keep(ZDO zdo, string key, string value) =>
            zdo.GetString(key, string.Empty) != value && ZDOExtraData.Set(zdo.m_uid, key.GetStableHashCode(), value);

        private static void AnswerRolls(long sender, ZDOID stone)
        {
            Record record = Allowed(sender, stone);
            if (record == null) { return; }
            if (record.Ledger.Rolls == 0)
            {
                EncounterDefinition def = EncounterDefinitions.For(record.Location);
                int rolls = Rolled;
                if (def?.ExtraWave != null && Random.value * 100f < def.ExtraWaveChance) { rolls |= ExtraHit; }
                if (def?.SkyArena?.Wave != null && Random.value * 100f < def.SkyArena.Chance) { rolls |= SkyHit; }
                record.Ledger.Rolls = rolls;
                Jotunn.Logger.LogInfo($"[Rolls] {record.Location}: bonus wave {(rolls & ExtraHit) != 0}, sky {(rolls & SkyHit) != 0}");
            }
            if (sender == ZDOMan.GetSessionID()) { RPC_RollsResult(sender, stone, record.Ledger.Rolls); }
            else { ZRoutedRpc.instance.InvokeRoutedRPC(sender, RollsResultRpc, stone, record.Ledger.Rolls); }
        }

        private static void Pay(long sender, ZDOID stone, int kind, int paid, int earned, bool inCave)
        {
            Record record = Allowed(sender, stone);
            if (record == null) { return; }
            string location = record.Location;
            int players = Mathf.Max(1, record.Ledger.Players);
            PayoutEntry payout = PayoutConfig.For(location);
            if (payout == null) { Warn($"no payouts for '{location}' on the server; nothing paid"); return; }

            switch (kind)
            {
                case Extra:
                    if (!record.Ledger.Extra()) { Warn($"{location}: bonus wave rewards asked for, but it was not rolled or is already paid"); return; }
                    Drop(payout.BonusWave, players, 0, 100, record.GroundSpot);
                    Jotunn.Logger.LogInfo($"[Rewards] {location}: bonus wave rewards for {players} player(s)");
                    return;

                case Sky:
                    if (!record.Ledger.Sky()) { Warn($"{location}: sky rewards asked for, but the sky was not rolled or is already paid"); return; }
                    Drop(payout.Sky, players, 0, 100, inCave ? record.CaveSpot : record.DoorSpot);
                    Jotunn.Logger.LogInfo($"[Rewards] {location}: sky rewards for {players} player(s)");
                    return;

                case Ground:
                    if (!record.Ledger.Ground(paid, earned, out int from, out int to)) { Warn($"{location}: {earned}% asked for, nothing left to pay (paid {record.Ledger.Paid}%, at most {record.Ledger.Cap}%)"); return; }
                    Drop(payout.Ground, players, from, to, record.GroundSpot);
                    if (to >= 100) { RollBonus(location, payout, players, record.GroundSpot); }
                    Jotunn.Logger.LogInfo($"[Rewards] {location}: paid {from}% -> {to}% for {players} player(s)");
                    return;

                default:
                    Warn($"{location}: unknown payout {kind}");
                    return;
            }
        }

        private static void Drop(Dictionary<string, int> rewards, int players, int from, int to, Vector3 at)
        {
            foreach (KeyValuePair<string, int> reward in rewards) { WaveRoller.SpawnItems(reward.Key, PayoutLedger.Share(reward.Value, players, from, to), at); }
        }

        private static void RollBonus(string location, PayoutEntry payout, int players, Vector3 at)
        {
            foreach (BonusReward bonus in payout.Rolls)
            {
                int rolls = bonus.PerPlayer ? players : 1, hits = 0;
                for (int i = 0; i < rolls; i++)
                {
                    if (Random.value * 100f >= bonus.Chance) { continue; }
                    hits++;
                    string item = bonus.RollItem();
                    if (item != null) { WaveRoller.SpawnItems(item, Mathf.Max(0, bonus.Amount), at); }
                    Jotunn.Logger.LogInfo($"[Rewards] {location}: bonus hit {item}");
                }
                Jotunn.Logger.LogInfo($"[Rewards] {location}: bonus {bonus.Item} {hits}/{rolls} roll(s) at {bonus.Chance}%");
            }
        }
    }
}
