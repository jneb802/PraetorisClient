using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace PraetorisClient.MainMenu
{
    // A wood dialog over the dimmed main menu: title, a dark scrolling list, a line of help text and two buttons.
    internal sealed class MenuDialog : MonoBehaviour
    {
        private const float Width = 1000f;
        private const float ListWidth = 888f;

        private MenuKit _kit = null!;
        private RectTransform _content = null!;

        internal static MenuDialog? Open { get; private set; }

        internal static MenuDialog Create(PraetorisMainMenu menu, string title, string? intro, float height, float listTop, float listHeight)
        {
            Open?.Close();
            RectTransform root = MenuKit.Stretch(menu.CanvasRoot, "PraetorisDialog " + title);
            root.SetAsLastSibling();
            Image dim = root.gameObject.AddComponent<Image>();
            dim.color = MenuKit.Shadow(0.46f);
            MenuDialog dialog = root.gameObject.AddComponent<MenuDialog>();
            dialog._kit = menu.Kit;

            RectTransform panel = (RectTransform)menu.Kit.Panel(root, "Panel", 0f, 0f, Width, height, "woodpanel_settings", new Vector2(0.5f, 0.5f)).transform;
            panel.anchoredPosition = Vector2.zero;
            menu.Kit.Label(panel, title, MenuFont.Serif, 32f, MenuKit.Orange, 0f, 16f, Width, 40f, TextAlignmentOptions.Top);
            Image separator = menu.Kit.Image(panel, "panel_separator", 40f, 66f, Width - 80f, 4f);
            separator.rectTransform.anchoredPosition = new Vector2(40f, -66f);
            if (intro != null)
            {
                menu.Kit.Label(panel, intro, MenuFont.Serif, 21f, MenuKit.Text, 56f, 88f, ListWidth, 60f);
            }

            RectTransform list = MenuKit.Rect(panel, "List", 56f, listTop, ListWidth, listHeight);
            Image sunk = list.gameObject.AddComponent<Image>();
            sunk.color = MenuKit.Shadow(0.56f);
            list.gameObject.AddComponent<RectMask2D>();
            RectTransform content = MenuKit.Rect(list, "Content", 24f, 16f, ListWidth - 48f, 0f);
            VerticalLayoutGroup layout = content.gameObject.AddComponent<VerticalLayoutGroup>();
            layout.childControlHeight = layout.childControlWidth = true;
            layout.childForceExpandHeight = false;
            layout.spacing = 2f;
            layout.padding = new RectOffset(0, 0, 0, 16);
            content.gameObject.AddComponent<ContentSizeFitter>().verticalFit = ContentSizeFitter.FitMode.PreferredSize;
            ScrollRect scroll = list.gameObject.AddComponent<ScrollRect>();
            scroll.content = content;
            scroll.horizontal = false;
            scroll.movementType = ScrollRect.MovementType.Clamped;
            scroll.scrollSensitivity = 30f;
            dialog._content = content;
            Open = dialog;
            return dialog;
        }

        internal void Line(string text, MenuFont font, float size, Color color, float spaceBefore = 0f)
        {
            TextMeshProUGUI label = _kit.Label(_content, text, font, size, color, 0f, 0f, ListWidth - 48f, 0f);
            label.margin = new Vector4(0f, spaceBefore, 0f, 0f);
        }

        internal void Footer(string text, float y) =>
            _kit.Label(transform.Find("Panel"), text, MenuFont.Sans, 16f, MenuKit.Text, 56f, y, ListWidth, 44f);

        internal void Buttons(float y, float height, string action, float actionWidth, Action onAction)
        {
            Transform panel = transform.Find("Panel");
            Button back = _kit.Button(panel, "Back", 56f, y, 180f, height, 20f, false, Close);
            _kit.Button(panel, action, 56f + ListWidth - actionWidth, y, actionWidth, height, 20f, true, () => onAction());
            back.Select();
        }

        internal void Close()
        {
            if (Open == this)
            {
                Open = null;
            }

            Destroy(gameObject);
        }

        private void Update()
        {
            if (ZInput.GetKeyDown(KeyCode.Escape) || ZInput.GetButtonDown("JoyBack"))
            {
                Close();
            }
        }
    }

    internal static class NewsWindow
    {
        internal static void Show(PraetorisMainMenu menu)
        {
            MenuDialog dialog = MenuDialog.Create(menu, "Server news", null, 780f, 86f, 500f);
            if (ServerNews.Entries.Count == 0)
            {
                dialog.Line("News is not available right now. See the Discord for news.", MenuFont.Sans, 17f, MenuKit.Text, 4f);
            }

            bool first = true;
            foreach (NewsEntry entry in ServerNews.Entries)
            {
                dialog.Line(entry.Date, MenuFont.Sans, 16f, MenuKit.LightOrange, first ? 4f : 18f);
                dialog.Line(entry.Title.Length > 0 ? entry.Title : entry.Summary, MenuFont.Serif, 22f, MenuKit.Orange);
                if (entry.Text.Length > 0)
                {
                    dialog.Line(entry.Text, MenuFont.Sans, 17f, MenuKit.Text);
                }

                first = false;
            }

            dialog.Footer("The full announcements are in #server-announcements in the Discord.", 604f);
            dialog.Buttons(680f, 52f, "Open #server-announcements", 340f, () => Application.OpenURL(MainMenuSettings.NewsChannelUrl.Value));
        }
    }

    // Replaces the vanilla "Incompatible version" popup when the server mod check (ValheimEnforcer) refuses Praetoris.
    internal static class ModMismatchWindow
    {
        private const string Intro = "Your mods differ from the Praetoris modpack. Update the modpack in your mod manager, then join again.";

        private static readonly Dictionary<string, string> GroupNames = new(StringComparer.OrdinalIgnoreCase)
        {
            ["Version Mismatches"] = "Version mismatches",
            ["Missing Required Mods"] = "Missing required mods",
            ["Non-Allowed Mods"] = "Mods that are not allowed",
            ["Admin-Only Mods (not permitted)"] = "Mods only admins may use",
            ["Admin-Only Mods (require admin)"] = "Mods only admins may use",
            ["Modified Mod Files"] = "Changed mod files",
            ["Unverifiable Mod Files"] = "Mod files the server cannot check",
            ["Mods The Server Has Not Pinned (server misconfiguration)"] = "Mods the server has not set up",
            ["Non-Allowed BepInEx Patchers"] = "Patchers that are not allowed",
            ["Modified BepInEx Patcher Files"] = "Changed patcher files",
            ["Unverifiable BepInEx Patcher Files"] = "Patcher files the server cannot check"
        };

        internal static bool TryShow(PraetorisMainMenu menu)
        {
            List<(string Group, List<string> Items)> groups = ReadEnforcerGroups();
            if (groups.Count == 0)
            {
                return false;
            }

            MenuDialog dialog = MenuDialog.Create(menu, "Could not join", Intro, 600f, 164f, 320f);
            bool first = true;
            foreach ((string group, List<string> items) in groups)
            {
                dialog.Line(group, MenuFont.Sans, 20f, MenuKit.Hex("ffa13c"), first ? 0f : 12f);
                foreach (string item in items)
                {
                    dialog.Line(item, MenuFont.Sans, 17f, MenuKit.Text);
                }

                first = false;
            }

            dialog.Buttons(512f, 56f, "How to update the modpack", 340f, () => Application.OpenURL(MainMenuSettings.ModpackUrl.Value));
            dialog.gameObject.AddComponent<JotunnWindowHider>();
            return true;
        }

        // ValheimEnforcer keeps its last refusal as text in JotunnDetailDisconnectExpansion.FooterMessage:
        // "<b>Group:</b>" lines, each followed by "  • item" lines and explanation lines.
        private static List<(string, List<string>)> ReadEnforcerGroups()
        {
            List<(string, List<string>)> groups = new();
            Type? type = AppDomain.CurrentDomain.GetAssemblies()
                .Where(assembly => assembly.GetName().Name == "ValheimEnforcer")
                .Select(assembly => assembly.GetType("ValheimEnforcer.modules.ModManager+JotunnDetailDisconnectExpansion"))
                .FirstOrDefault(found => found != null);
            string details = type?.GetField("FooterMessage", BindingFlags.Static | BindingFlags.NonPublic | BindingFlags.Public)?.GetValue(null) as string ?? "";
            List<string>? items = null;
            foreach (string raw in details.Split('\n'))
            {
                string line = raw.Trim();
                if (line.StartsWith("<b>", StringComparison.Ordinal) && line.EndsWith(":</b>", StringComparison.Ordinal))
                {
                    string header = line.Substring(3, line.Length - 8);
                    items = new List<string>();
                    groups.Add((GroupNames.TryGetValue(header, out string name) ? name : header, items));
                }
                else if (items != null && (line.StartsWith("•", StringComparison.Ordinal) || line.StartsWith("...", StringComparison.Ordinal)))
                {
                    items.Add(line.TrimStart('•', ' '));
                }
            }

            return groups.Where(group => group.Item2.Count > 0).ToList();
        }

        // Jotunn opens its compatibility window with the same list. The Praetoris window hides it while it is open.
        // Jotunn still fills the window over the next frame, so it is only removed when the Praetoris window closes.
        private sealed class JotunnWindowHider : MonoBehaviour
        {
            private GameObject? _window;

            private void Update()
            {
                if (Jotunn.Managers.GUIManager.CustomGUIFront?.transform.Find("CompatibilityWindow(Clone)") is Transform window &&
                    window.gameObject.activeSelf)
                {
                    window.gameObject.SetActive(false);
                    _window = window.gameObject;
                }
            }

            private void OnDestroy()
            {
                if (_window != null)
                {
                    Destroy(_window);
                }
            }
        }
    }
}
