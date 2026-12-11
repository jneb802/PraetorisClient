using System;
using System.Linq;
using HarmonyLib;
using TMPro;
using UnityEngine;
using UnityEngine.UI;
using Valheim.SettingsGui;

namespace PraetorisClient.MainMenu
{
    // The Praetoris tab in Settings on the main menu. Changes apply on Ok, like the game's own tabs.
    internal sealed class PraetorisSettingsTab : MonoBehaviour, ISettingsTab
    {
        private string _background = MenuBackgrounds.Default;
        private TextMeshProUGUI _backgroundName = null!;
        private Toggle _showCard = null!;
        private Toggle _showNews = null!;
        private Toggle _joinWithLast = null!;

        // The Praetoris options share nothing with the game's tabs.
        public event Action<string, int>? SharedSettingChanged
        {
            add { }
            remove { }
        }

        internal static void Add(Settings settings, PraetorisMainMenu menu)
        {
            TabHandler tabs = settings.GetComponentInChildren<TabHandler>(true);
            TabHandler.Tab last = tabs.m_tabs.Last(tab => tab.m_button != null && tab.m_page != null);
            Toggle? toggleTemplate = settings.GetComponentsInChildren<Toggle>(true).FirstOrDefault();
            if (toggleTemplate == null)
            {
                PraetorisClientPlugin.Log.LogWarning("Settings has no toggle to copy. The Praetoris tab is not added.");
                return;
            }

            Button tabButton = Instantiate(last.m_button, last.m_button.transform.parent);
            tabButton.name = "Praetoris";
            tabButton.onClick = new Button.ButtonClickedEvent();
            foreach (TMP_Text text in tabButton.GetComponentsInChildren<TMP_Text>(true))
            {
                Localization.instance.RemoveTextFromCache(text);
                text.text = "Praetoris";
            }

            RectTransform lastButton = (RectTransform)last.m_button.transform;
            if (tabButton.transform.parent.GetComponent<LayoutGroup>() == null)
            {
                RectTransform rect = (RectTransform)tabButton.transform;
                rect.anchoredPosition = lastButton.anchoredPosition + new Vector2(lastButton.rect.width + 6f, 0f);
            }

            RectTransform lastPage = last.m_page;
            RectTransform page = MenuKit.Rect(lastPage.parent, "Praetoris", 0f, 0f, 0f, 0f);
            page.anchorMin = lastPage.anchorMin;
            page.anchorMax = lastPage.anchorMax;
            page.pivot = lastPage.pivot;
            page.anchoredPosition = lastPage.anchoredPosition;
            page.sizeDelta = lastPage.sizeDelta;
            page.gameObject.SetActive(false);
            PraetorisSettingsTab tab = page.gameObject.AddComponent<PraetorisSettingsTab>();
            tab.Build(menu.Kit, toggleTemplate);
            tabs.m_tabs.Add(new TabHandler.Tab { m_button = tabButton, m_page = page });
        }

        private void Build(MenuKit kit, Toggle template)
        {
            Transform page = transform;
            Row(kit, page, "Main menu background", 50f, 46f);
            kit.Button(page, "<", 350f, 50f, 46f, 46f, 28f, false, () => Step(-1));
            Image well = MenuKit.Rect(page, "Value", 400f, 58f, 180f, 30f).gameObject.AddComponent<Image>();
            well.color = new Color(0f, 0f, 0f, 0.47f);
            well.raycastTarget = false;
            _backgroundName = kit.Label(page, "", MenuFont.Sans, 16f, Color.white, 400f, 58f, 180f, 30f, TextAlignmentOptions.Center);
            kit.Button(page, ">", 584f, 50f, 46f, 46f, 28f, false, () => Step(1));
            _showCard = Check(kit, page, template, "Show the Praetoris server card", 118f);
            _showNews = Check(kit, page, template, "Show server news", 160f);
            _joinWithLast = Check(kit, page, template, "Join with my last character", 202f);
            kit.Label(page, "When this is off, Join Praetoris opens Select Character first.", MenuFont.Serif, 14f, MenuKit.LightOrange,
                350f, 262f, 480f, 40f);
        }

        private static void Row(MenuKit kit, Transform page, string text, float y, float height) =>
            kit.Label(page, text, MenuFont.Serif, 15f, MenuKit.Hex("ffa400"), 0f, y, 334f, height, TextAlignmentOptions.MidlineRight);

        private static Toggle Check(MenuKit kit, Transform page, Toggle template, string text, float y)
        {
            Row(kit, page, text, y, 28f);
            Toggle toggle = Instantiate(template, page);
            toggle.name = text;
            toggle.onValueChanged = new Toggle.ToggleEvent();
            foreach (TMP_Text label in toggle.GetComponentsInChildren<TMP_Text>(true))
            {
                Destroy(label.gameObject);
            }

            MenuKit.Place((RectTransform)toggle.transform, 350f, y, 28f, 28f);
            return toggle;
        }

        private void Step(int step)
        {
            _background = MenuBackgrounds.Next(_background, step);
            _backgroundName.text = _background;
        }

        public void Initialize()
        {
            _background = MainMenuSettings.Background.Value;
            _backgroundName.text = _background;
            _showCard.isOn = MainMenuSettings.ShowServerCard.Value;
            _showNews.isOn = MainMenuSettings.ShowServerNews.Value;
            _joinWithLast.isOn = MainMenuSettings.JoinWithLastCharacter.Value;
        }

        public void OnTabOpen(Button backButton, Button okButton)
        {
        }

        // Back discards the edits: Initialize reads the saved values again the next time Settings opens.
        public void OnBack()
        {
        }

        public void Terminate()
        {
        }

        public void OnSharedSettingChanged(string setting, int value)
        {
        }

        public void OnOkAsync(OkActionCompletedHandler okActionCompletedCallback)
        {
            MainMenuSettings.Background.Value = _background;
            MainMenuSettings.ShowServerCard.Value = _showCard.isOn;
            MainMenuSettings.ShowServerNews.Value = _showNews.isOn;
            MainMenuSettings.JoinWithLastCharacter.Value = _joinWithLast.isOn;
            PraetorisMainMenu.Instance?.Layout();
            okActionCompletedCallback();
        }

        [HarmonyPatch(typeof(Settings), nameof(Settings.Awake))]
        private static class SettingsAwakePatch
        {
            private static void Prefix(Settings __instance)
            {
                if (PraetorisMainMenu.Instance != null)
                {
                    Add(__instance, PraetorisMainMenu.Instance);
                }
            }
        }
    }
}
