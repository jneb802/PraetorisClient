using System.Linq;
using HarmonyLib;
using UnityEngine;

namespace PraetorisClient.MainMenu
{
    [HarmonyPatch(typeof(FejdStartup), nameof(FejdStartup.SetupGui))]
    internal static class MainMenuSetupPatch
    {
        private static void Postfix(FejdStartup __instance) => PraetorisMainMenu.Create(__instance);
    }

    [HarmonyPatch(typeof(FejdStartup), nameof(FejdStartup.ShowConnectError))]
    internal static class ModMismatchPatch
    {
        private static void Postfix(FejdStartup __instance, ZNet.ConnectionStatus statusOverride)
        {
            ZNet.ConnectionStatus status = statusOverride == ZNet.ConnectionStatus.None ? ZNet.GetConnectionStatus() : statusOverride;
            if (status != ZNet.ConnectionStatus.ErrorVersion || !PraetorisJoin.LastJoinWasPraetoris || PraetorisMainMenu.Instance == null)
            {
                return;
            }

            if (ModMismatchWindow.TryShow(PraetorisMainMenu.Instance))
            {
                __instance.m_connectionFailedPanel.SetActive(false);
            }
        }
    }

    // The main menu Quit asks first, like the in-game Quit does.
    [HarmonyPatch(typeof(FejdStartup), nameof(FejdStartup.OnAbort))]
    internal static class QuitConfirmPatch
    {
        private static bool Prefix()
        {
            if (!UnifiedPopup.IsAvailable())
            {
                return true;
            }

            UnifiedPopup.Push(new YesNoPopup("Quit the game?", "", Application.Quit, UnifiedPopup.Pop, false));
            return false;
        }
    }

    // When the player joins Praetoris, the loading screen shows the season picture and Praetoris tips from the news file.
    [HarmonyPatch(typeof(Hud), nameof(Hud.Awake))]
    internal static class LoadingScreenPatch
    {
        private static void Postfix(Hud __instance)
        {
            if (!PraetorisJoin.LastJoinWasPraetoris)
            {
                return;
            }

            if (MenuBackgrounds.Load(MenuBackgrounds.LoadingPicture) is Texture2D texture && __instance.m_loadingImage != null)
            {
                // Crop the picture to the screen's shape so it fills the loading screen without stretching.
                float screenAspect = (float)Screen.width / Mathf.Max(1, Screen.height);
                float width = Mathf.Min(texture.width, texture.height * screenAspect);
                float height = Mathf.Min(texture.height, width / screenAspect);
                Rect crop = new((texture.width - width) / 2f, (texture.height - height) / 2f, width, height);
                __instance.m_loadingImage.sprite = Sprite.Create(texture, crop, new Vector2(0.5f, 0.5f));
            }

            if (ServerNews.Tips.Count > 0)
            {
                __instance.m_loadingTips = ServerNews.Tips.Select(tip => "<color=#ffa13c>Praetoris tip:</color> " + tip).ToList();
                __instance.ShuffleTips();
            }
        }
    }

    // Praetoris stays first in the Favorite tab, so players who use the game's server list still find it.
    [HarmonyPatch(typeof(ServerListGui), nameof(ServerListGui.Initialize))]
    internal static class FavoriteServerPatch
    {
        private static void Postfix(ServerListGui __instance)
        {
            LocalServerList favorites = __instance.m_favoriteServersList;
            ServerJoinData praetoris = PraetorisJoin.JoinData;
            if (favorites.TryGetIndexOf(praetoris, out int index) && index == 0)
            {
                return;
            }

            favorites.Remove(praetoris);
            favorites.AddToBeginning(praetoris);
        }
    }
}
