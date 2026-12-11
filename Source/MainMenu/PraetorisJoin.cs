using System;
using System.IO;
using System.Text.RegularExpressions;
using BepInEx;
using HarmonyLib;
using TMPro;
using UnityEngine;

namespace PraetorisClient.MainMenu
{
    internal static class PraetorisJoin
    {
        private const string SelectSubtitle = "Choose the character you join Praetoris with";
        private static TextMeshProUGUI? _subtitle;
        private static string? _startKey;

        internal static bool LastJoinWasPraetoris { get; private set; }

        internal static ServerJoinData JoinData => new(new ServerJoinDataDedicated(MainMenuSettings.ServerAddress.Value));

        internal static bool IsPraetoris(ServerJoinData data)
        {
            if (data.m_type != ServerJoinDataType.Dedicated)
            {
                return false;
            }

            ServerJoinDataDedicated praetoris = JoinData.Dedicated;
            return data.Dedicated.m_port == praetoris.m_port &&
                   string.Equals(data.Dedicated.m_host, praetoris.m_host, StringComparison.OrdinalIgnoreCase);
        }

        internal static bool HasCharacter(FejdStartup startup) => SelectedProfile(startup) != null;

        internal static PlayerProfile? SelectedProfile(FejdStartup startup)
        {
            startup.m_profiles ??= SaveSystem.GetAllPlayerProfiles();
            int index = startup.m_profileIndex;
            return index >= 0 && index < startup.m_profiles.Count ? startup.m_profiles[index] : null;
        }

        // Join at once with the last character, or open Select Character first with Start set to Join Praetoris.
        internal static void Join(FejdStartup startup, bool chooseCharacter)
        {
            PlayerProfile? profile = SelectedProfile(startup);
            if (profile != null && !chooseCharacter && MainMenuSettings.JoinWithLastCharacter.Value)
            {
                startup.SelectCharacter(profile.GetFilename(), profile.m_fileSource);
                startup.m_joinServer = JoinData;
                startup.JoinServer();
                return;
            }

            startup.m_queuedJoinServer = JoinData;
            startup.m_mainMenu.SetActive(false);
            startup.ShowCharacterSelection();
            if (profile == null)
            {
                startup.OnCharacterNew();
            }

            UpdateCharacterSelect(startup);
        }

        internal static void UpdateCharacterSelect(FejdStartup startup)
        {
            bool joining = startup.m_queuedJoinServer.IsValid && IsPraetoris(startup.m_queuedJoinServer);
            TMP_Text? start = startup.m_csStartButton.GetComponentInChildren<TMP_Text>(true);
            if (start != null)
            {
                if (joining)
                {
                    if (Localization.instance.textMeshStrings.TryGetValue(start, out string key))
                    {
                        _startKey = key;
                        Localization.instance.RemoveTextFromCache(start);
                    }

                    start.text = "Join Praetoris";
                }
                else if (_startKey != null)
                {
                    Localization.instance.textMeshStrings[start] = _startKey;
                    start.text = Localization.instance.Localize(_startKey);
                    _startKey = null;
                }
            }

            Subtitle(startup).gameObject.SetActive(joining);
        }

        private static TextMeshProUGUI Subtitle(FejdStartup startup)
        {
            if (_subtitle != null)
            {
                return _subtitle;
            }

            MenuKit kit = new(startup);
            _subtitle = kit.Label(startup.m_selectCharacterPanel.transform, SelectSubtitle, MenuFont.Sans, 18f, MenuKit.Hex("ffa13c"),
                0f, 120f, 900f, 30f, TextAlignmentOptions.Top, new Vector2(0.5f, 1f));
            _subtitle.rectTransform.anchoredPosition = new Vector2(0f, -120f);
            _subtitle.name = "PraetorisJoinSubtitle";
            return _subtitle;
        }

        internal static string Password()
        {
            if (!string.IsNullOrEmpty(MainMenuSettings.ServerPassword.Value))
            {
                return MainMenuSettings.ServerPassword.Value;
            }

            // The modpack's FastLink list holds the Praetoris password today. Read it until the modpack sets ServerPassword.
            string file = Path.Combine(Paths.ConfigPath, "Azumatt.FastLink_servers.yml");
            if (!File.Exists(file))
            {
                return "";
            }

            ServerJoinDataDedicated praetoris = JoinData.Dedicated;
            string address = "";
            int port = 0;
            foreach (string line in File.ReadAllLines(file))
            {
                Match match = Regex.Match(line, @"^\s+(address|port|password):\s*""?([^""]*)""?\s*$");
                if (!match.Success)
                {
                    continue;
                }

                string value = match.Groups[2].Value.Trim();
                switch (match.Groups[1].Value)
                {
                    case "address":
                        address = value;
                        break;
                    case "port":
                        int.TryParse(value, out port);
                        break;
                    case "password" when port == praetoris.m_port && string.Equals(address, praetoris.m_host, StringComparison.OrdinalIgnoreCase):
                        return value;
                }
            }

            return "";
        }

        [HarmonyPatch(typeof(FejdStartup), nameof(FejdStartup.JoinServer))]
        private static class JoinServerPatch
        {
            private static void Prefix(FejdStartup __instance) => LastJoinWasPraetoris = IsPraetoris(__instance.m_joinServer);
        }

        [HarmonyPatch(typeof(FejdStartup), nameof(FejdStartup.UpdateCharacterList))]
        private static class CharacterListPatch
        {
            private static void Postfix(FejdStartup __instance) => UpdateCharacterSelect(__instance);
        }

        [HarmonyPatch(typeof(FejdStartup), nameof(FejdStartup.OnSelelectCharacterBack))]
        private static class CharacterBackPatch
        {
            private static void Postfix(FejdStartup __instance) => UpdateCharacterSelect(__instance);
        }

        // Sends the Praetoris password when the server asks for one, so players never type it.
        [HarmonyPatch(typeof(ZNet), nameof(ZNet.RPC_ClientHandshake))]
        private static class PasswordPatch
        {
            private static void Prefix(bool needPassword, out string? __state)
            {
                __state = FejdStartup.ServerPassword;
                if (needPassword && LastJoinWasPraetoris && Password() is { Length: > 0 } password)
                {
                    FejdStartup.ServerPassword = password;
                }
            }

            private static void Finalizer(string? __state) => FejdStartup.ServerPassword = __state;
        }
    }
}
