using System.Linq;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace PraetorisClient.MainMenu
{
    // The Praetoris main menu (design 7A): title and menu list on the left, server card, news and support panels on the right.
    internal sealed class PraetorisMainMenu : MonoBehaviour
    {
        private const float ColumnRight = 96f;
        private const float ColumnTop = 200f;
        private const float ColumnWidth = 560f;
        private const float PanelGap = 20f;
        private const int NewsLines = 3;
        private const float MenuTop = 426f;
        private const float MenuRowHeight = 58f;
        private const float MenuButtonHeight = 46f;
        private const float MenuTextInset = 52f;

        private FejdStartup _startup = null!;
        private MenuKit _kit = null!;
        private RectTransform _root = null!;
        private RawImage _background = null!;
        private AspectRatioFitter _backgroundFitter = null!;
        private Image _backgroundDim = null!;
        private TextMeshProUGUI _season = null!;
        private RectTransform _card = null!;
        private TextMeshProUGUI _cardSeason = null!;
        private Button _join = null!;
        private TextMeshProUGUI _joinLabel = null!;
        private TextMeshProUGUI _status = null!;
        private Button _changeCharacter = null!;
        private RectTransform _news = null!;
        private TextMeshProUGUI[] _newsDates = null!;
        private TextMeshProUGUI[] _newsLines = null!;
        private RectTransform _support = null!;
        private float _joinBlockedUntil;
        private string _shownBackground = "";

        internal static PraetorisMainMenu? Instance { get; private set; }
        internal MenuKit Kit => _kit;
        internal Transform CanvasRoot { get; private set; } = null!;

        internal static void Create(FejdStartup startup)
        {
            if (startup.GetComponent<PraetorisMainMenu>() != null)
            {
                return;
            }

            PraetorisMainMenu menu = startup.gameObject.AddComponent<PraetorisMainMenu>();
            menu._startup = startup;
            menu._kit = new MenuKit(startup);
            menu.Build();
            Instance = menu;
        }

        private void Build()
        {
            Transform mainMenu = _startup.m_mainMenu.transform;
            BuildBackground(mainMenu);
            HideVanilla(mainMenu);

            _root = MenuKit.Stretch(mainMenu, "PraetorisMainMenu");
            _root.SetAsFirstSibling();
            _kit.Image(_root, "darken_blob", -300f, -180f, 1040f, 620f, MenuKit.Shadow(0.85f));
            _kit.Image(_root, "darken_blob", -260f, 300f, 920f, 640f, MenuKit.Shadow(0.95f));
            _kit.Image(_root, "darken_blob", -200f, 860f, 900f, 360f, MenuKit.Shadow(0.8f));
            _kit.Image(_root, "darken_blob", -120f, 80f, 940f, 920f, MenuKit.Shadow(0.6f), new Vector2(1f, 1f));

            TextMeshProUGUI title = _kit.Label(_root, "Praetoris", MenuFont.Norse, 84f, MenuKit.Beige, 96f, 84f, 700f, 90f);
            title.characterSpacing = 4f;
            title.enableWordWrapping = false;
            _season = _kit.Label(_root, MainMenuSettings.SeasonName.Value, MenuFont.Serif, 20f, MenuKit.Text, 96f, 178f, 400f, 30f);
            _kit.Image(_root, "BraidLineHorisontalMedium", 60f, MenuTop - 30f, 420f, 17f, MenuKit.Hex("ff8e00"));
            PlaceMenuList();
            PlaceVersion();

            BuildCard();
            BuildNews();
            BuildSupport();
            PraetorisCredits.Add(_startup);
            // SetupGui pointed the menu list at the hidden store button. Point it at Join Praetoris instead.
            foreach (Button button in _startup.m_menuList.GetComponentsInChildren<Button>(true))
            {
                GuiUtils.SetNavigationRight(button, _join);
            }

            ServerNews.Changed += RefreshNews;
            RefreshNews();
            Layout();
        }

        private void BuildBackground(Transform mainMenu)
        {
            // The picture sits behind every menu panel, so Settings and Credits keep it too.
            CanvasRoot = mainMenu.GetComponentInParent<Canvas>().rootCanvas.transform;
            RectTransform holder = MenuKit.Stretch(CanvasRoot, "PraetorisMenuBackground");
            holder.SetAsFirstSibling();
            RectTransform pictureRect = MenuKit.Stretch(holder, "Picture");
            pictureRect.anchorMin = pictureRect.anchorMax = new Vector2(0.5f, 0.5f);
            _background = pictureRect.gameObject.AddComponent<RawImage>();
            _background.raycastTarget = false;
            _backgroundFitter = pictureRect.gameObject.AddComponent<AspectRatioFitter>();
            _backgroundFitter.aspectMode = AspectRatioFitter.AspectMode.EnvelopeParent;
            _backgroundDim = MenuKit.Stretch(holder, "Dim").gameObject.AddComponent<Image>();
            _backgroundDim.color = MenuKit.Shadow(0.46f);
            _backgroundDim.raycastTarget = false;
        }

        private void HideVanilla(Transform mainMenu)
        {
            _startup.m_moddedText.SetActive(false);
            _startup.m_merchStoreButtonParent.SetActive(false);
            _startup.m_changeLog.SetActive(false);
            _startup.m_showChangelogButton.SetActive(false);
            _startup.m_changeLogNotice.SetActive(false);
            _startup.m_showEulaButton.SetActive(false);
            _startup.m_showLogButton.SetActive(false);
            foreach (Transform child in mainMenu)
            {
                if (child.name.IndexOf("logo", System.StringComparison.OrdinalIgnoreCase) >= 0)
                {
                    child.gameObject.SetActive(false);
                }
            }
        }

        private void PlaceMenuList()
        {
            // The vanilla list carries its own ornament and shadow. The design uses the ornament and blobs above instead.
            RectTransform list = (RectTransform)_startup.m_menuList.transform;
            foreach (string decoration in new[] { "ornament", "darken" })
            {
                list.Find(decoration)?.gameObject.SetActive(false);
            }

            // Each entry has a 37 px knot and a 15 px gap left of its text, so the list starts 52 px left of the text column.
            MenuKit.Place(list, 96f - MenuTextInset, MenuTop, 452f, 480f);
            RectTransform entries = list.Find("MenuEntries") as RectTransform ?? list;
            entries.anchorMin = Vector2.zero;
            entries.anchorMax = Vector2.one;
            entries.offsetMin = entries.offsetMax = Vector2.zero;
            if (entries.GetComponent<VerticalLayoutGroup>() is VerticalLayoutGroup layout)
            {
                layout.childAlignment = TextAnchor.UpperLeft;
                layout.padding = new RectOffset(0, 0, 0, 0);
                layout.spacing = MenuRowHeight - MenuButtonHeight;
            }

            foreach (Button button in entries.GetComponentsInChildren<Button>(true))
            {
                foreach (TMP_Text text in button.GetComponentsInChildren<TMP_Text>(true))
                {
                    text.fontSize = 40f;
                }
            }
        }

        private void PlaceVersion()
        {
            _startup.m_versionLabel.gameObject.SetActive(false);
            string text = "Valheim " + global::Version.CurrentVersion + " · PraetorisClient " + PraetorisClientPlugin.TraceModVersion;
            _kit.Label(_root, text, MenuFont.Sans, 13f, Color.white, 96f, 40f, 800f, 20f,
                TextAlignmentOptions.BottomLeft, Vector2.zero).enableWordWrapping = false;
        }

        private void BuildCard()
        {
            _card = (RectTransform)_kit.Panel(_root, "ServerCard", ColumnRight, ColumnTop, ColumnWidth, 240f, anchor: new Vector2(1f, 1f)).transform;
            _kit.Label(_card, "Praetoris server", MenuFont.Serif, 32f, MenuKit.Beige, 32f, 20f, 360f, 40f);
            _cardSeason = _kit.Label(_card, MainMenuSettings.SeasonName.Value, MenuFont.Sans, 18f, MenuKit.Hex("ffa826"),
                32f, 30f, 160f, 24f, TextAlignmentOptions.TopRight, new Vector2(1f, 1f));
            Separator(_card, 70f);
            _join = _kit.Button(_card, "Join Praetoris", 32f, 88f, 496f, 80f, 32f, true, () => OnJoin(false));
            _joinLabel = _join.GetComponentInChildren<TextMeshProUGUI>();
            _status = _kit.Label(_card, "", MenuFont.Sans, 17f, MenuKit.Text, 34f, 192f, 492f, 24f);
            _status.enableWordWrapping = false;
            _status.overflowMode = TextOverflowModes.Ellipsis;
            _changeCharacter = _kit.Button(_card, "Change character", 348f, 182f, 180f, 40f, 15f, false, () => OnJoin(true));
        }

        private void BuildNews()
        {
            _news = (RectTransform)_kit.Panel(_root, "ServerNews", ColumnRight, 0f, ColumnWidth, 172f, anchor: new Vector2(1f, 1f)).transform;
            Button open = _news.gameObject.AddComponent<Button>();
            open.transition = Selectable.Transition.None;
            open.onClick.AddListener(() => NewsWindow.Show(this));
            _kit.Tooltip(_news.gameObject, "Server news", "Click to read all server news.");
            _kit.Label(_news, "Server news", MenuFont.Serif, 26f, LightOrangeTitle, 32f, 20f, 400f, 34f);
            _newsDates = new TextMeshProUGUI[NewsLines];
            _newsLines = new TextMeshProUGUI[NewsLines];
            for (int line = 0; line < NewsLines; line++)
            {
                float y = 64f + line * 28f;
                _newsDates[line] = _kit.Label(_news, "", MenuFont.Sans, 16f, MenuKit.LightOrange, 34f, y, 64f, 22f);
                _newsLines[line] = _kit.Label(_news, "", MenuFont.Sans, 16f, MenuKit.Text, 112f, y, 414f, 22f);
                _newsDates[line].enableWordWrapping = _newsLines[line].enableWordWrapping = false;
                _newsLines[line].overflowMode = TextOverflowModes.Ellipsis;
            }
        }

        private static Color LightOrangeTitle => MenuKit.Hex("ffb65c");

        private void BuildSupport()
        {
            _support = (RectTransform)_kit.Panel(_root, "Support", ColumnRight, 0f, ColumnWidth, 214f, anchor: new Vector2(1f, 1f)).transform;
            TextMeshProUGUI text = _kit.Label(_support, "If you enjoy Praetoris and my mods, you can support me on Patreon.",
                MenuFont.Serif, 19f, MenuKit.Text, 34f, 26f, 492f, 56f);
            text.lineSpacing = 4f;
            _kit.Label(_support, "warpalicious", MenuFont.Serif, 16f, MenuKit.LightOrange, 34f, 84f, 300f, 22f);
            Button patreon = _kit.Button(_support, "Support me on Patreon", 32f, 122f, 280f, 64f, 23f, true,
                () => Application.OpenURL(MainMenuSettings.PatreonUrl.Value));
            _kit.Tooltip(patreon.gameObject, "Support me on Patreon", "Opens patreon.com/cw/warpalicious in your web browser. The game stays on the main menu.");
            Button discord = _kit.Button(_support, "Join the Discord", 322f, 122f, 206f, 64f, 23f, false,
                () => Application.OpenURL(MainMenuSettings.DiscordUrl.Value));
            _kit.Tooltip(discord.gameObject, "Join the Discord", "Opens the Praetoris Discord invite in your web browser. The game stays on the main menu.");
        }

        private void Separator(Transform parent, float y)
        {
            Image separator = _kit.Image(parent, "panel_separator", 18f, y, 0f, 4f);
            RectTransform rect = separator.rectTransform;
            rect.anchorMin = new Vector2(0f, 1f);
            rect.anchorMax = new Vector2(1f, 1f);
            rect.offsetMin = new Vector2(18f, -y - 4f);
            rect.offsetMax = new Vector2(-18f, -y);
        }

        internal void Layout()
        {
            float y = ColumnTop;
            foreach ((RectTransform panel, bool shown) in new[]
                     {
                         (_card, MainMenuSettings.ShowServerCard.Value),
                         (_news, MainMenuSettings.ShowServerNews.Value),
                         (_support, true)
                     })
            {
                panel.gameObject.SetActive(shown);
                if (!shown)
                {
                    continue;
                }

                panel.anchoredPosition = new Vector2(-ColumnRight, -y);
                y += panel.sizeDelta.y + PanelGap;
            }

            _season.text = _cardSeason.text = MainMenuSettings.SeasonName.Value;
        }

        private void OnJoin(bool chooseCharacter)
        {
            if (Time.unscaledTime < _joinBlockedUntil)
            {
                return;
            }

            _joinBlockedUntil = Time.unscaledTime + 3f;
            PraetorisJoin.Join(_startup, chooseCharacter);
        }

        private void Update()
        {
            UpdateBackground();
            if (!_startup.m_mainMenu.activeInHierarchy)
            {
                return;
            }

            ServerStatus.Tick();
            ServerNews.Refresh(this);
            UpdateCard();
        }

        private void UpdateBackground()
        {
            string choice = MainMenuSettings.Background.Value;
            if (choice != _shownBackground)
            {
                _shownBackground = choice;
                Texture2D? texture = MenuBackgrounds.Load(choice);
                _background.texture = texture;
                if (texture != null)
                {
                    _backgroundFitter.aspectRatio = (float)texture.width / texture.height;
                }
            }

            MenuScene.Definition? scene = MenuScene.Find(choice);
            if (scene != null)
            {
                MenuScene.Show(_startup, scene);
            }
            else
            {
                MenuScene.Hide();
            }

            // The picture covers the 3D scene until the scene is built, and on every screen when the choice is a picture.
            bool sceneReady = scene != null && MenuScene.Current != null && MenuScene.Current.Ready;
            bool menuScreen = _startup.m_mainMenu.activeInHierarchy || _startup.m_creditsPanel.activeInHierarchy || Settings.instance != null;
            bool shown = _background.texture != null && !sceneReady && (menuScreen || scene != null) && !CinematicsManager.IsStartedPlaying();
            _background.transform.parent.gameObject.SetActive(shown);
            _backgroundDim.enabled = !_startup.m_mainMenu.activeInHierarchy;
        }

        private void UpdateCard()
        {
            if (!_card.gameObject.activeSelf)
            {
                return;
            }

            ServerStatusResult status = ServerStatus.Latest;
            PlayerProfile? profile = PraetorisJoin.SelectedProfile(_startup);
            bool offline = status.State == ServerState.NoAnswer && ServerNews.LastFetchReachedWeb;
            string online = status.State is ServerState.Online or ServerState.Full ? status.Players + " online" : "";
            string name = profile == null ? "" : "you join as <color=#ffe200>" + Escape(profile.GetName()) + "</color>";

            string line;
            if (offline)
            {
                line = "The server does not answer. See the Discord for news.";
            }
            else if (profile == null)
            {
                line = Join(online, "Join Praetoris makes your first character");
            }
            else if (status.State == ServerState.Full)
            {
                line = "<color=#ffa826>Server full</color> · " + status.Players + "/" + status.MaxPlayers + " online";
            }
            else if (status.State == ServerState.Online)
            {
                line = Join(online, name);
            }
            else if (status.State == ServerState.Checking)
            {
                line = Join("Checking the server", name);
            }
            else
            {
                line = Join("Status unknown", name);
            }

            _joinLabel.text = offline ? "Server offline" : "Join Praetoris";
            MenuKit.SetEnabled(_join, !offline);
            _status.text = line;
            bool change = profile != null && !offline;
            _changeCharacter.gameObject.SetActive(change);
            _status.rectTransform.sizeDelta = new Vector2(change ? 306f : 492f, 24f);
        }

        private static string Join(string first, string second) =>
            first.Length == 0 ? second : second.Length == 0 ? first : first + " · " + second;

        private static string Escape(string text) => text.Replace("<", "").Replace(">", "");

        private void RefreshNews()
        {
            for (int line = 0; line < NewsLines; line++)
            {
                NewsEntry? entry = line < ServerNews.Entries.Count ? ServerNews.Entries[line] : null;
                _newsDates[line].text = entry?.Date ?? "";
                _newsLines[line].text = entry == null ? "" : entry.Summary.Length > 0 ? entry.Summary : entry.Title;
            }

            if (ServerNews.Entries.Count == 0)
            {
                _newsLines[0].rectTransform.anchoredPosition = new Vector2(34f, -64f);
                _newsLines[0].text = ServerNews.State == NewsState.Loading ? "Loading the news." : "News is not available right now. See the Discord for news.";
            }
            else
            {
                _newsLines[0].rectTransform.anchoredPosition = new Vector2(112f, -64f);
            }
        }

        private void OnDestroy()
        {
            ServerNews.Changed -= RefreshNews;
            if (Instance == this)
            {
                Instance = null;
            }
        }
    }
}
