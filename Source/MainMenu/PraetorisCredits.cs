using System.Collections.Generic;
using TMPro;
using UnityEngine;

namespace PraetorisClient.MainMenu
{
    // Puts a Praetoris section at the top of the game's Credits, above Iron Gate.
    internal static class PraetorisCredits
    {
        private const string SectionName = "Praetoris";
        private const float SectionHeight = 470f;
        private const float OrnamentAboveIronGate = 85f;
        private const string Lines =
            "<color=#ffb75c>Server, modpack and mods</color>\nwarpalicious\n\n" +
            "<color=#ffb75c>Patreon supporters and Praetoris players</color>\nThank you for playing";

        internal static void Add(FejdStartup startup)
        {
            RectTransform list = startup.m_creditsList;
            if (list.Find(SectionName) != null)
            {
                return;
            }

            Transform? ironGate = list.Find("Irongate");
            if (ironGate == null)
            {
                PraetorisClientPlugin.Log.LogWarning("The Credits list has no Iron Gate section. The Praetoris section is not added.");
                return;
            }

            MakeRoomAtTop(list);

            RectTransform ironGateRect = (RectTransform)ironGate;
            RectTransform header = Object.Instantiate(ironGateRect, list);
            header.name = SectionName;
            header.anchoredPosition = ironGateRect.anchoredPosition + new Vector2(0f, SectionHeight);
            SetText(header.GetComponent<TMP_Text>(), "PRAETORIS");
            if (header.Find("Text")?.GetComponent<TMP_Text>() is TMP_Text body)
            {
                SetText(body, Lines);
                body.alignment = TextAlignmentOptions.Top;
                body.rectTransform.sizeDelta = new Vector2(900f, body.rectTransform.sizeDelta.y);
            }

            if (list.Find("ornament") is RectTransform ornament)
            {
                RectTransform line = Object.Instantiate(ornament, list);
                line.name = SectionName + " ornament";
                line.anchorMin = line.anchorMax = ironGateRect.anchorMin;
                line.anchoredPosition = new Vector2(ironGateRect.anchoredPosition.x, ironGateRect.anchoredPosition.y + OrnamentAboveIronGate);
                line.gameObject.SetActive(true);
            }
        }

        // The list grows by the section height. Every game section keeps its place from the list bottom,
        // so the free space is at the top and the credits still end on "THANK YOU!!!".
        private static void MakeRoomAtTop(RectTransform list)
        {
            List<(Transform Child, Vector3 Position)> children = new();
            foreach (Transform child in list)
            {
                children.Add((child, child.position));
            }

            Vector3[] before = new Vector3[4];
            list.GetWorldCorners(before);
            list.sizeDelta += new Vector2(0f, SectionHeight);
            Vector3[] after = new Vector3[4];
            list.GetWorldCorners(after);
            Vector3 bottomShift = new(0f, after[0].y - before[0].y, 0f);
            foreach ((Transform child, Vector3 position) in children)
            {
                child.position = position + bottomShift;
            }
        }

        private static void SetText(TMP_Text? text, string value)
        {
            if (text == null)
            {
                return;
            }

            Localization.instance.RemoveTextFromCache(text);
            text.text = value;
        }
    }
}
