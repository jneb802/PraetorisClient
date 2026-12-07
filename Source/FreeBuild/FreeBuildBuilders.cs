using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using HarmonyLib;
using Splatform;
using UnityEngine;

namespace PraetorisClient
{
    // The server owns one Free Build Ward builder list for every ward:
    // BepInEx/config/FreeBuildBuilders.yml. The server sends each connected
    // player one permission message on join and one when the list changes it.
    internal static class FreeBuildBuilders
    {
        internal const string FileName = "FreeBuildBuilders.yml";
        private const string PermissionRpc = "Praetoris_FreeBuildPermission";
        private const string LegacyBuilders = "Praetoris_FreeBuildAccounts";
        private const float PollSeconds = 2f;
        private const string Template =
            "# Free Build Ward builders. The server reads this file at startup and within 2 seconds of each change.\n" +
            "# A listed player builds without materials and can fly inside every active Free Build Ward.\n" +
            "# Add a character name. The first account that joins with that name is bound to it,\n" +
            "# and the server writes that account under the name. Write the account yourself to bind it in advance.\n" +
            "# An account is Steam_<SteamID64> (a bare SteamID64 is also accepted). Remove an entry to revoke access.\n" +
            "#\n" +
            "# builders:\n" +
            "#   - Oldguy\n" +
            "#   - name: Ghost\n" +
            "#     account: Steam_76561198000000000\n" +
            "builders: []\n";

        // Client: the permission the server last sent on this connection.
        internal static bool LocalPermitted { get; private set; }

        // Server state.
        private static string _path = "";
        private static DateTime _writeTime;
        private static string _text = "";
        private static List<Entry> _entries = new();
        private static readonly HashSet<string> Granted = new(StringComparer.Ordinal);
        private static readonly Dictionary<ZNetPeer, bool> Sent = new();
        // Bindings seen this session. A save from an editor that still holds an older copy of the
        // file can drop an account line. The name then stays bound to the remembered account.
        private static readonly Dictionary<string, string> Remembered = new(StringComparer.OrdinalIgnoreCase);
        // Crossplay servers verify a client's account after RPC_PeerInfo. Only verified accounts are evaluated.
        private static readonly HashSet<string> VerifiedPlayFab = new(StringComparer.Ordinal);
        private static bool _loaded;
        private static float _nextPoll;

        private sealed class Entry
        {
            internal string Name = "";
            internal string Account = "";
            internal int Line;
            internal int Indent;
            internal string Comment = "";
        }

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
            _entries = new List<Entry>();
            Granted.Clear();
            _text = "";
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
            if (!TryParse(text, out List<Entry> entries, out string error))
            {
                PraetorisClientPlugin.Log.LogError("Free Build Ward: " + FileName + " " + error + " No player is a builder until the file is fixed.");
                return;
            }
            _text = text;
            _entries = entries;
            Dictionary<string, Entry> names = new(StringComparer.OrdinalIgnoreCase);
            foreach (Entry entry in entries)
            {
                if (entry.Account.Length > 0)
                {
                    Granted.Add(entry.Account);
                    if (!Remembered.ContainsKey(entry.Name)) Remembered[entry.Name] = entry.Account;
                }
                if (!names.TryGetValue(entry.Name, out Entry first)) { names[entry.Name] = entry; continue; }
                if (entry.Account.Length == 0 || first.Account.Length == 0)
                    PraetorisClientPlugin.Log.LogWarning($"Free Build Ward: \"{entry.Name}\" is listed on lines {first.Line} and {entry.Line}. " +
                        "A name without an account is not bound while the same name has another entry.");
                else if (entry.Account != first.Account)
                    PraetorisClientPlugin.Log.LogWarning($"Free Build Ward: \"{entry.Name}\" is listed with two accounts ({first.Account}, {entry.Account}). " +
                        "Both accounts are builders.");
            }
            int pending = entries.Count(entry => entry.Account.Length == 0);
            PraetorisClientPlugin.Log.LogInfo($"Free Build Ward: read {FileName}: {entries.Count} entries, {Granted.Count} bound accounts, " +
                $"{pending} names waiting for their first join.");
            foreach (Entry entry in entries.Where(entry => entry.Account.Length == 0 &&
                         entries.Count(other => string.Equals(other.Name, entry.Name, StringComparison.OrdinalIgnoreCase)) == 1))
                PraetorisClientPlugin.Log.LogInfo($"Free Build Ward: \"{entry.Name}\" (line {entry.Line}) has no account yet. " +
                    "It is bound to the first account that joins with this character name.");
        }

        // Accepted YAML: a "builders" key with a list of names, or of maps with "name" and "account".
        // Anything else is an error, and an error grants nothing.
        private static bool TryParse(string text, out List<Entry> entries, out string error)
        {
            entries = new List<Entry>();
            error = "";
            string[] lines = text.Replace("\r\n", "\n").Split('\n');
            bool listStarted = false, emptyList = false;
            Entry? open = null;
            int openIndent = -1;
            for (int index = 0; index < lines.Length; index++)
            {
                int number = index + 1;
                string line = StripComment(lines[index], out string comment);
                if (line.Trim().Length == 0) continue;
                int indent = line.Length - line.TrimStart().Length;
                string body = line.Trim();
                if (!listStarted)
                {
                    if (indent != 0 || !body.StartsWith("builders:", StringComparison.Ordinal))
                    {
                        error = $"line {number}: expected \"builders:\".";
                        return false;
                    }
                    string rest = body.Substring("builders:".Length).Trim();
                    if (rest == "[]") emptyList = true;
                    else if (rest.Length > 0) { error = $"line {number}: write each builder on its own \"- \" line."; return false; }
                    listStarted = true;
                    continue;
                }
                if (emptyList) { error = $"line {number}: \"builders: []\" cannot have entries. Remove \"[]\"."; return false; }
                if (body.StartsWith("- ", StringComparison.Ordinal) || body == "-")
                {
                    if (!Finish(open, out error)) return false;
                    open = new Entry { Line = number, Indent = indent, Comment = comment };
                    openIndent = indent + 2;
                    string item = body.Substring(1).Trim();
                    if (!SplitKey(item, out string key, out string value))
                    {
                        if (!TryScalar(item, out open.Name)) { error = $"line {number}: invalid name {item}."; return false; }
                        if (!Finish(open, out error)) return false;
                        entries.Add(open);
                        open = null;
                        continue;
                    }
                    if (!SetField(open, key, value, number, out error)) return false;
                    entries.Add(open);
                    continue;
                }
                if (open == null || indent != openIndent || !SplitKey(body, out string field, out string fieldValue))
                {
                    error = $"line {number}: expected \"- Name\" or \"- name: Name\" with \"account:\" indented under it.";
                    return false;
                }
                if (!SetField(open, field, fieldValue, number, out error)) return false;
            }
            if (!listStarted) { error = "has no \"builders:\" key."; return false; }
            return Finish(open, out error);
        }

        private static bool SetField(Entry entry, string key, string value, int number, out string error)
        {
            error = "";
            if (!TryScalar(value, out string scalar)) { error = $"line {number}: invalid value {value}."; return false; }
            if (key == "name" && entry.Name.Length == 0) entry.Name = scalar;
            else if (key == "account" && entry.Account.Length == 0)
            {
                if (!TryAccount(scalar, out entry.Account))
                {
                    error = $"line {number}: \"{scalar}\" is not an account. Write Steam_<SteamID64>.";
                    return false;
                }
            }
            else { error = $"line {number}: unexpected or repeated key \"{key}\"."; return false; }
            return true;
        }

        private static bool Finish(Entry? entry, out string error)
        {
            error = entry == null || entry.Name.Length > 0 ? "" : $"line {entry.Line}: the entry has no name.";
            return error.Length == 0;
        }

        private static bool SplitKey(string text, out string key, out string value)
        {
            key = value = "";
            if (text.StartsWith("\"", StringComparison.Ordinal) || text.StartsWith("'", StringComparison.Ordinal)) return false;
            int colon = text.IndexOf(": ", StringComparison.Ordinal);
            if (colon < 0 && text.EndsWith(":", StringComparison.Ordinal)) colon = text.Length - 1;
            if (colon <= 0) return false;
            key = text.Substring(0, colon).Trim();
            value = text.Substring(colon + 1).Trim();
            return true;
        }

        private static bool TryScalar(string text, out string value)
        {
            value = text.Trim();
            if (value.Length >= 2 && (value[0] == '"' || value[0] == '\'') && value[value.Length - 1] == value[0])
                value = value.Substring(1, value.Length - 2);
            else if (value.IndexOfAny(new[] { '"', '\'', '[', ']', '{', '}', ',', ':' }) >= 0) return false;
            value = value.Trim();
            return value.Length > 0;
        }

        private static string StripComment(string line, out string comment)
        {
            comment = "";
            char quote = '\0';
            for (int i = 0; i < line.Length; i++)
            {
                char c = line[i];
                if (quote != '\0') { if (c == quote) quote = '\0'; continue; }
                if (c == '"' || c == '\'') quote = c;
                else if (c == '#' && (i == 0 || char.IsWhiteSpace(line[i - 1])))
                {
                    comment = " " + line.Substring(i);
                    return line.Substring(0, i);
                }
            }
            return line;
        }

        private static bool TryAccount(string text, out string account)
        {
            account = "";
            if (ulong.TryParse(text, out ulong steamId) && steamId != 0) text = "Steam_" + steamId;
            if (!PlatformUserID.TryParse(text, out PlatformUserID id) || !id.IsValid) return false;
            account = id.ToString();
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
            bool permitted = Evaluate(peer);
            bool previous = Sent.TryGetValue(peer, out bool sent) && sent;
            Sent[peer] = permitted;
            if (previous == permitted) return;
            peer.m_rpc.Invoke(PermissionRpc, permitted);
            PraetorisClientPlugin.Log.LogInfo($"Free Build Ward: sent permission {(permitted ? "granted" : "denied")} to " +
                PlayerResolver.DescribePeer(peer) + ".");
        }

        private static bool Evaluate(ZNetPeer peer)
        {
            string account = PeerAccount(peer);
            if (account.Length == 0 || ZNet.m_onlineBackend != OnlineBackendType.Steamworks && !VerifiedPlayFab.Contains(account)) return false;
            if (Granted.Contains(account)) return true;
            string name = peer.m_playerName ?? "";
            List<Entry> matches = _entries.Where(entry => string.Equals(entry.Name, name, StringComparison.OrdinalIgnoreCase)).ToList();
            if (matches.Count == 0) return false;
            if (matches.Count > 1 || matches[0].Account.Length > 0)
            {
                string bound = string.Join(", ", matches.Where(entry => entry.Account.Length > 0).Select(entry => entry.Account));
                PraetorisClientPlugin.Log.LogWarning($"Free Build Ward: {account} joined as \"{name}\", which " +
                    (bound.Length > 0 ? "is bound to " + bound : "is listed more than once") +
                    $". {account} is not a builder. To permit it, add an entry with account: {account}.");
                return false;
            }
            Entry pending = matches[0];
            if (Remembered.TryGetValue(name, out string remembered) && remembered != account)
            {
                PraetorisClientPlugin.Log.LogWarning($"Free Build Ward: {account} joined as \"{name}\", which was bound to {remembered} " +
                    $"before the account line was removed. {account} is not a builder. To permit it, write account: {account} under the name.");
                return false;
            }
            List<string> others = ZNet.instance.GetPeers()
                .Where(other => other != peer && other.IsReady() && string.Equals(other.m_playerName, name, StringComparison.OrdinalIgnoreCase))
                .Select(PeerAccount).Where(other => other != account).Distinct().ToList();
            if (others.Count > 0)
            {
                PraetorisClientPlugin.Log.LogWarning($"Free Build Ward: \"{name}\" is not bound. Accounts {account}, {string.Join(", ", others)} " +
                    "are online with this name. Write the correct account under the name.");
                return false;
            }
            if (!Bind(pending, account)) return false;
            Granted.Add(account);
            PraetorisClientPlugin.Log.LogInfo($"Free Build Ward: bound \"{name}\" (line {pending.Line}) to {account} at its first join.");
            return true;
        }

        // Write the account under the entry so the binding persists across restarts.
        private static bool Bind(Entry entry, string account)
        {
            if (!File.Exists(_path) || File.GetLastWriteTimeUtc(_path) != _writeTime)
            {
                _nextPoll = 0f;
                return false;
            }
            string newline = _text.Contains("\r\n") ? "\r\n" : "\n";
            List<string> lines = _text.Replace("\r\n", "\n").Split('\n').ToList();
            string indent = new(' ', entry.Indent);
            lines[entry.Line - 1] = $"{indent}- name: {Quote(entry.Name)}{entry.Comment}";
            lines.Insert(entry.Line, $"{indent}  account: {account}");
            string text = string.Join(newline, lines);
            try { File.WriteAllText(_path, text, new UTF8Encoding(false)); }
            catch (Exception exception) when (exception is IOException || exception is UnauthorizedAccessException)
            {
                PraetorisClientPlugin.Log.LogError($"Free Build Ward: cannot write the account for \"{entry.Name}\" to {_path}. " + exception.Message);
                return false;
            }
            _text = text;
            _writeTime = File.GetLastWriteTimeUtc(_path);
            entry.Account = account;
            Remembered[entry.Name] = account;
            foreach (Entry later in _entries.Where(later => later.Line > entry.Line)) later.Line++;
            return true;
        }

        private static string Quote(string name)
        {
            if (name.IndexOfAny(new[] { '"', '\'', '[', ']', '{', '}', ',', ':', '#' }) < 0) return name;
            return name.Contains("\"") ? "'" + name + "'" : "\"" + name + "\"";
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
                Remembered.Clear();
                VerifiedPlayFab.Clear();
                _loaded = false;
                _entries = new List<Entry>();
                Granted.Clear();
                _text = "";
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
