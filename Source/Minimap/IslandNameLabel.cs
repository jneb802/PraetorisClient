using HarmonyLib;
using PraetorisClient.Islands;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace PraetorisClient.Map
{
    /// <summary>Where the island name sits around the small minimap.</summary>
    internal enum IslandNamePosition
    {
        Off,
        BelowMap,
        AboveMap,
        InsideTopLeft,
        UnderBiomeName,
        LeftOfMap
    }

    /// <summary>
    /// Shows the name of the island the local player stands on next to the small minimap. The text is a copy of the
    /// game's biome label, so it uses the same font and style. The island is looked up at most once a second, and only
    /// after the island map has finished building; at sea the label is hidden.
    /// </summary>
    [HarmonyPatch(typeof(Minimap), "Update")]
    internal static class IslandNameLabel
    {
        private const float RefreshSeconds = 1f;
        private const float OnIslandSearch = 48f;
        private const float Gap = 6f;

        private static TMP_Text? _label;
        private static RectTransform? _frame;
        private static Minimap? _owner;
        private static readonly Vector3[] Corners = new Vector3[4];
        private static IslandNamePosition _placed = (IslandNamePosition)(-1);
        private static float _nextRefresh;

        [HarmonyPostfix]
        private static void Postfix(Minimap __instance)
        {
            // The label may hang outside the small map's root, so it hides here as soon as the small map or the HUD does.
            if (_label != null && _label.gameObject.activeSelf && !Visible(__instance)) _label.gameObject.SetActive(false);
            if (Time.time < _nextRefresh) return;
            _nextRefresh = Time.time + RefreshSeconds;

            IslandNamePosition position = PraetorisClientPlugin.IslandNamePosition.Value;
            Player player = Player.m_localPlayer;
            string name = "";
            if (position != IslandNamePosition.Off && player != null && Visible(__instance))
            {
                IslandMap? map = IslandDetection.GetIfReady();
                Vector3 at = player.transform.position;
                if (map != null && map.TryGetIsland(at.x, at.z, out IslandInfo island, OnIslandSearch)) name = island.Name;
            }

            TMP_Text? label = name.Length > 0 ? Ensure(__instance) : _label;
            if (label == null) return;
            if (name.Length == 0)
            {
                if (label.gameObject.activeSelf) label.gameObject.SetActive(false);
                return;
            }

            FitFrame(__instance);
            if (_placed != position) Place(label, position);
            if (position == IslandNamePosition.UnderBiomeName) FollowBiomeName(__instance, label);
            if (label.text != name) label.text = name;
            if (!label.gameObject.activeSelf) label.gameObject.SetActive(true);
        }

        private static bool Visible(Minimap minimap) =>
            minimap.m_mode == Minimap.MapMode.Small && !Hud.IsUserHidden() &&
            minimap.m_smallRoot != null && minimap.m_smallRoot.activeInHierarchy;

        /// <summary>Puts the label's top right corner at the bottom right of the biome name's text, like a second line.</summary>
        private static void FollowBiomeName(Minimap minimap, TMP_Text label)
        {
            TMP_Text biome = minimap.m_biomeNameSmall;
            if (_frame == null || biome == null || biome.text.Length == 0) return;
            Bounds bounds = biome.textBounds;
            Vector3 corner = biome.rectTransform.TransformPoint(new Vector3(bounds.max.x, bounds.min.y, 0f));
            Vector3 local = _frame.InverseTransformPoint(corner);
            label.rectTransform.anchoredPosition = new Vector2(local.x, local.y);
        }

        private static TMP_Text? Ensure(Minimap minimap)
        {
            if (_label != null && _owner == minimap) return _label;
            if (minimap.m_biomeNameSmall == null || minimap.m_mapImageSmall == null || minimap.m_smallRoot == null) return null;

            // The map image sits under a mask; a label outside the map must hang above the outermost mask.
            Transform host = minimap.m_mapImageSmall.transform;
            for (Transform? t = host; t != null && t != minimap.m_smallRoot.transform.parent; t = t.parent)
            {
                if ((t.GetComponent<Mask>() != null || t.GetComponent<RectMask2D>() != null) && t.parent != null) host = t.parent;
            }

            GameObject frame = new GameObject("PraetorisIslandFrame", typeof(RectTransform));
            _frame = (RectTransform)frame.transform;
            _frame.SetParent(host, false);
            _frame.SetAsLastSibling();

            GameObject copy = Object.Instantiate(minimap.m_biomeNameSmall.gameObject, _frame, false);
            copy.name = "PraetorisIslandName";
            Animator animator = copy.GetComponent<Animator>();
            if (animator != null) Object.Destroy(animator);
            _label = copy.GetComponent<TMP_Text>();
            _label.enableWordWrapping = false;
            _label.overflowMode = TextOverflowModes.Overflow;
            _label.raycastTarget = false;
            _owner = minimap;
            _placed = (IslandNamePosition)(-1);
            return _label;
        }

        /// <summary>Lays the frame over the map image, so the anchors below are relative to the visible map.</summary>
        private static void FitFrame(Minimap minimap)
        {
            if (_frame == null || minimap.m_mapImageSmall == null) return;
            Transform host = _frame.parent;
            minimap.m_mapImageSmall.rectTransform.GetWorldCorners(Corners);
            Vector3 min = host.InverseTransformPoint(Corners[0]);
            Vector3 max = host.InverseTransformPoint(Corners[2]);
            _frame.anchorMin = _frame.anchorMax = _frame.pivot = new Vector2(0.5f, 0.5f);
            _frame.localPosition = (min + max) * 0.5f;
            _frame.sizeDelta = new Vector2(max.x - min.x, max.y - min.y);
        }

        /// <summary>Anchors the label to the frame over the map image: outside an edge, or inside a free corner.</summary>
        private static void Place(TMP_Text label, IslandNamePosition position)
        {
            RectTransform rect = label.rectTransform;
            rect.sizeDelta = new Vector2(400f, 30f);
            switch (position)
            {
                case IslandNamePosition.AboveMap:
                    Set(rect, new Vector2(0.5f, 1f), new Vector2(0.5f, 0f), new Vector2(0f, Gap));
                    label.alignment = TextAlignmentOptions.Bottom;
                    break;
                case IslandNamePosition.InsideTopLeft:
                    Set(rect, new Vector2(0f, 1f), new Vector2(0f, 1f), new Vector2(Gap, -Gap));
                    label.alignment = TextAlignmentOptions.TopLeft;
                    break;
                case IslandNamePosition.UnderBiomeName:
                    // FollowBiomeName sets the position relative to the frame centre on every refresh.
                    Set(rect, new Vector2(0.5f, 0.5f), new Vector2(1f, 1f), Vector2.zero);
                    label.alignment = TextAlignmentOptions.TopRight;
                    break;
                case IslandNamePosition.LeftOfMap:
                    Set(rect, new Vector2(0f, 0f), new Vector2(1f, 0f), new Vector2(-Gap, 0f));
                    label.alignment = TextAlignmentOptions.BottomRight;
                    break;
                default:
                    Set(rect, new Vector2(0.5f, 0f), new Vector2(0.5f, 1f), new Vector2(0f, -Gap));
                    label.alignment = TextAlignmentOptions.Top;
                    break;
            }

            _placed = position;
        }

        private static void Set(RectTransform rect, Vector2 anchor, Vector2 pivot, Vector2 offset)
        {
            rect.anchorMin = anchor;
            rect.anchorMax = anchor;
            rect.pivot = pivot;
            rect.anchoredPosition = offset;
        }
    }
}
