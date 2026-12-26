using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using UnityEngine;
using UnityStandardAssets.ImageEffects;

namespace PraetorisClient.MainMenu
{
    // A player build from a past season, rebuilt behind the main menu from the game's own prefabs, like the vanilla menu scene.
    // The start scene already loads the game's prefab bundle, so pieces, trees and the terrain material can be loaded by name.
    // Only the visual parts of each prefab stay: no ZNetView, no physics, no game logic.
    internal sealed class MenuScene : MonoBehaviour
    {
        internal sealed class Definition
        {
            internal string Name = "";
            internal string File = "";
            internal Vector3 Player;
            internal float PlayerYaw;
            internal Vector3 Camera;
            internal Vector3 CameraLook;
            internal Vector3 CharacterCamera;
            internal Vector3 CharacterLook;
        }

        // Spots are world positions in the season save. Heights are offsets from the ground under each spot.
        internal static readonly Definition[] Scenes =
        {
            new()
            {
                Name = "Ulf's base",
                File = "s8-ulf-base-1",
                // An open spot south of the main hall: the player faces the camera with the hall behind.
                Player = new Vector3(1241.5f, 0f, 9896f),
                PlayerYaw = 188f,
                Camera = new Vector3(1240f, 2.2f, 9886f),
                CameraLook = new Vector3(1242.5f, 4.5f, 9917f),
                CharacterCamera = new Vector3(1240.8f, 1.6f, 9891.5f),
                CharacterLook = new Vector3(1241.5f, 1.1f, 9896f),
            },
        };

        private const int ZoneRadius = 4;
        private const int ObjectsPerFrame = 400;

        private static readonly HashSet<Type> KeptTypes = new()
        {
            typeof(Transform), typeof(RectTransform), typeof(MeshFilter), typeof(MeshRenderer), typeof(SkinnedMeshRenderer),
            typeof(LODGroup), typeof(Light), typeof(ParticleSystem), typeof(ParticleSystemRenderer), typeof(Cloth),
            typeof(LightFlicker), typeof(LightLod),
        };

        private static readonly Dictionary<Type, Type[]> RequiredTypes = new();

        private readonly Dictionary<(string Name, bool Placed), GameObject?> _templates = new();
        private readonly List<TerrainComp> _terrainEdits = new();
        private FejdStartup _startup = null!;
        private Definition _definition = null!;
        private Transform _templateRoot = null!;
        private Transform _sceneRoot = null!;
        private Transform _cameraMain = null!;
        private Transform _cameraCharacter = null!;
        private Transform _previewPoint = null!;
        private Transform? _vanillaMain;
        private Transform? _vanillaCharacter;
        private Transform? _vanillaCredits;
        private Transform? _vanillaGame;
        private Transform? _vanillaSaves;
        private Transform? _vanillaPreview;
        private readonly Dictionary<string, string?> _snowPaths = new();
        private static readonly int SnowLevel = Shader.PropertyToID("_SnowLevel");
        private MenuSceneLight? _light;
        private DepthOfField? _depthOfField;
        private CameraEffects? _cameraEffects;
        private bool _vanillaDepthOfField;
        private bool _vanillaForceDof;

        internal static MenuScene? Current { get; private set; }
        internal bool Ready { get; private set; }
        internal string Name => _definition.Name;

        internal static Definition? Find(string name) => Scenes.FirstOrDefault(scene => scene.Name == name);

        internal static MenuScene Show(FejdStartup startup, Definition definition)
        {
            if (Current != null && Current._definition == definition)
            {
                return Current;
            }

            Hide();
            GameObject holder = new("PraetorisMenuScene " + definition.Name);
            MenuScene scene = holder.AddComponent<MenuScene>();
            scene._startup = startup;
            scene._definition = definition;
            Current = scene;
            scene.StartCoroutine(scene.Build());
            return scene;
        }

        // Puts the vanilla menu scene back. Only for a change of background: when the game leaves the start scene,
        // the main scene has already set up the world generator, so OnDestroy must not touch it.
        internal static void Hide()
        {
            if (Current == null)
            {
                return;
            }

            Current.RestoreVanilla();
            Destroy(Current.gameObject);
            Current = null;
        }

        // menuscene: prints the spots. menuscene player x y z yaw | camera x y z lookx looky lookz | character x y z lookx looky lookz
        // moves a spot. Heights are offsets above the ground. Used to choose the spots in Scenes.
        internal static void RegisterCommand()
        {
            _ = new Terminal.ConsoleCommand("menuscene", "Main menu scene: print or move the player and camera spots.", args =>
            {
                if (Current == null || !Current.Ready)
                {
                    args.Context.AddString("No main menu scene is shown.");
                    return;
                }

                float[] n = args.Args.Skip(2).Select(a => float.TryParse(a, System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out float v) ? v : float.NaN).ToArray();
                if (args.Length >= 6 && n.All(v => !float.IsNaN(v)))
                {
                    Vector3 position = new(n[0], n[1], n[2]);
                    Vector3 look = n.Length >= 6 ? new Vector3(n[3], n[4], n[5]) : Vector3.zero;
                    Current.SetSpot(args[1], position, look, n.Length >= 4 ? n[3] : 0f);
                }

                args.Context.AddString(Current.Describe());
            });
        }

        private IEnumerator Build()
        {
            float started = Time.realtimeSinceStartup;
            MenuSceneFile? file = MenuSceneFile.Load(_definition.File);
            if (file == null)
            {
                yield break;
            }

            _templateRoot = new GameObject("Templates").transform;
            _templateRoot.SetParent(transform, false);
            _templateRoot.gameObject.SetActive(false);
            _sceneRoot = new GameObject("Scene").transform;
            _sceneRoot.SetParent(transform, false);
            yield return null;

            // The terrain comes from the season's world seed plus the terrain edits saved in that world.
            WorldGenerator.Initialize(new World(file.Id, file.SeedName) { m_worldGenVersion = file.WorldGenVersion });
            AddTerrainEdits(file);
            yield return BuildTerrain(file);

            int placed = 0;
            int missing = 0;
            HashSet<string> missingNames = new();
            for (int i = 0; i < file.Objects.Count; i++)
            {
                MenuSceneFile.SceneObject item = file.Objects[i];
                string name = file.Prefabs[item.Prefab];
                bool placedItem = item.Ints != null && item.Ints.TryGetValue(ZDOVars.s_piece, out int piece) && piece != 0;
                GameObject? template = Template(name, placedItem);
                if (template == null)
                {
                    missing++;
                    missingNames.Add(name);
                    continue;
                }

                GameObject copy = Instantiate(template, item.Position, item.Rotation, _sceneRoot);
                copy.transform.localScale = Vector3.Scale(template.transform.localScale, item.Scale);
                ShowSnow(copy, name, item.Snow);
                placed++;
                if (i % ObjectsPerFrame == 0)
                {
                    yield return null;
                }
            }

            PlaceSpots();
            _light = MenuSceneLight.Apply(_startup.m_mainCamera.GetComponent<Camera>(), transform);
            Ready = true;
            PraetorisClientPlugin.Log.LogInfo($"Main menu scene {_definition.Name}: {placed} objects, {missing} left out " +
                $"({string.Join(", ", missingNames.OrderBy(n => n).Take(40))}), {Time.realtimeSinceStartup - started:0.0} s");
        }

        private void AddTerrainEdits(MenuSceneFile file)
        {
            // TerrainComp normally loads its edits from its ZDO. These copies stay inactive and only answer Heightmap's lookup.
            foreach (MenuSceneFile.TerrainEdit edit in file.Terrain)
            {
                GameObject holder = new("TerrainEdit");
                holder.SetActive(false);
                holder.transform.SetParent(transform, false);
                holder.transform.position = edit.Position;
                TerrainComp comp = holder.AddComponent<TerrainComp>();
                comp.m_width = 64;
                comp.m_size = 64f;
                comp.m_pitch = 65;
                int count = comp.m_pitch * comp.m_pitch;
                comp.m_modifiedHeight = new bool[count];
                comp.m_levelDelta = new float[count];
                comp.m_smoothDelta = new float[count];
                comp.m_modifiedPaint = new bool[count];
                comp.m_paintMask = new Color[count];
                foreach ((int index, float level, float smooth) in edit.Heights)
                {
                    comp.m_modifiedHeight[index] = true;
                    comp.m_levelDelta[index] = level;
                    comp.m_smoothDelta[index] = smooth;
                }

                foreach ((int index, Color color) in edit.Paint)
                {
                    comp.m_modifiedPaint[index] = true;
                    comp.m_paintMask[index] = color;
                }

                comp.m_initialized = true;
                TerrainComp.s_instances.Add(comp);
                _terrainEdits.Add(comp);
            }
        }

        private IEnumerator BuildTerrain(MenuSceneFile file)
        {
            Material? material = GamePrefabs.LoadMaterial("Heightmap_basematerial");
            if (material == null)
            {
                PraetorisClientPlugin.Log.LogWarning("Main menu scene: terrain material not found");
                yield break;
            }

            Vector2s centre = ZoneSystem.GetZone(file.Centre);
            for (int y = -ZoneRadius; y <= ZoneRadius; y++)
            {
                for (int x = -ZoneRadius; x <= ZoneRadius; x++)
                {
                    Vector2s zone = new(centre.x + x, centre.y + y);
                    GameObject holder = new($"Zone {zone.x},{zone.y}");
                    holder.SetActive(false);
                    holder.transform.SetParent(_sceneRoot, false);
                    holder.transform.position = ZoneSystem.GetZonePos(zone);
                    Heightmap heightmap = holder.AddComponent<Heightmap>();
                    heightmap.m_width = 64;
                    heightmap.m_scale = 1f;
                    heightmap.m_material = material;
                    holder.SetActive(true);
                }

                yield return null;
            }
        }

        private GameObject? Template(string name, bool placedItem)
        {
            if (_templates.TryGetValue((name, placedItem), out GameObject? template))
            {
                return template;
            }

            GameObject? prefab = name.StartsWith("_") ? null : GamePrefabs.Find(name);
            if (prefab == null || prefab.GetComponent<Character>() != null || prefab.GetComponent<LocationProxy>() != null)
            {
                return _templates[(name, placedItem)] = null;
            }

            // The same item can be loose or placed as decoration. Fish also carry ItemDrop while swimming.
            if (!placedItem && prefab.GetComponent<ItemDrop>() != null && prefab.GetComponent<Fish>() == null)
            {
                return _templates[(name, placedItem)] = null;
            }

            // Awake does not run under the inactive template root, so no game component starts before it is removed.
            template = Instantiate(prefab, _templateRoot, false);
            template.name = name;
            WearNTear? wear = template.GetComponent<WearNTear>();
            _snowPaths[name] = wear != null && wear.m_snow != null ? PathFrom(template.transform, wear.m_snow.transform) : null;
            ShowFinishedState(template);
            StripToVisuals(template);
            return _templates[(name, placedItem)] = template;
        }

        // Pieces show their undamaged look, and fires burn.
        private static void ShowFinishedState(GameObject copy)
        {
            foreach (WearNTear wear in copy.GetComponentsInChildren<WearNTear>(true))
            {
                SetActive(wear.m_worn, false);
                SetActive(wear.m_broken, false);
                SetActive(wear.m_wet, false);
                SetActive(wear.m_new, true);
                SetActive(wear.m_snow?.gameObject, false);
                SetActive(wear.m_snowWorn?.gameObject, false);
                SetActive(wear.m_snowBroken?.gameObject, false);
            }

            foreach (Fireplace fire in copy.GetComponentsInChildren<Fireplace>(true))
            {
                SetActive(fire.m_enabledObject, true);
                SetActive(fire.m_enabledObjectLow, false);
                SetActive(fire.m_enabledObjectHigh, true);
                SetActive(fire.m_emptyObject, false);
                SetActive(fire.m_halfObject, false);
                SetActive(fire.m_fullObject, true);
                SetActive(fire.m_playerBaseObject, false);
            }
        }

        // Snow on a piece, as saved in the season: WearNTear shows its snow mesh above 0.25 buildup and sets _SnowLevel.
        private void ShowSnow(GameObject copy, string name, float buildup)
        {
            if (buildup <= 0.25f || !_snowPaths.TryGetValue(name, out string? path) || path == null)
            {
                return;
            }

            Transform? snow = copy.transform.Find(path);
            if (snow == null)
            {
                return;
            }

            snow.gameObject.SetActive(true);
            MaterialPropertyBlock block = new();
            block.SetFloat(SnowLevel, Mathf.Clamp01(Utils.Remap(buildup, 0.25f, 1f, 0f, 1f)));
            foreach (Renderer renderer in copy.GetComponentsInChildren<Renderer>())
            {
                renderer.SetPropertyBlock(block);
            }
        }

        private static string PathFrom(Transform root, Transform child)
        {
            List<string> names = new();
            for (Transform? t = child; t != null && t != root; t = t.parent)
            {
                names.Insert(0, t.name);
            }

            return string.Join("/", names);
        }

        private static void SetActive(GameObject? target, bool active)
        {
            if (target != null)
            {
                target.SetActive(active);
            }
        }

        private static void StripToVisuals(GameObject copy)
        {
            List<Component> remove = copy.GetComponentsInChildren<Component>(true)
                .Where(component => component != null && !KeptTypes.Contains(component.GetType()))
                .ToList();
            // A component that another one requires goes after it, so Unity never refuses the removal.
            for (int pass = 0; pass < 8 && remove.Count > 0; pass++)
            {
                for (int i = remove.Count - 1; i >= 0; i--)
                {
                    Component component = remove[i];
                    if (component == null)
                    {
                        remove.RemoveAt(i);
                    }
                    else if (!IsRequired(component))
                    {
                        DestroyImmediate(component);
                        remove.RemoveAt(i);
                    }
                }
            }
        }

        private static bool IsRequired(Component component)
        {
            Type type = component.GetType();
            foreach (Component other in component.GetComponents<Component>())
            {
                if (other == null || other == component)
                {
                    continue;
                }

                foreach (Type required in Required(other.GetType()))
                {
                    if (required.IsAssignableFrom(type))
                    {
                        return true;
                    }
                }
            }

            return false;
        }

        private static Type[] Required(Type type)
        {
            if (!RequiredTypes.TryGetValue(type, out Type[]? required))
            {
                required = type.GetCustomAttributes<RequireComponent>(true)
                    .SelectMany(attribute => new[] { attribute.m_Type0, attribute.m_Type1, attribute.m_Type2 })
                    .Where(t => t != null)
                    .ToArray();
                RequiredTypes[type] = required;
            }

            return required;
        }

        private void PlaceSpots()
        {
            _previewPoint = Spot("Player", Ground(_definition.Player), Quaternion.Euler(0f, _definition.PlayerYaw, 0f));
            _cameraMain = LookSpot("Camera", _definition.Camera, _definition.CameraLook);
            _cameraCharacter = LookSpot("CharacterCamera", _definition.CharacterCamera, _definition.CharacterLook);

            _vanillaMain = _startup.m_cameraMarkerMain;
            _vanillaCharacter = _startup.m_cameraMarkerCharacter;
            _vanillaCredits = _startup.m_cameraMarkerCredits;
            _vanillaGame = _startup.m_cameraMarkerGame;
            _vanillaSaves = _startup.m_cameraMarkerSaves;
            _vanillaPreview = _startup.m_characterPreviewPoint;
            _startup.m_cameraMarkerMain = _cameraMain;
            _startup.m_cameraMarkerCredits = _cameraMain;
            _startup.m_cameraMarkerGame = _cameraMain;
            _startup.m_cameraMarkerSaves = _cameraMain;
            _startup.m_cameraMarkerCharacter = _cameraCharacter;
            _startup.m_characterPreviewPoint = _previewPoint;
            // The camera jumps to the scene instead of gliding there from the vanilla scene 10 km away.
            _startup.m_mainCamera.transform.SetPositionAndRotation(_cameraMain.position, _cameraMain.rotation);
            MovePlayer();
        }

        private void LateUpdate()
        {
            if (!Ready)
            {
                return;
            }

            _light?.Update();
            TurnOffDepthOfField();
        }

        // The menu camera's depth of field focuses on the vanilla menu's character spot (its focalTransform), about 10 km
        // from the scene and behind the camera, so it blurs the whole picture. The camera forces it on even when the
        // Depth of Field setting is off. The scene is shown without it. Set every frame, because a change of graphics
        // settings at the menu turns it on again.
        private void TurnOffDepthOfField()
        {
            if (_depthOfField == null)
            {
                _depthOfField = _startup.m_mainCamera.GetComponent<DepthOfField>();
                _cameraEffects = _startup.m_mainCamera.GetComponent<CameraEffects>();
                if (_depthOfField == null)
                {
                    return;
                }

                _vanillaDepthOfField = _depthOfField.enabled;
                if (_cameraEffects != null)
                {
                    _vanillaForceDof = _cameraEffects.m_forceDof;
                    _cameraEffects.m_forceDof = false;
                }
            }

            _depthOfField.enabled = false;
        }

        internal void MovePlayer()
        {
            if (_startup.m_playerInstance != null && _previewPoint != null)
            {
                _startup.m_playerInstance.transform.SetPositionAndRotation(_previewPoint.position, _previewPoint.rotation);
            }
        }

        // Console tuning: moves a spot to a world position; y is the offset above the ground.
        internal void SetSpot(string spot, Vector3 position, Vector3 look, float yaw)
        {
            switch (spot)
            {
                case "player":
                    _definition.Player = position;
                    _definition.PlayerYaw = yaw;
                    _previewPoint.SetPositionAndRotation(Ground(position), Quaternion.Euler(0f, yaw, 0f));
                    MovePlayer();
                    break;
                case "camera":
                    _definition.Camera = position;
                    _definition.CameraLook = look;
                    Aim(_cameraMain, position, look);
                    break;
                case "character":
                    _definition.CharacterCamera = position;
                    _definition.CharacterLook = look;
                    Aim(_cameraCharacter, position, look);
                    break;
            }
        }

        private Transform Spot(string name, Vector3 position, Quaternion rotation)
        {
            Transform spot = new GameObject(name).transform;
            spot.SetParent(transform, false);
            spot.SetPositionAndRotation(position, rotation);
            return spot;
        }

        private Transform LookSpot(string name, Vector3 position, Vector3 look)
        {
            Transform spot = Spot(name, Vector3.zero, Quaternion.identity);
            Aim(spot, position, look);
            return spot;
        }

        private static void Aim(Transform spot, Vector3 position, Vector3 look)
        {
            Vector3 from = Ground(position);
            Vector3 to = Ground(look);
            spot.SetPositionAndRotation(from, Quaternion.LookRotation(to - from));
        }

        private static Vector3 Ground(Vector3 spot)
        {
            float ground = Heightmap.GetHeight(new Vector3(spot.x, 0f, spot.z), out float height) ? height : 30f;
            return new Vector3(spot.x, ground + spot.y, spot.z);
        }

        internal string Describe() =>
            $"{_definition.Name}: player {Format(_definition.Player)} yaw {_definition.PlayerYaw:0}, " +
            $"camera {Format(_definition.Camera)} look {Format(_definition.CameraLook)}, " +
            $"character {Format(_definition.CharacterCamera)} look {Format(_definition.CharacterLook)}; " +
            $"ground under player {Ground(new Vector3(_definition.Player.x, 0f, _definition.Player.z)).y:0.0}, " +
            $"under camera {Ground(new Vector3(_definition.Camera.x, 0f, _definition.Camera.z)).y:0.0}; " +
            $"player shown at {(_startup.m_playerInstance != null ? Format(_startup.m_playerInstance.transform.position) : "none")}";

        private static string Format(Vector3 v) => $"{v.x:0.0} {v.y:0.0} {v.z:0.0}";

        private void RestoreVanilla()
        {
            if (_vanillaMain != null)
            {
                _startup.m_cameraMarkerMain = _vanillaMain;
                _startup.m_cameraMarkerCharacter = _vanillaCharacter;
                _startup.m_cameraMarkerCredits = _vanillaCredits;
                _startup.m_cameraMarkerGame = _vanillaGame;
                _startup.m_cameraMarkerSaves = _vanillaSaves;
                _startup.m_characterPreviewPoint = _vanillaPreview;
                if (_startup.m_playerInstance != null && _vanillaPreview != null)
                {
                    _startup.m_playerInstance.transform.SetPositionAndRotation(_vanillaPreview.position, _vanillaPreview.rotation);
                }
            }

            _light?.Restore();
            if (_depthOfField != null)
            {
                _depthOfField.enabled = _vanillaDepthOfField;
            }

            if (_cameraEffects != null)
            {
                _cameraEffects.m_forceDof = _vanillaForceDof;
            }

            WorldGenerator.Initialize(World.GetMenuWorld());
        }

        private void OnDestroy()
        {
            // TerrainComp keeps a static list that outlives the start scene.
            foreach (TerrainComp edit in _terrainEdits)
            {
                TerrainComp.s_instances.Remove(edit);
            }

            if (Current == this)
            {
                Current = null;
            }
        }
    }

    // Prefabs and materials in the asset bundles the game has loaded, by file name.
    internal static class GamePrefabs
    {
        private static Dictionary<string, (AssetBundle Bundle, string Path)>? _assets;

        internal static GameObject? Find(string name) => Load<GameObject>(name, ".prefab");

        internal static Material? LoadMaterial(string name) => Load<Material>(name, ".mat");

        private static T? Load<T>(string name, string extension) where T : UnityEngine.Object
        {
            Index();
            return _assets!.TryGetValue(name.ToLowerInvariant() + extension, out (AssetBundle Bundle, string Path) entry) && entry.Bundle != null
                ? entry.Bundle.LoadAsset<T>(entry.Path)
                : null;
        }

        private static void Index()
        {
            if (_assets != null && _assets.Values.All(entry => entry.Bundle != null))
            {
                return;
            }

            // The game's own bundles have hex names. They go first, so a mod asset with the same name does not replace a vanilla one.
            _assets = new Dictionary<string, (AssetBundle, string)>();
            foreach (AssetBundle bundle in AssetBundle.GetAllLoadedAssetBundles().OrderBy(b => IsGameBundle(b) ? 0 : 1))
            {
                if (bundle.isStreamedSceneAssetBundle)
                {
                    continue;
                }

                foreach (string path in bundle.GetAllAssetNames())
                {
                    if (path.EndsWith(".prefab") || path.EndsWith(".mat"))
                    {
                        // Some bundles list paths in their original case.
                        string key = Path.GetFileName(path).ToLowerInvariant();
                        if (!_assets.ContainsKey(key))
                        {
                            _assets[key] = (bundle, path);
                        }
                    }
                }
            }
        }

        private static bool IsGameBundle(AssetBundle bundle) => bundle.name.Length <= 8 && bundle.name.All(Uri.IsHexDigit);
    }
}
