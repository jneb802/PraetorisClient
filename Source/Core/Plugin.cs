using BepInEx;
using BepInEx.Bootstrap;
using BepInEx.Configuration;
using BepInEx.Logging;
using EpicLoot.Config;
using EpicLootAPI;
using EpicLootLeslieAlphaTest.src;
using EpicLootLeslieAlphaTest.src.StatusEffects;
using EpicLootLeslieAlphaTest.src.StatusEffects.VFX;
using EpicLootLeslieAlphaTest.src.Utilities;
using HarmonyLib;
using Jotunn.Managers;
using Jotunn.Utils;
using PraetorisClient.CreatureOwnership;
using PraetorisClient.Maintenance;
using PraetorisClient.ServerChestFeature;
using PraetorisClient.SurtlingBoats;
using System;
using System.IO;
using System.Reflection;

namespace PraetorisClient
{
    [BepInPlugin(ModGUID, ModName, ModVersion)]
    [BepInDependency(Jotunn.Main.ModGuid)]
    [BepInDependency(EpicLootApiBridge.PluginGuid, BepInDependency.DependencyFlags.SoftDependency)]
    [BepInDependency("org.tristan.rcon", BepInDependency.DependencyFlags.SoftDependency)]
    [BepInDependency(PublicBasicPickables.ProtectiveWardsGuid, BepInDependency.DependencyFlags.SoftDependency)]
    [BepInDependency(ShippingPortDepartures.MwlGuid, BepInDependency.DependencyFlags.SoftDependency)]
    [BepInDependency(Tombstones.TombstoneAccess.GroupsGuid, BepInDependency.DependencyFlags.SoftDependency)]
    [BepInDependency(ValheimEncounters.EncountersFeature.FortressGuid, BepInDependency.DependencyFlags.SoftDependency)]
    [BepInDependency(ValheimEncounters.EncountersFeature.StandaloneGuid, BepInDependency.DependencyFlags.SoftDependency)]

    public class PraetorisClientPlugin : BaseUnityPlugin
    {
        private const string ModName = "PraetorisClient";
        private const string ModVersion = "0.1.135";
        private const string Author = "warpalicious";
        private const string ModGUID = Author + "." + ModName;
        private const string EpicLootGuid = "randyknapp.mods.epicloot";
        private const string LinkApiUrlEnv = "PRAETORISCLIENT_LINK_API_URL";
        private const string BotApiKeyEnv = "PRAETORISCLIENT_BOT_API_KEY";

        internal static string TraceModGuid => ModGUID;
        internal static string TraceModName => ModName;
        internal static string TraceModVersion => ModVersion;

        //Hello World

        private readonly Harmony _harmony = new(ModGUID);
        private DateTime _lastReloadTime;
        private FileSystemWatcher? _configWatcher;
        private const long ReloadDelayTicks = 10000000;


        public static PraetorisClientPlugin? Instance { get; private set; }
        public static readonly ManualLogSource Log = BepInEx.Logging.Logger.CreateLogSource(ModName);

        internal static ConfigEntry<string> LinkApiUrl = null!;
        internal static ConfigEntry<string> BotApiKey = null!;
        internal static ConfigEntry<string> LinkCommand = null!;
        internal static ConfigEntry<int> MetricMaxBatchRows = null!;
        internal static ConfigEntry<float> MetricBatchIntervalSeconds = null!;
        internal static ConfigEntry<bool> NetworkMetricHttpUploadPreferred = null!;
        internal static ConfigEntry<bool> SuppressEnvironmentDamageText = null!;
        internal static ConfigEntry<bool> SuppressBossSpawnMessages = null!;
        internal static ConfigEntry<float> BountyReturnHours = null!;
        internal static ConfigEntry<bool> FrameMetricsEnabled = null!;
        internal static ConfigEntry<float> FrameMetricsSummaryIntervalSeconds = null!;
        internal static ConfigEntry<float> FrameMetricsLongFrameThresholdMs = null!;
        internal static ConfigEntry<bool> FrameMetricsLogLongFrames = null!;
        internal static ConfigEntry<bool> SocketMetricsEnabled = null!;
        internal static ConfigEntry<float> SocketMetricsSampleIntervalSeconds = null!;
        internal static ConfigEntry<int> SocketMetricsSendQueueBudgetBytes = null!;
        internal static ConfigEntry<bool> RpcProbeEnabled = null!;
        internal static ConfigEntry<float> RpcProbeIntervalSeconds = null!;
        internal static ConfigEntry<int> RpcProbePayloadBytes = null!;
        internal static ConfigEntry<float> RpcProbeTimeoutSeconds = null!;
        internal static ConfigEntry<bool> MeasurementDisableNetworkMetrics = null!;
        internal static ConfigEntry<bool> MeasurementDisableNetworkMetricHttpUpload = null!;
        internal static ConfigEntry<bool> DisableBoatWaterImpactDamage = null!;
        internal static ConfigEntry<bool> TombstoneOwnerAccessEnabled = null!;
        internal static ConfigEntry<bool> TombstoneAdminAccessEnabled = null!;
        internal static ConfigEntry<bool> TombstoneGroupAccessEnabled = null!;
        internal static ConfigEntry<bool> AllowGroupTombstoneAccess = null!;
        internal static ConfigEntry<bool> ShowAlternateBiomeName = null!;
        internal static ConfigEntry<Map.IslandNamePosition> IslandNamePosition = null!;
        internal static ConfigEntry<bool> SpawnTempleTrophiesEnabled = null!;
        internal static ConfigEntry<bool> SerpentSpawnExclusionEnabled = null!;
        internal static ConfigEntry<float> SerpentSpawnExclusionRadius = null!;
        internal static ConfigEntry<SerpentSpawnExclusion.Center> SerpentSpawnExclusionCenter = null!;
        internal static ConfigEntry<bool> SpawnIslandWardsEnabled = null!;
        internal static ConfigEntry<string> SpawnIslandWardBoundary = null!;
        internal static ConfigEntry<bool> SurtlingBoatsEnabled = null!;
        internal static ConfigEntry<string> SurtlingBoatFuelItemPrefab = null!;
        internal static ConfigEntry<float> SurtlingBoatSecondsPerFuelItem = null!;
        internal static ConfigEntry<bool> SurtlingBoatFreeFuel = null!;
        internal static ConfigEntry<float> SurtlingBoatBackBoost = null!;
        internal static ConfigEntry<float> SurtlingBoatSlowBoost = null!;
        internal static ConfigEntry<float> SurtlingBoatHalfBoost = null!;
        internal static ConfigEntry<float> SurtlingBoatFullBoost = null!;
        internal static ConfigEntry<string> SurtlingBoatMoltenFuelItemPrefab = null!;
        internal static ConfigEntry<float> SurtlingBoatMoltenSecondsPerFuelItem = null!;
        internal static ConfigEntry<float> SurtlingBoatMoltenBackBoost = null!;
        internal static ConfigEntry<float> SurtlingBoatMoltenSlowBoost = null!;
        internal static ConfigEntry<float> SurtlingBoatMoltenHalfBoost = null!;
        internal static ConfigEntry<float> SurtlingBoatMoltenFullBoost = null!;
        internal static ConfigEntry<KeyboardShortcut> SurtlingBoatToggleKey = null!;
        internal static ConfigEntry<float> CreatureOwnerWardRadius = null!;
        internal static ConfigEntry<float> CreatureOwnerWardUpdateIntervalSeconds = null!;
        internal static ConfigEntry<bool> DebugCreatureOwnerWard = null!;
        internal static ConfigEntry<string> NetworkWardAllowedSteamIds = null!;
        internal static ConfigEntry<string> EndgameBetaAllowedSteamIds = null!;
        internal static ConfigEntry<bool> EndgameBetaEnabled = null!;
        internal static ConfigEntry<bool> DebugServerChest = null!;
        internal static ConfigEntry<string> FreeDeparturePortGuid = null!;
        internal static ConfigEntry<bool> BlockPeerServerSyncConfigSync = null!;
        internal static ConfigEntry<bool> ProtectCraftyBoxesWardChests = null!;
        internal static ConfigEntry<int> GuardStonePlayerBuildLimit = null!;
        internal static ConfigEntry<string> MaintenanceEndUtc = null!;
        internal static ConfigEntry<bool> MaintenanceDailyWindowEnabled = null!;
        internal static ConfigEntry<string> MaintenanceDailyWindowStartUtc = null!;
        internal static ConfigEntry<int> MaintenanceDailyWindowDurationMinutes = null!;
        internal static ConfigEntry<string> MaintenanceDailyWindowSuppressedUntilUtc = null!;

        internal static string GetLinkApiUrl()
        {
            string envValue = Environment.GetEnvironmentVariable(LinkApiUrlEnv);
            return string.IsNullOrWhiteSpace(envValue) ? LinkApiUrl.Value : envValue.Trim();
        }

        internal static string GetBotApiKey()
        {
            string envValue = Environment.GetEnvironmentVariable(BotApiKeyEnv);
            return string.IsNullOrWhiteSpace(envValue) ? BotApiKey.Value : envValue.Trim();
        }

        public void Awake()
        {
            bool epicLootLoaded = Chainloader.PluginInfos.ContainsKey(EpicLootGuid);
            if (epicLootLoaded)
            {
                InitializeEpicLoot();
            }
            else
            {
                Log.LogInfo("Epic Loot is not loaded. Epic Loot integration is disabled.");
            }

            Instance = this;
            BindConfig();
            bool encountersOn = ValheimEncounters.EncountersFeature.Initialize(Config, gameObject);
            BuildCameraFeature.BuildCamera.Initialize(Config);
            MainMenu.MainMenuSettings.Bind(Config);
            MainMenu.MenuScene.RegisterCommand();
            BodyBounties.BountyFeature.Initialize();
            EndgameBetaAccess.Initialize();
            PrefabManager.OnPrefabsRegistered += BossSpawnMessageSuppression.Refresh;
            SynchronizationManager.OnConfigurationSynchronized += OnConfigurationSynchronized;
            PraetorisMagicEffects.Register();
            if (epicLootLoaded)
            {
                EpicLootFeature.PraetorisShardstones.Initialize();
            }
            CreatureOwnerWardPiece.Initialize();
            PrefabManager.OnVanillaPrefabsAvailable += FreeBuildWard.Register;
            FreeBuildFlight.Register();
            FreeBuildBuilders.RegisterCommand();
            CreatureOwnerWardCommand.Register();
            NetworkWardFeature.NetworkWardPiece.Initialize();
            ServerChestPiece.Initialize();
            ServerChestCommand.Register();
            MaintenanceCommand.Register();
            GuardStoneFeature.SpawnIslandWards.Register();
            ServerGuideFeature.ServerGuide.Initialize();
            if (Chainloader.PluginInfos.ContainsKey(ServerChestRconCommand.ValheimRconGuid))
            {
                ServerChestRconCommand.Register();
                MaintenanceRconCommand.Register();
            }

            CleanseMeadFeature.Initialize();
            SiegePortalTestCommand.Register();
            Pyre.PyreBurn.Register();
            FrameTimeMonitor.Initialize();
            RpcTraceTelemetry.Initialize();
            ApplyHarmonyPatches(epicLootLoaded, encountersOn);
            CraftyBoxesWardGuard.TryApply(_harmony);
            PublicBasicPickables.TryApply(_harmony);
            ShippingPortDepartures.Initialize(_harmony);
            ShippingPortRestoration.Initialize();
            ProtectedLocationNoBuild.ApplyToLoadedLocations();
            SocketMetricPatches.ApplyManualPatches(_harmony);
            SetupWatcher();
            Log.LogInfo("PraetorisClient initialization completed.");
        }

        private static void InitializeEpicLoot()
        {
            DisableEpicLootConfigurationChoice();
            PrefabManager.OnPrefabsRegistered += () => { if (HumanoidFactory.playerAncestor != null) return; HumanoidFactory.Create(); };
            PrefabManager.OnPrefabsRegistered += InfusionVFX.Init;
            MagicEffects.Init();
            SERegistry.RegisterStatusEffects();
            EpicLootAPI.EpicLoot.RegisterAll();
        }

        private static void DisableEpicLootConfigurationChoice()
        {
            if (ELConfig.WelcomeWizardMode == null || ELConfig.WelcomeWizardMode.Value == Common.FirstRunMode.Never)
            {
                return;
            }

            ELConfig.WelcomeWizardMode.Value = Common.FirstRunMode.Never;
            Log.LogInfo("Disabled the Epic Loot configuration choice window on the main menu.");
        }

        private void ApplyHarmonyPatches(bool epicLootLoaded, bool encountersOn)
        {
            foreach (Type type in AccessTools.GetTypesFromAssembly(Assembly.GetExecutingAssembly()))
            {
                string typeNamespace = type.Namespace ?? "";
                if (!epicLootLoaded &&
                    (typeNamespace.StartsWith("EpicLootLeslieAlphaTest", StringComparison.Ordinal) ||
                     typeNamespace.StartsWith("PraetorisClient.EpicLootFeature", StringComparison.Ordinal)))
                {
                    continue;
                }
                if (!encountersOn && typeNamespace == nameof(ValheimEncounters)) continue;

                if (typeNamespace == nameof(ValheimEncounters))
                {
                    try { _harmony.CreateClassProcessor(type).Patch(); }
                    catch (Exception ex) { Log.LogError($"Encounter stones: patch {type.FullName} failed and is skipped: {ex}"); }
                    continue;
                }

                _harmony.CreateClassProcessor(type).Patch();
            }
        }

        private void FixedUpdate() => FreeBuildFlight.CheckBoundary();

        private void Update()
        {
            BuildCameraFeature.BuildCamera.Update();
            GuardStoneFeature.SpawnIslandWards.Update();
            MaintenanceMode.UpdateScheduledWindow();

            if (Game.instance == null)
                RpcTraceTelemetry.BackgroundUpdate();

            SurtlingBoatFeature.Update();
            FreeBuildBuilders.Update();
            ServerChestPlacement.Update();
            ServerGuideFeature.ServerGuide.Update();
        }

        private void OnGUI() => BuildCameraFeature.BuildCamera.DrawStatus();

        private void OnDestroy()
        {
            BuildCameraFeature.BuildCamera.Shutdown();
            FreeBuildFlight.Stop();
            GuardStoneFeature.GuardStoneMapPins.Clear();
            GuardStoneFeature.SpawnIslandWards.ClearSurvey();
            PrefabManager.OnPrefabsRegistered -= BossSpawnMessageSuppression.Refresh;
            SynchronizationManager.OnConfigurationSynchronized -= OnConfigurationSynchronized;
            CleanseMeadFeature.Shutdown();
            CreatureOwnerWardPiece.Shutdown();
            PrefabManager.OnVanillaPrefabsAvailable -= FreeBuildWard.Register;
            NetworkWardFeature.NetworkWardPiece.Shutdown();
            WardBuildIcon.Shutdown();
            ServerChestPiece.Shutdown();
            SurtlingBoatFeature.Shutdown();
            ServerGuideFeature.GuideImages.Clear();

            try
            {
                _configWatcher?.Dispose();
                _configWatcher = null;
            }
            catch (Exception ex)
            {
                Log.LogWarning("Failed to dispose configuration watcher: " + ex.Message);
            }

            try
            {
                RpcTraceTelemetry.Shutdown();
                FrameTimeMonitor.Shutdown();
            }
            catch (Exception ex)
            {
                Log.LogWarning("Failed to shut down telemetry: " + ex.Message);
            }

            try
            {
                Config.Save();
            }
            catch (Exception ex)
            {
                Log.LogWarning("Failed to save configuration during shutdown: " + ex.Message);
            }

            try
            {
                _harmony.UnpatchSelf();
            }
            catch (Exception ex)
            {
                Log.LogWarning("Failed to unpatch PraetorisClient during shutdown: " + ex.Message);
            }

            if (Instance == this)
            {
                Instance = null;
            }
        }

        private void BindConfig()
        {
            SerpentSpawnExclusionEnabled = Config.Bind("SerpentSpawnExclusion", "Enabled", true,
                SyncedDescription("Blocks normal Serpent world spawns inside the exclusion radius. Does not remove existing creatures or block direct console spawns. All spawning peers must have this mod installed."));
            SerpentSpawnExclusionRadius = Config.Bind("SerpentSpawnExclusion", "Radius", 500f,
                new ConfigDescription("Horizontal exclusion radius in meters. Zero disables the exclusion. Spawns exactly on the boundary are allowed.",
                    new AcceptableValueRange<float>(0f, 20000f), new ConfigurationManagerAttributes { IsAdminOnly = true }));
            SerpentSpawnExclusionCenter = Config.Bind("SerpentSpawnExclusion", "Center", SerpentSpawnExclusion.Center.StartingStones,
                SyncedDescription("StartingStones uses the StartTemple location; WorldCenter uses coordinates 0,0. If the starting stones are not yet known, serpent world spawns wait until their position is available."));
            FreeDeparturePortGuid = Config.Bind("ShippingPorts", "FreeDeparturePortGuid", "",
                SyncedDescription("MWL PortGUID with free teleport departures. Empty disables the feature. Trips to this port still use the normal price. Use shippingport_free set while its port panel is open, or shippingport_free clear."));
            SpawnIslandWardsEnabled = Config.Bind("SpawnIslandWards", "Enabled", false,
                SyncedDescription("Blocks new vanilla wards inside the saved spawn island boundary. Disable to allow placement without deleting the boundary. Changes apply without a restart."));
            SpawnIslandWardBoundary = Config.Bind("SpawnIslandWards", "Boundary", "",
                SyncedDescription("Saved world-specific spawn island boundary. Generate and review once per season with spawnisland_generate, then activate with spawnisland_activate. Empty disables this rule. Do not edit the encoded value. An invalid value or a different world blocks all new wards until corrected."));
            SpawnTempleTrophiesEnabled = Config.Bind("SpawnTempleTrophies", "Enabled", false,
                SyncedDescription("Prevents trophy placement on the original spawn temple boss stones and sacrificial blood placement on its StartPlatform. Disable to allow normal placement. Changes apply without a restart. Existing offerings are preserved. Reset stones and buildable boss stones and platforms remain usable."));
            NetworkWardAllowedSteamIds = Config.Bind("NetworkWard", "AllowedSteamIds", "",
                "Server-only whitelist for Network Ward access. Comma-separated SteamID64 values (Steam_ prefix also accepted). Empty denies everyone, including admins. Client settings cannot grant access. Requires authenticated Steam connections.");
            EndgameBetaEnabled = Config.Bind("EndgameBeta", "Enabled", true,
                SyncedDescription("Restricts entry to MWL_MapRoom1 to the server beta list. Disable to restore normal gateway entry. Changes apply to connected clients without a restart."));
            EndgameBetaAllowedSteamIds = Config.Bind("EndgameBeta", "AllowedSteamIds", "",
                "Server-only list for entry to MWL_MapRoom1. Comma-separated SteamID64 values (Steam_ prefix also accepted). Empty denies everyone, including admins. Changes apply on the next entry. Client settings cannot grant access. Requires authenticated Steam connections.");
            LinkApiUrl = Config.Bind("BotApi", "LinkApiUrl", "", "Compatible bot Valheim link endpoint. Prefer the PRAETORISCLIENT_LINK_API_URL environment variable on dedicated servers.");
            BotApiKey = Config.Bind("BotApi", "ApiKey", "", "API key sent to the bot in the X-API-Key header. Prefer the PRAETORISCLIENT_BOT_API_KEY environment variable on dedicated servers.");
            LinkCommand = Config.Bind("Linking", "LinkCommand", "!link", "In-game chat command consumed before it is sent as chat.");
            MetricMaxBatchRows = Config.Bind("NetworkMetrics", "MaxBatchRows", 250, SyncedDescription("Maximum probe/socket metric rows to write to one local gzip file before rotating it."));
            MetricBatchIntervalSeconds = Config.Bind("NetworkMetrics", "BatchIntervalSeconds", 10f, SyncedDescription("Maximum seconds to keep a local probe/socket metric gzip file open before rotating it."));
            NetworkMetricHttpUploadPreferred = Config.Bind("NetworkMetrics", "HttpUploadPreferred", true, SyncedDescription("Uses ValheimTracer-issued HTTP upload tokens to deliver probe/socket metric batches when the server supports it."));
            SuppressEnvironmentDamageText = Config.Bind("Network", "SuppressEnvironmentDamageText", true, "Suppresses low-value environment damage text from AoE damage to pieces and non-player vegetation damage while preserving character combat damage text.");
            SuppressBossSpawnMessages = Config.Bind("BossMessages", "SuppressBossSpawnMessages", true,
                new ConfigDescription("Hides boss spawn and awakening center-screen messages, including Eikthyr and the Elder. The server controls this setting for connected clients. Boss death messages, offering feedback, and ordinary raid messages remain visible. Disable on the server to restore normal messages. Changes apply without a restart.", null,
                    new ConfigurationManagerAttributes { IsAdminOnly = true, CustomDrawer = BossSpawnMessageConfig.Draw }));
            BountyReturnHours = Config.Bind("BodyBounties", "ReturnAfterHours", 24f,
                new ConfigDescription("Server-only. Hours of world time after pickup before an undelivered body retrieval bounty returns to its owner. Valheim world time runs only while at least one player is online. The owner then reclaims the items and the reserved Coins at a bounty NPC, and the retriever's parcel is void. Applies to parcels picked up after a change.",
                    new AcceptableValueRange<float>(0.01f, 720f)));
            FrameMetricsEnabled = Config.Bind("FrameMetrics", "Enabled", true, "Writes client frame-time summaries to BepInEx/logs/PraetorisClient/FrameMetrics.");
            FrameMetricsSummaryIntervalSeconds = Config.Bind("FrameMetrics", "SummaryIntervalSeconds", 30f, "Seconds per frame metrics summary window.");
            FrameMetricsLongFrameThresholdMs = Config.Bind("FrameMetrics", "LongFrameThresholdMs", 150f, "Frame duration counted as a long frame.");
            FrameMetricsLogLongFrames = Config.Bind("FrameMetrics", "LogLongFrames", true, "Writes individual long-frame rows to CSV.");
            SocketMetricsEnabled = Config.Bind("SocketMetrics", "Enabled", true, SyncedDescription("Writes client socket queue and connection-quality metric samples to local metric files."));
            SocketMetricsSampleIntervalSeconds = Config.Bind("SocketMetrics", "SampleIntervalSeconds", 5f, "Seconds per client socket metrics sample window.");
            SocketMetricsSendQueueBudgetBytes = Config.Bind("SocketMetrics", "SendQueueBudgetBytes", 0, SyncedDescription("Socket send queue budget in bytes for skip/headroom metrics. Set to 0 to auto-detect VBNetTweaks ZDOQueueLimit, falling back to Valheim's vanilla 10240 bytes."));
            RpcProbeEnabled = Config.Bind("RpcProbe", "Enabled", true, SyncedDescription("Enables active client-to-server-to-client RPC latency probes."));
            RpcProbeIntervalSeconds = Config.Bind("RpcProbe", "IntervalSeconds", 2f, "Seconds between active RPC probe requests from this client.");
            RpcProbePayloadBytes = Config.Bind("RpcProbe", "PayloadBytes", 128, "Synthetic payload bytes included in each active RPC probe.");
            RpcProbeTimeoutSeconds = Config.Bind("RpcProbe", "TimeoutSeconds", 10f, "Seconds before a pending active RPC probe is recorded as timed out.");
            MeasurementDisableNetworkMetrics = Config.Bind("Measurement", "DisableNetworkMetrics", false, "Local measurement override. When true, disables PraetorisClient RPC probe and socket metric capture even if synced config enables it.");
            MeasurementDisableNetworkMetricHttpUpload = Config.Bind("Measurement", "DisableNetworkMetricHttpUpload", false, "Local measurement override. When true, keeps network metrics on disk and does not upload them over HTTP.");
            DisableBoatWaterImpactDamage = Config.Bind("Ships", "DisableBoatWaterImpactDamage", true, SyncedDescription("Prevents boats from losing health when Valheim's water-force impact handling applies boat impact damage. Other boat damage sources still apply normally."));
            ShowAlternateBiomeName = Config.Bind("Minimap", "ShowAlternateBiomeName", true, "Append active alternate biome names to the biome label beside the small minimap. This is a local display setting.");
            IslandNamePosition = Config.Bind("Minimap", "IslandNamePosition", Map.IslandNamePosition.UnderBiomeName, "Where the name of the island you stand on is shown around the small minimap. Off hides it. Nothing is shown at sea. This is a local display setting.");
            TombstoneOwnerAccessEnabled = Config.Bind("Tombstones", "OwnerAccessOnly", true, SyncedDescription("Restricts tombstone access to its creator and enabled exceptions. Install PraetorisClient on the server and all clients. Remove the old Expand World Prefabs tombstone restriction script when enabling this feature."));
            TombstoneAdminAccessEnabled = Config.Bind("Tombstones", "AdminAccess", true, SyncedDescription("Allows authenticated server administrators to access any tombstone."));
            TombstoneGroupAccessEnabled = Config.Bind("Tombstones", "GroupAccess", true, SyncedDescription("Allows group access when the tombstone creator enables AllowGroupTombstoneAccess. Checks current Smoothbrain Groups membership when a player accesses a tombstone. Both players must be connected and confirm membership."));
            AllowGroupTombstoneAccess = Config.Bind("Tombstones", "AllowGroupTombstoneAccess", false, "Allows members of your current Smoothbrain Groups group to access your tombstones when the server permits group access. This is your local opt-in setting; it defaults to disabled. Both players must be connected. Changes apply on the next tombstone interaction.");
            SurtlingBoatsEnabled = Config.Bind("SurtlingBoats", "Enabled", true, SyncedDescription("Allows a ship driver to use fuel from the ship inventory for an extra motor force."));
            SurtlingBoatFuelItemPrefab = Config.Bind("SurtlingBoats", "FuelItemPrefab", "SurtlingCore", SyncedDescription("Prefab name of the item consumed from the ship inventory."));
            SurtlingBoatSecondsPerFuelItem = Config.Bind("SurtlingBoats", "SecondsPerFuelItem", 300f, SyncedDescription("Seconds of active motor force supplied by one fuel item."));
            SurtlingBoatFreeFuel = Config.Bind("SurtlingBoats", "FreeFuel", false, SyncedDescription("Supplies motor force without consuming an item from the ship inventory."));
            SurtlingBoatBackBoost = Config.Bind("SurtlingBoats", "BackBoost", 1.5f, SyncedDescription("Extra motor force while the ship moves backward."));
            SurtlingBoatSlowBoost = Config.Bind("SurtlingBoats", "SlowBoost", 1.02f, SyncedDescription("Extra motor force at rowing speed."));
            SurtlingBoatHalfBoost = Config.Bind("SurtlingBoats", "HalfBoost", 1.2f, SyncedDescription("Extra motor force at half sail."));
            SurtlingBoatFullBoost = Config.Bind("SurtlingBoats", "FullBoost", 1.5f, SyncedDescription("Extra motor force at full sail."));
            SurtlingBoatMoltenFuelItemPrefab = Config.Bind("SurtlingBoats", "MoltenFuelItemPrefab", "MoltenCore", SyncedDescription("Prefab name of the preferred fuel item consumed from the ship inventory when refueling."));
            SurtlingBoatMoltenSecondsPerFuelItem = Config.Bind("SurtlingBoats", "MoltenSecondsPerFuelItem", 300f, SyncedDescription("Seconds of active motor force supplied by one Molten Core fuel item."));
            SurtlingBoatMoltenBackBoost = Config.Bind("SurtlingBoats", "MoltenBackBoost", 2f, SyncedDescription("Extra motor force while reversing with Molten Core fuel."));
            SurtlingBoatMoltenSlowBoost = Config.Bind("SurtlingBoats", "MoltenSlowBoost", 1.02f, SyncedDescription("Extra motor force while rowing with Molten Core fuel."));
            SurtlingBoatMoltenHalfBoost = Config.Bind("SurtlingBoats", "MoltenHalfBoost", 1.4f, SyncedDescription("Extra motor force at half sail with Molten Core fuel."));
            SurtlingBoatMoltenFullBoost = Config.Bind("SurtlingBoats", "MoltenFullBoost", 2f, SyncedDescription("Extra motor force at full sail with Molten Core fuel."));
            SurtlingBoatToggleKey = Config.Bind("SurtlingBoats", "ToggleKey", new KeyboardShortcut(UnityEngine.KeyCode.LeftShift), "Local key used by the current ship driver to enable or disable the motor.");
            BlockPeerServerSyncConfigSync = Config.Bind("ServerSyncProtection", "BlockPeerServerSyncConfigSync", true, SyncedDescription("Blocks outgoing ServerSync config packets so Praetoris clients do not publish client-to-client config changes."));
            ProtectCraftyBoxesWardChests = Config.Bind("Compatibility", "ProtectCraftyBoxesWardChests", true, SyncedDescription("Prevents AzuCraftyBoxes from reading or removing items from Protective Wards chests when the local player does not have ward access."));
            GuardStonePlayerBuildLimit = Config.Bind("GuardStone", "PlayerBuildLimit", 5,
                SyncedIntDescription("Maximum number of vanilla guard_stone pieces that one player can own in the world.", 0, 1000));
            CreatureOwnerWardRadius = Config.Bind("CreatureOwnerWard", "Radius", 40f, SyncedDescription("Meters around an active Creature Owner Ward where monster ZDO ownership is assigned to the configured connected player."));
            CreatureOwnerWardUpdateIntervalSeconds = Config.Bind("CreatureOwnerWard", "UpdateIntervalSeconds", 2f, SyncedDescription("Seconds between active Creature Owner Ward reassignment checks."));
            DebugCreatureOwnerWard = Config.Bind("CreatureOwnerWard", "Debug", false, SyncedDescription("When true, logs Creature Owner Ward owner resolution and creature ownership changes."));
            DebugServerChest = Config.Bind("ServerChest", "Debug", false, SyncedDescription("When true, logs ServerChest registration, delivery, command, and ZDO save details."));
            MaintenanceEndUtc = Config.Bind("Maintenance", "EndUtc", "", "Server-local maintenance end time in UTC. Use maintenance_start and maintenance_end instead of editing this value while the server runs.");
            MaintenanceDailyWindowEnabled = Config.Bind("Maintenance", "DailyWindowEnabled", false, "When true, the server enters maintenance during the configured daily UTC time window.");
            MaintenanceDailyWindowStartUtc = Config.Bind("Maintenance", "DailyWindowStartUtc", "08:00", "Daily maintenance start time in 24-hour HH:mm UTC format.");
            MaintenanceDailyWindowDurationMinutes = Config.Bind("Maintenance", "DailyWindowDurationMinutes", 5, "Daily maintenance duration in minutes. Valid values are 1 through 1440.");
            MaintenanceDailyWindowSuppressedUntilUtc = Config.Bind("Maintenance", "DailyWindowSuppressedUntilUtc", "", "Internal UTC end time used when maintenance_end ends the current daily window early.");
        }

        private static ConfigDescription SyncedDescription(string description)
        {
            ConfigurationManagerAttributes adminOnly = new()
            {
                IsAdminOnly = true
            };

            return new ConfigDescription(description, null, adminOnly);
        }

        private static ConfigDescription SyncedIntDescription(string description, int minimum, int maximum)
        {
            ConfigurationManagerAttributes adminOnly = new()
            {
                IsAdminOnly = true
            };

            return new ConfigDescription(description, new AcceptableValueRange<int>(minimum, maximum), adminOnly);
        }

        private static void OnConfigurationSynchronized(object sender, ConfigurationSynchronizationEventArgs args)
        {
            if (args.UpdatedPluginGUIDs != null && args.UpdatedPluginGUIDs.Contains(ModGUID))
            {
                string scope = args.InitialSynchronization ? "initial" : "updated";
                Log.LogInfo($"Jotunn synchronized PraetorisClient configuration ({scope}).");
                if (args.InitialSynchronization) ValheimEncounters.EncountersFeature.WarnIfServerDiffers();
            }
        }

        private void SetupWatcher()
        {
            try
            {
                _lastReloadTime = DateTime.Now;
                _configWatcher?.Dispose();
                _configWatcher = new FileSystemWatcher(BepInEx.Paths.ConfigPath, ModGUID + ".cfg");
                _configWatcher.Changed += ReadConfigValues;
                _configWatcher.Created += ReadConfigValues;
                _configWatcher.Renamed += ReadConfigValues;
                _configWatcher.IncludeSubdirectories = true;
                _configWatcher.EnableRaisingEvents = true;
            }
            catch (Exception ex)
            {
                Log.LogWarning("Failed to start configuration watcher: " + ex.Message);
            }
        }

        private void ReadConfigValues(object sender, FileSystemEventArgs e)
        {
            DateTime now = DateTime.Now;
            long time = now.Ticks - _lastReloadTime.Ticks;
            string configPath = Path.Combine(BepInEx.Paths.ConfigPath, ModGUID + ".cfg");
            if (!File.Exists(configPath) || time < ReloadDelayTicks)
            {
                return;
            }

            try
            {
                Log.LogInfo("Reloading configuration.");
                Config.Reload();
            }
            catch (Exception ex)
            {
                Log.LogError("Failed to reload configuration: " + ex.Message);
            }

            _lastReloadTime = now;
        }
    }
}
