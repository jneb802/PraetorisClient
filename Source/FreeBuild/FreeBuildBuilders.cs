using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using HarmonyLib;
using Splatform;
using UnityEngine;

namespace PraetorisClient
{
    // The server owns one Free Build Ward builder list for every ward:
    // BepInEx/config/FreeBuildBuilders.yml. It lists Steam IDs, like adminlist.txt.
    // The server sends each connected player one permission message on join and
    // one when a list change affects that player.
    internal static class FreeBuildBuilders
    {
        internal const string FileName = "FreeBuildBuilders.yml";
        private const string PermissionRpc = "Praetoris_FreeBuildPermission";
        private const string LegacyBuilders = "Praetoris_FreeBuildAccounts";
        private const float PollSeconds = 2f;
        private const string Template =
            "# Free Build Ward builders. The server reads this file at startup and within 2 seconds of each change.\n" +
            "# A listed player builds without materials and can fly inside every active Free Build Ward.\n" +
            "# List one Steam ID (SteamID64, or Steam_<SteamID64>) per line. A comment after # is only a note.\n" +
            "# Remove a line to revoke access. If the file is invalid, no player is a builder.\n" +
            "#\n" +
            "# builders:\n" +
            "#   - 76561198000000000  # Oldguy\n" +
            "builders: []\n";

        // Client: the permission the server last sent on this connection.
        internal static bool LocalPermitted { get; private set; }

        // Server state.
        private static string _path = "";
        private static DateTime _writeTime;
        private static bool _loaded;
        private static float _nextPoll;
        private static readonly HashSet<string> Granted = new(StringComparer.Ordinal);
        private static readonly Dictionary<ZNetPeer, bool> Sent = new();
        // Crossplay servers verify a client's account after RPC_PeerInfo. Only verified accounts are evaluated.
        private static readonly HashSet<string> VerifiedPlayFab = new(StringComparer.Ordinal);

        internal static void Update()
        {
            if (ZNet.instance == null || !ZNet.instance.IsServer() || Time.unscaledTime < _nextPoll) return;
            _nextPoll = Time.unscaledTime + PollSeconds;
            // BepInEx/config is a symlink on Valdev and production. FileSystemWatcher does not
            // report edits through it (see NetworkWardAccess), so compare the write time instead.
            DateTime written = File.Exists(_path) ? File.GetLastWriteTimeUtc(_path) : DateTime.MinValue;
            if (_loaded && written == _writeTime) return;
            _loaded = true;
            _writeTime = written;
            Load();
            Refresh();
        }

        private static void Load()
        {
            Granted.Clear();
            if (!File.Exists(_path))
            {
                if (!ZNet.instance.IsDedicated()) return;
                File.WriteAllText(_path, Template);
                _writeTime = File.GetLastWriteTimeUtc(_path);
                PraetorisClientPlugin.Log.LogInfo("Free Build Ward: created " + _path + " with no builders.");
                return;
            }
            string text;
            try { text = File.ReadAllText(_path); }
            catch (Exception exception) when (exception is IOException || exception is UnauthorizedAccessException)
            {
                PraetorisClientPlugin.Log.LogError("Free Build Ward: cannot read " + _path + ". No player is a builder. " + exception.Message);
                return;
            }
            if (!TryParse(text, out List<string> accounts, out string error))
            {
                PraetorisClientPlugin.Log.LogError("Free Build Ward: " + FileName + " " + error + " No player is a builder until the file is fixed.");
                return;
            }
            foreach (string account in accounts)
                if (!Granted.Add(account))
                    PraetorisClientPlugin.Log.LogWarning($"Free Build Ward: {account} is listed more than once in {FileName}.");
            PraetorisClientPlugin.Log.LogInfo($"Free Build Ward: read {FileName}: {Granted.Count} builder accounts.");
        }

        // Accepted YAML: a "builders" key with a block list of Steam IDs, or "builders: []".
        // Anything else is an error, and an error grants nothing.
        private static bool TryParse(string text, out List<string> accounts, out string error)
        {
            accounts = new List<string>();
            error = "";
            string[] lines = text.Replace("\r\n", "\n").Split('\n');
            bool listStarted = false, emptyList = false;
            for (int index = 0; index < lines.Length; index++)
            {
                int number = index + 1;
                string body = StripComment(lines[index]).Trim();
                if (body.Length == 0) continue;
                if (!listStarted)
                {
                    if (lines[index].StartsWith(" ", StringComparison.Ordinal) || !body.StartsWith("builders:", StringComparison.Ordinal))
                    {
                        error = $"line {number}: expected \"builders:\".";
                        return false;
                    }
                    string rest = body.Substring("builders:".Length).Trim();
                    if (rest == "[]") emptyList = true;
                    else if (rest.Length > 0) { error = $"line {number}: write each Steam ID on its own \"- \" line."; return false; }
                    listStarted = true;
                    continue;
                }
                if (emptyList) { error = $"line {number}: \"builders: []\" cannot have entries. Remove \"[]\"."; return false; }
                if (!body.StartsWith("- ", StringComparison.Ordinal) || !TryAccount(Unquote(body.Substring(2).Trim()), out string account))
                {
                    error = $"line {number}: expected \"- <SteamID64>\", found \"{body}\".";
                    return false;
                }
                accounts.Add(account);
            }
            if (!listStarted) { error = "has no \"builders:\" key."; return false; }
            return true;
        }

        private static string Unquote(string value) =>
            value.Length >= 2 && (value[0] == '"' || value[0] == '\'') && value[value.Length - 1] == value[0]
                ? value.Substring(1, value.Length - 2).Trim() : value;

        private static string StripComment(string line)
        {
            char quote = '\0';
            for (int i = 0; i < line.Length; i++)
            {
                char c = line[i];
                if (quote != '\0') { if (c == quote) quote = '\0'; continue; }
                if (c == '"' || c == '\'') quote = c;
                else if (c == '#' && (i == 0 || char.IsWhiteSpace(line[i - 1]))) return line.Substring(0, i);
            }
            return line;
        }

        // Accept a SteamID64 or Steam_<SteamID64>. Other text is an error.
        private static bool TryAccount(string text, out string account)
        {
            account = "";
            if (text.StartsWith("Steam_", StringComparison.Ordinal)) text = text.Substring("Steam_".Length);
            if (text.Length != 17 || !ulong.TryParse(text, out ulong steamId) || steamId == 0) return false;
            account = "Steam_" + steamId;
            return true;
        }

        private static string PeerAccount(ZNetPeer peer)
        {
            string host = PlayerResolver.SafeHostName(peer);
            if (host.Length == 0) return "";
            PlatformUserID id = ZNet.m_onlineBackend == OnlineBackendType.Steamworks
                ? new PlatformUserID(new Platform("Steam"), host) : new PlatformUserID(host);
            return id.IsValid ? id.ToString() : "";
        }

        // Send each ready peer its permission if it changed. Called after a list change.
        private static void Refresh()
        {
            foreach (ZNetPeer peer in Sent.Keys.Where(peer => !ZNet.instance.GetPeers().Contains(peer)).ToList()) Sent.Remove(peer);
            foreach (ZNetPeer peer in ZNet.instance.GetPeers())
                if (peer.IsReady()) Send(peer);
        }

        private static void Send(ZNetPeer peer)
        {
            // A client starts each connection without permission, so a denied player gets no message.
            string account = PeerAccount(peer);
            bool verified = ZNet.m_onlineBackend == OnlineBackendType.Steamworks || VerifiedPlayFab.Contains(account);
            bool permitted = verified && Granted.Contains(account);
            bool previous = Sent.TryGetValue(peer, out bool sent) && sent;
            Sent[peer] = permitted;
            if (previous == permitted) return;
            peer.m_rpc.Invoke(PermissionRpc, permitted);
            PraetorisClientPlugin.Log.LogInfo($"Free Build Ward: sent permission {(permitted ? "granted" : "denied")} to " +
                PlayerResolver.DescribePeer(peer) + ".");
        }

        internal static void RegisterCommand()
        {
            _ = new Terminal.ConsoleCommand("freebuildwards",
                "Server: list every Free Build Ward and the per-ward builder accounts saved before " + FileName + ". Those accounts grant nothing.",
                args =>
                {
                    if (ZNet.instance == null || !ZNet.instance.IsServer() || ZDOMan.instance == null)
                    {
                        args.Context.AddString("Run freebuildwards on the server console.");
                        return;
                    }
                    List<ZDO> wards = new();
                    int index = 0;
                    while (!ZDOMan.instance.GetAllZDOsWithPrefabIterative(FreeBuildWard.PrefabName, wards, ref index)) { }
                    Dictionary<string, string> names = ZNet.World.m_playerHistory
                        .GroupBy(user => user.m_id.ToString()).ToDictionary(group => group.Key, group => group.Last().m_displayName);
                    Print(args, $"Free Build Wards: {wards.Count}. Builders now come only from {FileName}.");
                    foreach (ZDO ward in wards)
                    {
                        Vector3 position = ward.GetPosition();
                        string legacy = string.Join(", ", ward.GetString(LegacyBuilders).Split(new[] { ',' }, StringSplitOptions.RemoveEmptyEntries)
                            .Select(account => names.TryGetValue(account, out string display) ? $"{account} ({display})" : account));
                        Print(args, $"  {ward.m_uid} at {position.x:0},{position.y:0},{position.z:0} " +
                            $"{(ward.GetBool(ZDOVars.s_enabled) ? "active" : "inactive")}; old per-ward builders: {(legacy.Length > 0 ? legacy : "none")}");
                    }
                }, onlyAdmin: true);
        }

        private static void Print(Terminal.ConsoleEventArgs args, string line)
        {
            args.Context.AddString(line);
            PraetorisClientPlugin.Log.LogInfo(line);
        }

        [HarmonyPatch(typeof(ZNet), "Awake")]
        private static class ResetSession
        {
            private static void Postfix()
            {
                LocalPermitted = false;
                Sent.Clear();
                VerifiedPlayFab.Clear();
                _loaded = false;
                Granted.Clear();
                _writeTime = default;
                _nextPoll = 0f;
                _path = Path.Combine(BepInEx.Paths.ConfigPath, FileName);
            }
        }

        [HarmonyPatch(typeof(ZNet), "OnNewConnection")]
        private static class RegisterPermission
        {
            private static void Postfix(ZNetPeer peer)
            {
                if (ZNet.instance.IsServer()) return;
                LocalPermitted = false;
                peer.m_rpc.Register<bool>(PermissionRpc, (rpc, permitted) =>
                {
                    LocalPermitted = permitted;
                    PraetorisClientPlugin.Log.LogInfo("Free Build Ward: server " + (permitted ? "granted" : "removed") + " builder permission.");
                });
            }
        }

        // The server sends the permission once the peer's verified account and character name are known.
        [HarmonyPatch(typeof(ZNet), "RPC_PeerInfo")]
        private static class SendOnJoin
        {
            private static void Postfix(ZRpc rpc)
            {
                if (!ZNet.instance.IsServer()) return;
                ZNetPeer peer = ZNet.instance.GetPeer(rpc);
                if (peer != null && peer.IsReady() && !Sent.ContainsKey(peer)) Send(peer);
            }
        }

        [HarmonyPatch(typeof(ZNet), "Disconnect")]
        private static class ForgetPeer
        {
            private static void Postfix(ZNetPeer peer)
            {
                Sent.Remove(peer);
                VerifiedPlayFab.Remove(PeerAccount(peer));
            }
        }

        [HarmonyPatch(typeof(PlayFabManager), nameof(PlayFabManager.CheckIfUserAuthenticated))]
        private static class VerifyCrossplayAccount
        {
            private static void Prefix(PlatformUserID platformUserId, ref Action<bool> resultCallback)
            {
                if (ZNet.instance == null || !ZNet.instance.IsServer()) return;
                string account = platformUserId.ToString();
                resultCallback += authenticated =>
                {
                    if (!authenticated || ZNet.instance == null) return;
                    VerifiedPlayFab.Add(account);
                    foreach (ZNetPeer peer in ZNet.instance.GetPeers())
                        if (peer.IsReady() && PeerAccount(peer) == account) Send(peer);
                };
            }
        }
    }
}
