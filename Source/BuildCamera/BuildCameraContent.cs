using BepInEx.Configuration;
using Jotunn.Configs;
using Jotunn.Entities;
using Jotunn;
using Jotunn.Managers;
using Jotunn.Utils;
using UnityEngine;
using UnityEngine.Rendering;

namespace PraetorisClient.BuildCameraFeature
{
    internal static partial class BuildCamera
    {
        internal const string PiecePrefab = "piece_praetoris_sightengine";
        internal const string PieceName = "Dvergr Sight-Engine";
        private const string BundleName = "praetoris_sightengine";
        internal static ConfigEntry<float> BaseRadius = null!;
        internal static ConfigEntry<float> RadiusPerCore = null!;
        internal static ConfigEntry<int> MaxFuel = null!;
        internal static ConfigEntry<float> SecondsPerEye = null!;
        internal static ConfigEntry<KeyboardShortcut> ToggleKey = null!;

        internal static void Initialize(ConfigFile config)
        {
            BaseRadius = Bind(config, "BaseRadius", 20f, "Radius of the Sight-Engine without Surtling cores, in meters. The build camera and its build targets stay inside the radius.", new AcceptableValueRange<float>(2f, 100f));
            RadiusPerCore = Bind(config, "RadiusPerCore", 10f, "Radius that each Surtling core in the Sight-Engine adds, in meters. The machine holds up to three cores.", new AcceptableValueRange<float>(0f, 100f));
            MaxFuel = Bind(config, "MaxFuel", 20, "Number of Greydwarf eyes the Sight-Engine holds.", new AcceptableValueRange<int>(1, 500));
            SecondsPerEye = Bind(config, "SecondsPerEye", 60f, "Seconds of build camera use that one Greydwarf eye gives to one player. The machine burns fuel only while a player uses the build camera.", new AcceptableValueRange<float>(1f, 3600f));
            ToggleKey = config.Bind("BuildCamera", "ToggleKey", new KeyboardShortcut(KeyCode.B), new ConfigDescription(
                "Local client hotkey to toggle the build camera. Hold a build tool inside the radius of a Sight-Engine that has fuel. The movement, jump, crouch and run controls (keyboard bindings or gamepad sticks) move the camera; the body stays in place.",
                null, new ConfigurationManagerAttributes { IsAdminOnly = false }));
            PrefabManager.OnVanillaPrefabsAvailable += RegisterContent;
            new Terminal.ConsoleCommand("buildcamera", "Toggle the build camera. Options: status | ring [seconds] | goto <x> <y> <z> | look <x> <y> <z>", args =>
            {
                string option = args.Length > 1 ? args[1] : "";
                if (option == "status") args.Context.AddString(Status());
                else if (option == "ring")
                {
                    // Show the radius ring of each loaded Sight-Engine.
                    float seconds = args.Length > 2 ? args.TryParameterFloat(2, 10f) : 10f;
                    foreach (SightEngine engine in SightEngine.Instances) engine.ShowRing(seconds);
                }
                else if (option == "goto" || option == "look")
                {
                    // Move or aim the active build camera without key input. The radius and collision limits still apply.
                    if (args.Length < 5) { args.Context.AddString("Usage: buildcamera " + option + " <x> <y> <z>"); return; }
                    Vector3 point = new Vector3(args.TryParameterFloat(2), args.TryParameterFloat(3), args.TryParameterFloat(4));
                    args.Context.AddString(option == "goto" ? MoveTo(point) : LookAt(point));
                }
                else if (_active) Stop("Build camera ended.");
                else if (Player.m_localPlayer && GameCamera.instance) Start(Player.m_localPlayer);
            });
        }

        private static ConfigEntry<T> Bind<T>(ConfigFile config, string key, T value, string description, AcceptableValueBase? range = null)
        {
            return config.Bind("BuildCamera", key, value, new ConfigDescription(description, range, new ConfigurationManagerAttributes { IsAdminOnly = true }));
        }

        internal static void Shutdown()
        {
            Stop(null);
            PrefabManager.OnVanillaPrefabsAvailable -= RegisterContent;
        }

        private static void RegisterContent()
        {
            PrefabManager.OnVanillaPrefabsAvailable -= RegisterContent;
            AssetBundle bundle = AssetUtils.LoadAssetBundleFromResources(BundleName, typeof(BuildCamera).Assembly);
            if (!bundle) { PraetorisClientPlugin.Log.LogError("Build camera: asset bundle " + BundleName + " is missing. The Sight-Engine is not registered."); return; }
            GameObject prefab = bundle.LoadAsset<GameObject>(PiecePrefab);
            bundle.Unload(false);
            if (!prefab) { PraetorisClientPlugin.Log.LogError("Build camera: prefab " + PiecePrefab + " is missing from the asset bundle."); return; }

            prefab.AddComponent<SightEngine>();
            Utils.FindChild(prefab.transform, "FuelInteract").gameObject.AddComponent<SightEngineFuel>();
            Utils.FindChild(prefab.transform, "CoreInteract").gameObject.AddComponent<SightEngineCores>();

            // Place, hit and destroy effects come from a vanilla black marble piece.
            GameObject? marble = PrefabManager.Instance.GetPrefab("blackmarble_1x1");
            if (marble)
            {
                prefab.GetComponent<Piece>().m_placeEffect = marble!.GetComponent<Piece>().m_placeEffect;
                WearNTear from = marble.GetComponent<WearNTear>();
                WearNTear to = prefab.GetComponent<WearNTear>();
                to.m_destroyedEffect = from.m_destroyedEffect;
                to.m_hitEffect = from.m_hitEffect;
                to.m_switchEffect = from.m_switchEffect;
            }

            // Replace the mock materials with the game's materials now, so the menu icon shows the real piece.
            prefab.FixReferences(true);
            Sprite? icon = SystemInfo.graphicsDeviceType == GraphicsDeviceType.Null
                ? null
                : RenderManager.Instance.Render(prefab, RenderManager.IsometricRotation);
            // A dedicated server cannot render. It uses a vanilla icon, which it never shows.
            if (!icon && marble) icon = marble!.GetComponent<Piece>().m_icon;

            CustomPiece piece = new CustomPiece(prefab, fixReference: false, new PieceConfig
            {
                Icon = icon,
                Name = PieceName,
                Description = "Burns Greydwarf eyes. Builders in its reach can send their sight out of the body to build. Surtling cores extend its reach.",
                PieceTable = PieceTables.Hammer,
                Category = PieceCategories.Crafting,
                CraftingStation = CraftingStations.BlackForge,
                Requirements = new[]
                {
                    new RequirementConfig("BlackMarble", 20, recover: true),
                    new RequirementConfig("Copper", 10, recover: true),
                    new RequirementConfig("YggdrasilWood", 10, recover: true),
                    new RequirementConfig("GreydwarfEye", 20, recover: true)
                }
            });
            PieceManager.Instance.AddPiece(piece);
        }
    }
}
