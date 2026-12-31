#nullable disable
using System;
using BepInEx.Bootstrap;
using BepInEx.Configuration;
using HarmonyLib;
using Jotunn.Managers;
using PraetorisClient;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace ValheimEncounters
{
    internal static class EncountersFeature
    {
        internal const string FortressGuid = "MidnightsFX.ValheimFortress";
        internal const string StandaloneGuid = "Leslie.ValheimEncounters";

        private static ConfigEntry<bool> enabled;

        internal static EncountersRunner Runner { get; private set; }

        internal static bool Initialize(ConfigFile config, GameObject host)
        {
            try
            {
                return Start(config, host);
            }
            catch (Exception ex)
            {
                PraetorisClientPlugin.Log.LogError("Encounter stones failed to start and are OFF; the rest of PraetorisClient is not affected: " + ex);
                Stop();
                return false;
            }
        }

        private static bool Start(ConfigFile config, GameObject host)
        {
            enabled = config.Bind("ValheimLeagueMechanics", "Enabled", false, new ConfigDescription(
                "Turns on the encounter stones (waves, arenas, payouts; needs Valheim Fortress). Needs a restart of the game or server. " +
                "Must be the same on the server and on every player: the server decides whether stones are placed, and a player with this off " +
                "cannot see or use them. Turning it off in a world you host yourself deletes the existing stones in the areas you visit.",
                null, new ConfigurationManagerAttributes { IsAdminOnly = true }));
            if (!enabled.Value)
            {
                PraetorisClientPlugin.Log.LogInfo("Encounter stones are off ([ValheimLeagueMechanics] Enabled = false).");
                return false;
            }

            if (Chainloader.PluginInfos.ContainsKey(StandaloneGuid))
            {
                PraetorisClientPlugin.Log.LogWarning("The standalone ValheimEncounters.dll is installed: PraetorisClient's own encounter stones are OFF. Remove ValheimEncounters.dll, they are part of PraetorisClient now.");
                return false;
            }

            Runner = host.AddComponent<EncountersRunner>();

            ClientConfig.Bind(config);
            EncounterDefinitions.LoadForPrefabs();
            EncounterDefinitions.Rpc = NetworkManager.Instance.AddRPC("VE_Encounters", EncounterDefinitions.OnServerReceive, EncounterDefinitions.OnClientReceive);
            SynchronizationManager.Instance.AddInitialSynchronization(EncounterDefinitions.Rpc, EncounterDefinitions.ClientPackage);

            PrefabManager.OnVanillaPrefabsAvailable += EncounterPrefab.Create;

            RewardDropsConfig.Rpc = NetworkManager.Instance.AddRPC("VE_RewardDrops", RewardDropsConfig.OnServerReceive, RewardDropsConfig.OnClientReceive);
            SynchronizationManager.Instance.AddInitialSynchronization(RewardDropsConfig.Rpc, RewardDropsConfig.Package);

            CommandManager.Instance.AddConsoleCommand(new SpawnStoneCommand());
            TestCommands.Register();
            TestHarness.Register();

            if (!ValheimFortress.API.IsAvailable)
            {
                PraetorisClientPlugin.Log.LogWarning("Valheim Fortress not found: encounter stones will be inert");
            }
            else if (!ValheimFortress.API.SupportsHandles)
            {
                PraetorisClientPlugin.Log.LogWarning("Valheim Fortress is older than 0.40.0 (no challenge handles): encounter stones will be inert");
            }

            SceneManager.sceneUnloaded += OnSceneUnloaded;
            return true;
        }

        private static void Stop()
        {
            PrefabManager.OnVanillaPrefabsAvailable -= EncounterPrefab.Create;
            SceneManager.sceneUnloaded -= OnSceneUnloaded;
            if (Runner != null) { UnityEngine.Object.Destroy(Runner); }
            Runner = null;
        }

        private static void OnSceneUnloaded(Scene scene)
        {
            PlacementScanner.Reset();
            StoneRegistry.Reset();
            ZoneCooldowns.Reset();
            CaveKeep.Reset();
            TestFlags.Reset();
        }

        internal static void WarnIfServerDiffers()
        {
            if (enabled == null || ZNet.instance == null || ZNet.instance.IsServer()) { return; }
            if (Chainloader.PluginInfos.ContainsKey(StandaloneGuid)) { return; }
            bool running = Runner != null;
            if (enabled.Value == running) { return; }
            PraetorisClientPlugin.Log.LogWarning(running
                ? "Encounter stones are on here but off on this server: there will be none."
                : "Encounter stones are on on this server but not running here: you cannot see or use them. Set [ValheimLeagueMechanics] Enabled = true in PraetorisClient's config and restart the game.");
        }

        [HarmonyPatch(typeof(Game), nameof(Game.Start))]
        private static class RegisterRpcs
        {
            [HarmonyPostfix]
            private static void Postfix()
            {
                if (ZRoutedRpc.instance == null) return;
                ZRoutedRpc.instance.Register<ZPackage>(EncounterArena.LiftRpc, EncounterArena.RPC_Lift);
                ZRoutedRpc.instance.Register<ZPackage>(EncounterArena.SinkSteadyRpc, EncounterArena.RPC_SinkSteady);
                ZRoutedRpc.instance.Register<ZPackage>(Effects.SoundRpc, Effects.RPC_Sound);
                ZRoutedRpc.instance.Register<ZPackage>(Effects.PlayerSoundRpc, Effects.RPC_PlayerSound);
                ZRoutedRpc.instance.Register<ZPackage>(Effects.VisualRpc, Effects.RPC_Visual);
                ZRoutedRpc.instance.Register<ZDOID, int>(RewardPayout.RollsResultRpc, RewardPayout.RPC_RollsResult);
            }
        }
    }

    internal class EncountersRunner : MonoBehaviour
    {
        private void PlacementTick() { PlacementScanner.Tick(); }
        private void RegistryTick() { StoneRegistry.Tick(); }
        private void CaveTick() { CaveReturn.Tick(); }
        private void CaveKeepTick() { CaveKeep.Tick(); }
        private void PayoutTick() { RewardPayout.Tick(); }

        private void Awake()
        {
            InvokeRepeating(nameof(PlacementTick), PlacementScanner.IntervalSeconds, PlacementScanner.IntervalSeconds);
            InvokeRepeating(nameof(RegistryTick), 10f, StoneRegistry.IntervalSeconds);
            InvokeRepeating(nameof(CaveTick), 5f, CaveReturn.IntervalSeconds);
            InvokeRepeating(nameof(CaveKeepTick), 5f, CaveKeep.IntervalSeconds);
            InvokeRepeating(nameof(PayoutTick), 5f, RewardPayout.IntervalSeconds);
        }
    }
}
