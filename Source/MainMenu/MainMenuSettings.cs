using System.IO;
using BepInEx;
using BepInEx.Configuration;

namespace PraetorisClient.MainMenu
{
    internal static class MainMenuSettings
    {
        private const string Section = "Main menu";

        internal static ConfigEntry<string> ServerAddress = null!;
        internal static ConfigEntry<int> StatusQueryPort = null!;
        internal static ConfigEntry<string> SeasonName = null!;
        internal static ConfigEntry<string> NewsUrl = null!;
        internal static ConfigEntry<string> NewsChannelUrl = null!;
        internal static ConfigEntry<string> PatreonUrl = null!;
        internal static ConfigEntry<string> DiscordUrl = null!;
        internal static ConfigEntry<string> ModpackUrl = null!;
        internal static ConfigEntry<string> Background = null!;
        internal static ConfigEntry<bool> ShowServerCard = null!;
        internal static ConfigEntry<bool> ShowServerNews = null!;
        internal static ConfigEntry<bool> JoinWithLastCharacter = null!;

        // The join password has its own file, so the modpack can ship it without replacing the player's other settings.
        internal const string ServerJoinFileName = "warpalicious.PraetorisClient.ServerJoin.cfg";
        internal static ConfigEntry<string> ServerPassword = null!;

        internal static void Bind(ConfigFile config)
        {
            ServerAddress = config.Bind(Section, "ServerAddress", "135.148.136.161:5800",
                "Address and game port that Join Praetoris connects to.");
            StatusQueryPort = config.Bind(Section, "StatusQueryPort", 0,
                "Steam query port for the online count. 0 uses the game port plus 1.");
            SeasonName = config.Bind(Section, "SeasonName", "Season 8", "Season name on the main menu.");
            NewsUrl = config.Bind(Section, "NewsUrl", "https://raw.githubusercontent.com/jneb802/PraetorisClient/main/news.json",
                "Web address of the server news file.");
            NewsChannelUrl = config.Bind(Section, "NewsChannelUrl", "https://discord.com/channels/1289659443780255902/1484794663654391932",
                "Discord channel that the full news list links to.");
            PatreonUrl = config.Bind(Section, "PatreonUrl", "https://www.patreon.com/cw/warpalicious", "Support me on Patreon link.");
            DiscordUrl = config.Bind(Section, "DiscordUrl", "https://discord.gg/uDAqcBExzb", "Join the Discord link.");
            ModpackUrl = config.Bind(Section, "ModpackUrl", "https://thunderstore.io/c/valheim/p/praetoris/Praetoris_Season_8/",
                "Link of the How to update the modpack button.");
            Background = config.Bind(Section, "Background", MenuBackgrounds.Default,
                new ConfigDescription("Main menu background: a player build from a past season in 3D, a season picture, or Valheim's own menu scene.", new AcceptableValueList<string>(MenuBackgrounds.Names)));
            ShowServerCard = config.Bind(Section, "ShowServerCard", true, "Show the Praetoris server card on the main menu.");
            ShowServerNews = config.Bind(Section, "ShowServerNews", true, "Show server news on the main menu.");
            JoinWithLastCharacter = config.Bind(Section, "JoinWithLastCharacter", true,
                "When true, Join Praetoris joins at once with the last character. When false, it opens Select Character first.");

            ConfigFile serverJoin = new(Path.Combine(Paths.ConfigPath, ServerJoinFileName), true);
            ServerPassword = serverJoin.Bind("Server join", "Password", "",
                "Server password that Join Praetoris sends. The PraetorisClient package installs this file.");
        }
    }
}
