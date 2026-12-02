using System;
using System.Collections.Generic;
using System.Reflection;
using HarmonyLib;

namespace PraetorisClient
{
    internal static class FreeBuildFlight
    {
        private const string Command = "wardfly";
        private const string ServerDevcommands = "server_devcommands";
        private static readonly AccessTools.FieldRef<Player, bool> NativeFlight =
            AccessTools.FieldRefAccess<Player, bool>("m_debugFly");
        private static Player? _flyer;

        internal static void Register()
        {
            _ = new Terminal.ConsoleCommand(Command, "Toggle flight inside a Free Build Ward that permits you.", args =>
            {
                Player player = Player.m_localPlayer;
                if (player == null) return;
                if (player == _flyer)
                {
                    Stop();
                    return;
                }
                if (player.IsDead() || player.GetZDOID().IsNone() || !FreeBuildWard.Permits(player.transform.position))
                {
                    args.Context.AddString("Flight requires an active Free Build Ward that lists you.");
                    return;
                }
                if (NativeFlight(player) || player.IsDebugFlying())
                {
                    args.Context.AddString("Flight is already on.");
                    return;
                }
                if (player.ToggleDebugFly()) _flyer = player;
            });
        }

        // Only a bare fly command can request ward flight. Preserve the original
        // command handler for admins, including its arguments and permissions.
        [HarmonyPatch(typeof(Terminal), nameof(Terminal.TryRunCommand))]
        private static class RouteFlyCommand
        {
            [HarmonyBefore(ServerDevcommands)]
            private static void Prefix(ref string text)
            {
                if (!string.Equals(text.Trim(), "fly", StringComparison.OrdinalIgnoreCase)) return;
                Player player = Player.m_localPlayer;
                if (player != null && !FreeBuildWard.LocalAdmin && FreeBuildWard.Permits(player.transform.position))
                    text = Command;
            }
        }

        internal static void CheckBoundary()
        {
            Player? player = _flyer;
            if (player == null)
            {
                _flyer = null;
                return;
            }
            if (player != Player.m_localPlayer || player.GetZDOID().IsNone() || player.IsDead())
            {
                Stop();
                return;
            }
            if (!FreeBuildWard.Permits(player.transform.position))
            {
                Stop();
                player.Message(MessageHud.MessageType.Center, "Ward flight ended. No active ward permits flight here.");
            }
        }

        internal static void Stop()
        {
            Player? player = _flyer;
            _flyer = null;
            if (player != null && !player.GetZDOID().IsNone() && NativeFlight(player)) player.ToggleDebugFly();
        }

        [HarmonyPatch(typeof(Game), nameof(Game.Logout))]
        private static class EndSession
        {
            private static void Prefix() => Stop();
        }

        [HarmonyPatch(typeof(Player), nameof(Player.ToggleDebugFly))]
        private static class ForgetEndedFlight
        {
            private static void Postfix(Player __instance, bool __result)
            {
                if (!__result && __instance == _flyer) _flyer = null;
            }
        }

        // Server Devcommands filters both getters for ordinary players. Keep its
        // result for every flight except the one started and tracked by this ward.
        [HarmonyPatch]
        private static class WardFlightState
        {
            private static IEnumerable<MethodBase> TargetMethods()
            {
                yield return AccessTools.Method(typeof(Player), nameof(Player.IsDebugFlying));
                yield return AccessTools.Method(typeof(Player), nameof(Player.InDebugFlyMode));
            }

            [HarmonyAfter(ServerDevcommands)]
            private static bool Postfix(bool result, Player __instance) => result || ReferenceEquals(__instance, _flyer);
        }
    }
}
