#nullable disable
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using HarmonyLib;
using UnityEngine;

namespace ValheimEncounters
{
    internal static class CaveKeep
    {
        internal const long KeepSeconds = 24 * 60 * 60;
        internal const float IntervalSeconds = 2f;
        private const uint Outrank = 20;

        internal const string AwayKey = "VE_sky_away";
        internal const string SavedKey = "VE_sky_saved";

        private static HashSet<long> seen = new HashSet<long>();

        internal static void Reset() { seen.Clear(); }

        internal static Dictionary<long, long> Parse(string text)
        {
            Dictionary<long, long> list = new Dictionary<long, long>();
            foreach (string entry in (text ?? string.Empty).Split(';'))
            {
                string[] parts = entry.Split('|');
                if (parts.Length == 2 && long.TryParse(parts[0], NumberStyles.Integer, CultureInfo.InvariantCulture, out long id)
                    && long.TryParse(parts[1], NumberStyles.Integer, CultureInfo.InvariantCulture, out long at)) { list[id] = at; }
            }
            return list;
        }

        internal static string Encode(Dictionary<long, long> list) =>
            string.Join(";", list.OrderBy(e => e.Key).Select(e => e.Key.ToString(CultureInfo.InvariantCulture) + "|" + e.Value.ToString(CultureInfo.InvariantCulture)));

        private static Dictionary<long, long> Fresh(Dictionary<long, long> list, long now) => list.Where(e => now - e.Value < KeepSeconds).ToDictionary(e => e.Key, e => e.Value);

        internal static bool AnyAway(ZDO stone) => stone.GetString(AwayKey, string.Empty).Length > 0;

        private static void Write(ZDO stone, string key, Dictionary<long, long> list)
        {
            string text = Encode(list);
            if (stone.GetString(key, string.Empty) == text) { return; }
            if (text.Length == 0) { stone.RemoveString(key.GetStableHashCode()); }
            stone.Set(key, text);
            Win(stone);
        }

        private static void Win(ZDO stone) { if (!stone.IsOwner()) { stone.DataRevision += Outrank; } }

        internal static bool TakeSaved(ZDO stone, long now)
        {
            Dictionary<long, long> list = Parse(stone.GetString(AwayKey, string.Empty));
            foreach (KeyValuePair<long, long> e in Parse(stone.GetString(SavedKey, string.Empty))) { list[e.Key] = e.Value; }
            list = Fresh(list, now);
            Write(stone, AwayKey, list);
            Write(stone, SavedKey, new Dictionary<long, long>());
            return list.Count > 0;
        }

        private static bool Server => ZNet.instance != null && ZNet.instance.IsServer() && ZDOMan.instance != null;

        private static List<ZDO> Characters(ZNetPeer except = null)
        {
            List<ZDOID> ids = new List<ZDOID> { ZNet.instance.LocalPlayerCharacterID };
            foreach (ZNetPeer peer in ZNet.instance.GetPeers()) { if (peer != except) { ids.Add(peer.m_characterID); } }
            return ids.Where(id => !id.IsNone()).Select(id => ZDOMan.instance.GetZDO(id)).Where(z => z != null && z.GetLong(ZDOVars.s_playerID, 0L) != 0L).ToList();
        }

        private static bool Alive(ZDO character) => !character.GetBool(ZDOVars.s_dead);

        private static ZDO CaveAround(Vector3 p) => Caves().Where(s => ClosedWorld.InCave(s, s.GetPosition(), p)).OrderBy(s => Utils.DistanceXZ(s.GetPosition(), p)).FirstOrDefault();

        private static IEnumerable<ZDO> Caves() => StoneRegistry.All.Select(id => ZDOMan.instance.GetZDO(id))
            .Where(z => z != null && z.GetInt(EncounterStone.StateKey, EncounterStone.StateIdle) == EncounterStone.StateActive && z.GetInt(EncounterStone.SkyStageKey, 0) != 0);

        private static bool SomeoneNear(Vector3 at, ZNetPeer except = null)
        {
            if (!ZNet.instance.IsDedicated() && ZNetScene.InActiveArea(at, ZNet.instance.GetReferencePosition())) { return true; }
            return ZNet.instance.GetPeers().Any(p => p != except && p.IsReady() && ZNetScene.InActiveArea(at, p.GetRefPos()));
        }

        [HarmonyPatch(typeof(ZNet), nameof(ZNet.Disconnect))]
        private static class OnDisconnect
        {
            [HarmonyPrefix]
            private static void Prefix(ZNetPeer peer)
            {
                try { if (peer != null && Server) { Left(peer); } }
                catch (System.Exception ex) { Jotunn.Logger.LogError($"[Sky] could not note a player who logged off: {ex}"); }
            }
        }

        private static void Left(ZNetPeer peer)
        {
            ZDO character = peer.m_characterID.IsNone() ? null : ZDOMan.instance.GetZDO(peer.m_characterID);
            long player = character != null ? character.GetLong(ZDOVars.s_playerID, 0L) : 0L;
            if (player == 0L || !Alive(character)) { return; }
            ZDO stone = CaveAround(character.GetPosition());
            if (stone == null) { return; }
            Vector3 at = stone.GetPosition();
            bool last = !Characters(peer).Any(c => Alive(c) && ClosedWorld.InCave(stone, at, c.GetPosition()));
            bool near = SomeoneNear(at, peer);
            Note(stone, player, StoneRegistry.NowUnix(), last, near);
            Jotunn.Logger.LogInfo($"[Sky] a player logged off in the cave of the stone at {at}: it stays for them{(last ? "; nobody else is in there, so the run is abandoned" : string.Empty)}");
        }

        internal static void Note(ZDO stone, long player, long now, bool last, bool near)
        {
            if (!near) { stone.SetOwner(ZDOMan.GetSessionID()); }
            Dictionary<long, long> list = Parse(stone.GetString(AwayKey, string.Empty));
            list[player] = now;
            Write(stone, AwayKey, list);
            int stage = stone.GetInt(EncounterStone.SkyStageKey, 0);
            if (!last || stage != EncounterStone.SkyOpen && stage != EncounterStone.SkyFight) { return; }
            stone.Set(EncounterStone.SkyAbandonedKey, true);
            Win(stone);
            if (!near) { ClosedWorld.EndCaveFight(stone, live: true); }
        }

        [HarmonyPatch(typeof(ZDOMan), nameof(ZDOMan.PrepareSave))]
        private static class OnSave
        {
            [HarmonyPrefix]
            private static void Prefix()
            {
                try { if (Server) { NoteInside(StoneRegistry.NowUnix()); } }
                catch (System.Exception ex) { Jotunn.Logger.LogError($"[Sky] could not note who is in a cave: {ex}"); }
            }
        }

        internal static void NoteInside(long now)
        {
            Dictionary<ZDO, Dictionary<long, long>> inside = Caves().ToDictionary(s => s, s => new Dictionary<long, long>());
            if (inside.Count == 0) { return; }
            foreach (ZDO character in Characters().Where(Alive))
            {
                ZDO stone = CaveAround(character.GetPosition());
                if (stone != null) { inside[stone][character.GetLong(ZDOVars.s_playerID, 0L)] = now; }
            }
            foreach (KeyValuePair<ZDO, Dictionary<long, long>> cave in inside) { Write(cave.Key, SavedKey, cave.Value); }
        }

        internal static void Tick()
        {
            if (!Server || !StoneRegistry.Ready) { return; }
            HashSet<long> here = new HashSet<long>(Characters().Select(c => c.GetLong(ZDOVars.s_playerID, 0L)));
            HashSet<long> back = new HashSet<long>(here.Where(seen.Contains));
            seen = here;
            foreach (ZDO stone in Caves().Where(AnyAway).ToList()) { Update(stone, back, StoneRegistry.NowUnix(), SomeoneNear(stone.GetPosition())); }
        }

        internal static void Update(ZDO stone, HashSet<long> back, long now, bool near)
        {
            Dictionary<long, long> list = Parse(stone.GetString(AwayKey, string.Empty));
            Dictionary<long, long> left = Fresh(list, now).Where(e => !back.Contains(e.Key)).ToDictionary(e => e.Key, e => e.Value);
            if (left.Count == list.Count)
            {
                int stage = stone.GetInt(EncounterStone.SkyStageKey, 0);
                if (!near && (stage == EncounterStone.SkyOpen || stage == EncounterStone.SkyFight))
                {
                    stone.SetOwner(ZDOMan.GetSessionID());
                    ClosedWorld.EndCaveFight(stone, live: true);
                }
                return;
            }
            Write(stone, AwayKey, left);
            if (left.Count > 0 || near) { return; }
            Jotunn.Logger.LogInfo($"[Sky] nobody is left to wait for in the cave of the stone at {stone.GetPosition()}: removed");
            ClosedWorld.RemoveCave(stone);
        }
    }
}
