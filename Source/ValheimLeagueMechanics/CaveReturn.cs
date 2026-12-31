#nullable disable
using HarmonyLib;
using UnityEngine;

namespace ValheimEncounters
{
    internal static class CaveReturn
    {
        internal const float IntervalSeconds = 0.5f;

        private static string Key => "VE_cave_" + ZNet.instance.GetWorldUID();

        private static bool Read(Player player, out CaveMark mark)
        {
            mark = default;
            return player.m_customData.TryGetValue(Key, out string text) && CaveMark.TryParse(text, out mark);
        }

        internal static void Entered(Player player, EncounterStone stone)
        {
            if (player != null && ZNet.instance != null) { player.m_customData[Key] = stone.CaveMarkHere().Encode(); }
        }

        internal static void Found(Player player, EncounterStone stone)
        {
            if (player == null || ZNet.instance == null || Read(player, out CaveMark mark) && mark.InBox(player.transform.position)) { return; }
            Entered(player, stone);
        }

        internal static void Tick()
        {
            Player player = Player.m_localPlayer;
            if (player == null || ZNet.instance == null || player.IsDead() || player.IsTeleporting()) { return; }
            Vector3 at = player.transform.position;
            if (!Read(player, out CaveMark mark))
            {
                EncounterStone around = EncounterStone.RoomAround(at);
                if (around != null) { Entered(player, around); }
                return;
            }
            switch (mark.Decide(at, EncounterStone.RoomStandsAt(mark.Stone), login: false))
            {
                case CaveMark.Call.Clear:
                    player.m_customData.Remove(Key);
                    return;
                case CaveMark.Call.Rescue:
                    player.TeleportTo(Ground(mark, at), Quaternion.Euler(0f, mark.Yaw, 0f), false);
                    return;
            }
        }

        private static Vector3 Ground(CaveMark mark, Vector3 at)
        {
            Vector3 spot = mark.Landing;
            float height;
            if (ZoneSystem.instance.GetGroundHeight(spot, out height)) { spot.y = height + 0.3f; }
            else if (ZoneSystem.instance.GetGroundHeight(at, out height)) { spot = new Vector3(at.x, height + 0.3f, at.z); }
            return spot;
        }

        [HarmonyPatch(typeof(Game), "SpawnPlayer")]
        private static class OnLogin
        {
            [HarmonyPostfix]
            private static void Postfix(Player __result)
            {
                if (__result == null || ZNet.instance == null || ZoneSystem.instance == null || !Read(__result, out CaveMark mark)) { return; }
                Vector3 at = __result.transform.position;
                CaveMark.Call call = mark.Decide(at, EncounterStone.RoomReadyAt(mark.Stone), login: true);
                if (call == CaveMark.Call.Clear) { __result.m_customData.Remove(Key); }
                if (call != CaveMark.Call.Rescue) { return; }

                Vector3 spot = Ground(mark, at);
                __result.transform.SetPositionAndRotation(spot, Quaternion.Euler(0f, mark.Yaw, 0f));
                __result.m_body.position = spot;
                __result.m_body.linearVelocity = Vector3.zero;
                __result.m_maxAirAltitude = spot.y;
                __result.m_nview.GetZDO().SetPosition(spot);
                Jotunn.Logger.LogInfo($"[Sky] logged in where a cave was: moved to the ground at its stone {mark.Stone}");
            }
        }
    }
}
