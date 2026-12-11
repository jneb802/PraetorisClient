using System.Collections.Generic;
using System.IO;
using System.Reflection;
using UnityEngine;

namespace PraetorisClient.MainMenu
{
    // Main menu backgrounds: player builds rebuilt in 3D (MenuScene), season pictures that ship inside the DLL,
    // and "Valheim", the game's own 3D menu scene.
    internal static class MenuBackgrounds
    {
        internal const string Vanilla = "Valheim";
        internal const string Default = "Ulf's base";
        internal const string LoadingPicture = "loading-season-8";
        // Shown while a scene loads.
        internal const string ScenePicture = "Season 8";

        internal static readonly string[] Names = { "Ulf's base", "Season 8", "Season 7", "Season 6", "Season 5", Vanilla };

        private static readonly Dictionary<string, Texture2D?> Textures = new();

        internal static Texture2D? Load(string name)
        {
            if (name == Vanilla)
            {
                return null;
            }

            if (MenuScene.Find(name) != null)
            {
                name = ScenePicture;
            }

            string file = name.StartsWith("Season ") ? "season-" + name.Substring("Season ".Length) : name;
            if (Textures.TryGetValue(file, out Texture2D? cached) && cached != null)
            {
                return cached;
            }

            using Stream? stream = Assembly.GetExecutingAssembly().GetManifestResourceStream("PraetorisClient.MainMenu." + file + ".jpg");
            if (stream == null)
            {
                PraetorisClientPlugin.Log.LogWarning("Main menu picture not found: " + file);
                return Textures[file] = null;
            }

            using MemoryStream memory = new();
            stream.CopyTo(memory);
            Texture2D texture = new(2, 2, TextureFormat.RGB24, false) { name = "Praetoris " + file, wrapMode = TextureWrapMode.Clamp };
            ImageLoading.LoadImage(texture, memory.ToArray(), true);
            texture.hideFlags = HideFlags.DontUnloadUnusedAsset;
            return Textures[file] = texture;
        }

        internal static string Next(string current, int step)
        {
            int index = System.Array.IndexOf(Names, current);
            index = ((index < 0 ? 0 : index) + step + Names.Length) % Names.Length;
            return Names[index];
        }
    }
}
