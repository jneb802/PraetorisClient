using System;
using System.Collections.Generic;
using System.Linq;
using TMPro;
using UnityEngine;
using UnityEngine.Events;
using UnityEngine.UI;

namespace PraetorisClient.MainMenu
{
    internal enum MenuFont
    {
        Norse,
        Serif,
        Sans
    }

    // Builds main menu UI from the game's own sprites, fonts and button behaviour.
    internal sealed class MenuKit
    {
        internal static readonly Color Orange = Hex("ffa300");
        internal static readonly Color LightOrange = Hex("ffb75c");
        internal static readonly Color Beige = Hex("d9b887");
        internal static readonly Color Text = Hex("ececec");
        internal static readonly Color Yellow = Hex("ffe200");
        internal static readonly Color Gray = Hex("8c8c8c");

        private readonly Dictionary<MenuFont, (TMP_FontAsset Font, Material Material)> _fonts = new();
        private readonly Dictionary<string, Image> _imageTemplates = new();
        private readonly Dictionary<string, Sprite> _sprites = new();
        private readonly Button _buttonTemplate;
        private readonly GameObject? _tooltipPrefab;

        internal MenuKit(FejdStartup startup)
        {
            _buttonTemplate = startup.m_csStartButton;
            foreach (TMP_Text text in startup.GetComponentsInChildren<TMP_Text>(true))
            {
                AddFont(text.font, text.fontSharedMaterial);
            }

            foreach (TMP_FontAsset font in Resources.FindObjectsOfTypeAll<TMP_FontAsset>())
            {
                AddFont(font, font.material);
            }

            foreach (Image image in startup.GetComponentsInChildren<Image>(true))
            {
                if (image.sprite != null && !_imageTemplates.ContainsKey(image.sprite.name))
                {
                    _imageTemplates[image.sprite.name] = image;
                }
            }

            _tooltipPrefab = startup.GetComponentsInChildren<UITooltip>(true).Select(item => item.m_tooltipPrefab).FirstOrDefault(item => item != null)
                ?? Resources.FindObjectsOfTypeAll<UITooltip>().Select(item => item.m_tooltipPrefab).FirstOrDefault(item => item != null);
            PraetorisClientPlugin.Log.LogDebug("Main menu fonts: " + string.Join(", ", _fonts.Select(item => item.Key + "=" + item.Value.Font.name)));
        }

        internal Sprite? Sprite(string name)
        {
            if (_sprites.TryGetValue(name, out Sprite sprite))
            {
                return sprite;
            }

            sprite = _imageTemplates.TryGetValue(name, out Image template)
                ? template.sprite
                : Resources.FindObjectsOfTypeAll<Sprite>().FirstOrDefault(item => item.name == name);
            if (sprite == null)
            {
                PraetorisClientPlugin.Log.LogWarning("Main menu sprite not found: " + name);
                return null;
            }

            _sprites[name] = sprite;
            return sprite;
        }

        internal static RectTransform Rect(Transform parent, string name, float x, float y, float width, float height, Vector2? anchor = null)
        {
            GameObject gameObject = new(name, typeof(RectTransform));
            gameObject.layer = parent.gameObject.layer;
            RectTransform rect = (RectTransform)gameObject.transform;
            rect.SetParent(parent, false);
            Place(rect, x, y, width, height, anchor);
            return rect;
        }

        // Positions use the design's top-left origin. Anchor (1, 1) measures x from the right edge instead.
        internal static void Place(RectTransform rect, float x, float y, float width, float height, Vector2? anchor = null)
        {
            Vector2 corner = anchor ?? new Vector2(0f, 1f);
            rect.anchorMin = rect.anchorMax = rect.pivot = corner;
            rect.anchoredPosition = new Vector2(corner.x > 0.5f ? -x : x, corner.y > 0.5f ? -y : y);
            rect.sizeDelta = new Vector2(width, height);
        }

        internal static RectTransform Stretch(Transform parent, string name)
        {
            RectTransform rect = Rect(parent, name, 0f, 0f, 0f, 0f);
            rect.anchorMin = Vector2.zero;
            rect.anchorMax = Vector2.one;
            rect.pivot = new Vector2(0.5f, 0.5f);
            rect.offsetMin = rect.offsetMax = Vector2.zero;
            return rect;
        }

        internal TextMeshProUGUI Label(Transform parent, string text, MenuFont font, float size, Color color,
            float x, float y, float width, float height, TextAlignmentOptions alignment = TextAlignmentOptions.TopLeft, Vector2? anchor = null)
        {
            RectTransform rect = Rect(parent, "Text", x, y, width, height, anchor);
            // The label wakes up only after its font is set. Otherwise TextMesh Pro looks for its default font and logs a warning.
            rect.gameObject.SetActive(false);
            TextMeshProUGUI label = rect.gameObject.AddComponent<TextMeshProUGUI>();
            if (_fonts.TryGetValue(font, out (TMP_FontAsset Font, Material Material) face))
            {
                label.font = face.Font;
                label.fontSharedMaterial = face.Material;
            }

            label.text = text;
            label.fontSize = size;
            label.color = color;
            label.alignment = alignment;
            label.enableWordWrapping = true;
            label.overflowMode = TextOverflowModes.Overflow;
            label.raycastTarget = false;
            label.richText = true;
            rect.gameObject.SetActive(true);
            return label;
        }

        internal Image Image(Transform parent, string spriteName, float x, float y, float width, float height, Color? color = null, Vector2? anchor = null)
        {
            RectTransform rect = Rect(parent, spriteName, x, y, width, height, anchor);
            Image image = rect.gameObject.AddComponent<Image>();
            image.raycastTarget = false;
            Style(image, spriteName);
            if (color.HasValue)
            {
                image.color = color.Value;
            }

            return image;
        }

        internal Image Panel(Transform parent, string name, float x, float y, float width, float height, string spriteName = "woodpanel_serverlist", Vector2? anchor = null)
        {
            Image panel = Image(parent, spriteName, x, y, width, height, null, anchor);
            panel.name = name;
            panel.raycastTarget = true;
            return panel;
        }

        internal Button Button(Transform parent, string text, float x, float y, float width, float height, float fontSize,
            bool highlighted, UnityAction onClick, Vector2? anchor = null)
        {
            RectTransform rect = Rect(parent, "Button " + text, x, y, width, height, anchor);
            Image image = rect.gameObject.AddComponent<Image>();
            Image? templateImage = _buttonTemplate.GetComponent<Image>();
            if (templateImage != null)
            {
                image.type = templateImage.type;
                image.material = templateImage.material;
                image.pixelsPerUnitMultiplier = templateImage.pixelsPerUnitMultiplier;
                image.sprite = templateImage.sprite;
            }

            if (highlighted && Sprite("button_highlight") is Sprite highlight)
            {
                image.sprite = highlight;
            }

            Button button = rect.gameObject.AddComponent<Button>();
            button.targetGraphic = image;
            button.transition = _buttonTemplate.transition;
            button.colors = _buttonTemplate.colors;
            button.spriteState = _buttonTemplate.spriteState;
            button.onClick.AddListener(onClick);
            if (_buttonTemplate.GetComponent<ButtonSfx>() is ButtonSfx templateSfx)
            {
                ButtonSfx sfx = rect.gameObject.AddComponent<ButtonSfx>();
                sfx.m_sfxPrefab = templateSfx.m_sfxPrefab;
                sfx.m_sfxPrefabVibrationOnly = templateSfx.m_sfxPrefabVibrationOnly;
                sfx.m_selectSfxPrefab = templateSfx.m_selectSfxPrefab;
                sfx.m_selectSfxPrefabVibrationOnly = templateSfx.m_selectSfxPrefabVibrationOnly;
                sfx.m_enterSfxPrefab = templateSfx.m_enterSfxPrefab;
                sfx.m_enterSfxPrefabVibrationOnly = templateSfx.m_enterSfxPrefabVibrationOnly;
            }

            TextMeshProUGUI label = Label(rect, text, MenuFont.Serif, fontSize, Orange, 0f, 0f, 0f, 0f, TextAlignmentOptions.Center);
            RectTransform labelRect = label.rectTransform;
            labelRect.anchorMin = Vector2.zero;
            labelRect.anchorMax = Vector2.one;
            labelRect.offsetMin = new Vector2(6f, 0f);
            labelRect.offsetMax = new Vector2(-6f, 0f);
            label.enableWordWrapping = false;
            return button;
        }

        internal static void SetEnabled(Button button, bool enabled)
        {
            button.interactable = enabled;
            if (button.GetComponentInChildren<TMP_Text>() is TMP_Text label)
            {
                label.color = enabled ? Orange : Gray;
            }
        }

        internal void Tooltip(GameObject target, string topic, string text)
        {
            if (_tooltipPrefab == null)
            {
                return;
            }

            UITooltip tooltip = target.AddComponent<UITooltip>();
            tooltip.m_tooltipPrefab = _tooltipPrefab;
            tooltip.m_topic = topic;
            tooltip.m_text = text;
        }

        // The game blends UI in linear colour space, so a black overlay darkens less than the same alpha in the design.
        // This alpha gives the darkening that the design alpha gives in sRGB.
        internal static Color Shadow(float designAlpha)
        {
            float alpha = QualitySettings.activeColorSpace == ColorSpace.Linear ? 1f - Mathf.Pow(1f - designAlpha, 2.2f) : designAlpha;
            return new Color(0f, 0f, 0f, alpha);
        }

        internal static Color Hex(string hex)
        {
            ColorUtility.TryParseHtmlString("#" + hex, out Color color);
            return color;
        }

        private void Style(Image image, string spriteName)
        {
            image.sprite = Sprite(spriteName);
            if (_imageTemplates.TryGetValue(spriteName, out Image template))
            {
                image.type = template.type;
                image.material = template.material;
                image.pixelsPerUnitMultiplier = template.pixelsPerUnitMultiplier;
                image.color = template.color;
            }
            else if (image.sprite != null && image.sprite.border != Vector4.zero)
            {
                image.type = UnityEngine.UI.Image.Type.Sliced;
            }
        }

        private void AddFont(TMP_FontAsset? font, Material? material)
        {
            if (font == null || material == null)
            {
                return;
            }

            string name = font.name;
            MenuFont? face = null;
            if (name.IndexOf("Norse", StringComparison.OrdinalIgnoreCase) >= 0 && name.IndexOf("bold", StringComparison.OrdinalIgnoreCase) >= 0)
            {
                face = MenuFont.Norse;
            }
            else if (name.IndexOf("AveriaSerif", StringComparison.OrdinalIgnoreCase) >= 0)
            {
                face = MenuFont.Serif;
            }
            else if (name.IndexOf("AveriaSans", StringComparison.OrdinalIgnoreCase) >= 0)
            {
                face = MenuFont.Sans;
            }

            if (face.HasValue && !_fonts.ContainsKey(face.Value))
            {
                _fonts[face.Value] = (font, material);
            }
        }
    }
}
