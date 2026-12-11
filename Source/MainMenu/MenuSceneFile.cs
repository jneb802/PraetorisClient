using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Reflection;
using System.Text;
using UnityEngine;

namespace PraetorisClient.MainMenu
{
    // One player build exported from a season save by Odin's menu_scene.py: objects, their int values and the terrain edits.
    // Format (gzip, little endian): "PMSC", version, id, seed name, world gen version, centre,
    // prefab names, objects (name index, position, euler rotation, scale, snow buildup, ints), terrain zones (position, height edits, paint edits).
    internal sealed class MenuSceneFile
    {
        private const int Version = 2;

        internal string Id = "";
        internal string SeedName = "";
        internal int WorldGenVersion;
        internal Vector3 Centre;
        internal string[] Prefabs = new string[0];
        internal readonly List<SceneObject> Objects = new();
        internal readonly List<TerrainEdit> Terrain = new();

        internal struct SceneObject
        {
            internal int Prefab;
            internal Vector3 Position;
            internal Quaternion Rotation;
            internal Vector3 Scale;
            internal float Snow;
            internal Dictionary<int, int>? Ints;
        }

        internal sealed class TerrainEdit
        {
            internal Vector3 Position;
            internal readonly List<(int Index, float Level, float Smooth)> Heights = new();
            internal readonly List<(int Index, Color Color)> Paint = new();
        }

        internal static MenuSceneFile? Load(string id)
        {
            using Stream? stream = Assembly.GetExecutingAssembly().GetManifestResourceStream("PraetorisClient.MainMenu." + id + ".scene");
            if (stream == null)
            {
                PraetorisClientPlugin.Log.LogWarning("Main menu scene not found: " + id);
                return null;
            }

            using GZipStream gzip = new(stream, CompressionMode.Decompress);
            using BinaryReader reader = new(gzip, Encoding.UTF8);
            if (Encoding.ASCII.GetString(reader.ReadBytes(4)) != "PMSC" || reader.ReadInt32() != Version)
            {
                PraetorisClientPlugin.Log.LogWarning("Main menu scene has an unknown format: " + id);
                return null;
            }

            MenuSceneFile file = new()
            {
                Id = reader.ReadString(),
                SeedName = reader.ReadString(),
                WorldGenVersion = reader.ReadInt32(),
                Centre = ReadVector(reader),
            };

            file.Prefabs = new string[reader.ReadInt32()];
            for (int i = 0; i < file.Prefabs.Length; i++)
            {
                file.Prefabs[i] = reader.ReadString();
            }

            int objects = reader.ReadInt32();
            for (int i = 0; i < objects; i++)
            {
                SceneObject item = new()
                {
                    Prefab = reader.ReadInt32(),
                    Position = ReadVector(reader),
                    Rotation = Quaternion.Euler(ReadVector(reader)),
                    Scale = ReadVector(reader),
                    Snow = reader.ReadSingle(),
                };
                int ints = reader.ReadInt32();
                if (ints > 0)
                {
                    item.Ints = new Dictionary<int, int>(ints);
                    for (int j = 0; j < ints; j++)
                    {
                        item.Ints[reader.ReadInt32()] = reader.ReadInt32();
                    }
                }

                file.Objects.Add(item);
            }

            int zones = reader.ReadInt32();
            for (int i = 0; i < zones; i++)
            {
                TerrainEdit edit = new() { Position = ReadVector(reader) };
                int heights = reader.ReadInt32();
                for (int j = 0; j < heights; j++)
                {
                    edit.Heights.Add((reader.ReadInt32(), reader.ReadSingle(), reader.ReadSingle()));
                }

                int paint = reader.ReadInt32();
                for (int j = 0; j < paint; j++)
                {
                    edit.Paint.Add((reader.ReadInt32(), new Color(reader.ReadSingle(), reader.ReadSingle(), reader.ReadSingle(), reader.ReadSingle())));
                }

                file.Terrain.Add(edit);
            }

            return file;
        }

        private static Vector3 ReadVector(BinaryReader reader) => new(reader.ReadSingle(), reader.ReadSingle(), reader.ReadSingle());
    }
}
