using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using BepInEx;
using Newtonsoft.Json.Linq;
using UnityEngine;
using UnityEngine.Networking;

namespace PraetorisClient.MainMenu
{
    internal sealed class NewsEntry
    {
        internal string Date = "";
        internal string Title = "";
        internal string Summary = "";
        internal string Text = "";
    }

    internal enum NewsState
    {
        Loading,
        Live,
        Cached,
        Unavailable
    }

    // Reads the news file from the web. The last good copy is kept on disk for when the network is down.
    internal static class ServerNews
    {
        private const int TimeoutSeconds = 8;
        private const float RefreshSeconds = 600f;
        private static readonly string CacheFile = Path.Combine(Paths.CachePath, "PraetorisClient.news.json");
        private static float _fetchedAt = float.NegativeInfinity;
        private static float _fetchStartedAt = float.NegativeInfinity;

        internal static NewsState State { get; private set; } = NewsState.Loading;
        internal static bool LastFetchReachedWeb { get; private set; }
        internal static IReadOnlyList<NewsEntry> Entries { get; private set; } = Array.Empty<NewsEntry>();
        internal static IReadOnlyList<string> Tips { get; private set; } = Array.Empty<string>();
        internal static event Action? Changed;

        internal static void Refresh(MonoBehaviour host)
        {
            // A fetch stops without an answer when its menu is destroyed, so a fetch older than the timeout no longer counts.
            bool fetching = Time.unscaledTime - _fetchStartedAt < TimeoutSeconds + 2;
            if (fetching || Time.unscaledTime - _fetchedAt < RefreshSeconds)
            {
                return;
            }

            _fetchStartedAt = Time.unscaledTime;
            if (Entries.Count == 0 && TryLoad(ReadCache(), NewsState.Cached))
            {
                Changed?.Invoke();
            }

            host.StartCoroutine(Fetch());
        }

        private static IEnumerator Fetch()
        {
            using UnityWebRequest request = UnityWebRequest.Get(MainMenuSettings.NewsUrl.Value);
            request.timeout = TimeoutSeconds;
            yield return request.SendWebRequest();
            _fetchStartedAt = float.NegativeInfinity;
            _fetchedAt = Time.unscaledTime;
            LastFetchReachedWeb = request.result is UnityWebRequest.Result.Success or UnityWebRequest.Result.ProtocolError;
            if (request.result == UnityWebRequest.Result.Success && TryLoad(request.downloadHandler.text, NewsState.Live))
            {
                WriteCache(request.downloadHandler.text);
            }
            else
            {
                PraetorisClientPlugin.Log.LogInfo("Praetoris server news is not available: " + request.error);
                if (State != NewsState.Cached)
                {
                    State = NewsState.Unavailable;
                }
            }

            Changed?.Invoke();
        }

        private static bool TryLoad(string json, NewsState state)
        {
            if (string.IsNullOrWhiteSpace(json))
            {
                return false;
            }

            try
            {
                JObject root = JObject.Parse(json);
                List<NewsEntry> entries = (root["entries"] as JArray ?? new JArray())
                    .OfType<JObject>()
                    .Select(item => new NewsEntry
                    {
                        Date = (string?)item["date"] ?? "",
                        Title = (string?)item["title"] ?? "",
                        Summary = (string?)item["summary"] ?? "",
                        Text = (string?)item["text"] ?? ""
                    })
                    .Where(entry => entry.Summary.Length > 0 || entry.Title.Length > 0)
                    .ToList();
                Entries = entries;
                Tips = (root["tips"] as JArray ?? new JArray()).Select(item => (string?)item ?? "").Where(tip => tip.Length > 0).ToList();
                State = state;
                return true;
            }
            catch (Exception exception)
            {
                PraetorisClientPlugin.Log.LogWarning("Could not read the Praetoris server news file: " + exception.Message);
                return false;
            }
        }

        private static string ReadCache()
        {
            try
            {
                return File.Exists(CacheFile) ? File.ReadAllText(CacheFile) : "";
            }
            catch (IOException)
            {
                return "";
            }
        }

        private static void WriteCache(string json)
        {
            try
            {
                File.WriteAllText(CacheFile, json);
            }
            catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
            {
                PraetorisClientPlugin.Log.LogWarning("Could not save the Praetoris server news: " + exception.Message);
            }
        }
    }
}
