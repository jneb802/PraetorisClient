using System;
using System.Collections.Generic;
using System.Reflection;
using BepInEx.Bootstrap;
using HarmonyLib;
using UnityEngine;

namespace PraetorisClient.RoadTravel;

/// <summary>
/// Binds PraetorisClient to ProceduralRoads' <c>RoadBridgeJobsApi</c> v1. Soft dependency: without ProceduralRoads
/// (or on ProceduralRoads builds without bridge jobs), PraetorisClient loads normally and bridge-job features degrade gracefully.
/// </summary>
internal static class RoadBridgeJobsBridge
{
    private const int ExpectedApiVersion = 1;

    internal readonly struct BridgeJobInfo
    {
        internal readonly string JobId;
        internal readonly Vector3 Center;
        internal readonly Vector3 FromBank;
        internal readonly Vector3 ToBank;
        internal readonly float SpanMeters;
        internal readonly float DeckHeight;
        internal readonly int Biome;
        internal readonly string CrossingType;
        internal readonly string Kit;
        internal readonly int Priority;

        internal BridgeJobInfo(
            string jobId,
            Vector3 center,
            Vector3 fromBank,
            Vector3 toBank,
            float spanMeters,
            float deckHeight,
            int biome,
            string crossingType,
            string kit,
            int priority)
        {
            JobId = jobId;
            Center = center;
            FromBank = fromBank;
            ToBank = toBank;
            SpanMeters = spanMeters;
            DeckHeight = deckHeight;
            Biome = biome;
            CrossingType = crossingType;
            Kit = kit;
            Priority = priority;
        }
    }

    internal readonly struct BridgeJobStatusInfo
    {
        internal readonly string JobId;
        internal readonly string Status;
        internal readonly string OwnerModGuid;
        internal readonly string AssigneeId;
        internal readonly double ChangedWorldTime;

        internal BridgeJobStatusInfo(string jobId, string status, string ownerModGuid, string assigneeId, double changedWorldTime)
        {
            JobId = jobId;
            Status = status;
            OwnerModGuid = ownerModGuid;
            AssigneeId = assigneeId;
            ChangedWorldTime = changedWorldTime;
        }
    }

    internal readonly struct BridgeEvaluationInfo
    {
        internal readonly bool MeetsDefaultSpec;
        internal readonly float SpanCoverage;
        internal readonly int PlayerPieceCount;
        internal readonly float MinDeckAboveWater;
        internal readonly string Summary;

        internal BridgeEvaluationInfo(bool meetsDefaultSpec, float spanCoverage, int playerPieceCount, float minDeckAboveWater, string summary)
        {
            MeetsDefaultSpec = meetsDefaultSpec;
            SpanCoverage = spanCoverage;
            PlayerPieceCount = playerPieceCount;
            MinDeckAboveWater = minDeckAboveWater;
            Summary = summary;
        }
    }

    internal delegate bool GetJobDelegate(
        string jobId,
        out Vector3 center,
        out Vector3 fromBank,
        out Vector3 toBank,
        out float spanMeters,
        out float deckHeight,
        out int biome,
        out string crossingType,
        out string kit,
        out int priority);

    internal delegate bool GetJobDetailsDelegate(
        string jobId,
        out float centerX,
        out float centerY,
        out float centerZ,
        out float fromX,
        out float fromY,
        out float fromZ,
        out float toX,
        out float toY,
        out float toZ,
        out float spanMeters,
        out float deckHeight,
        out int biome,
        out string crossingType,
        out string kit,
        out int priority);

    internal delegate bool GetJobStatusDelegate(
        string jobId,
        out string status,
        out string ownerModGuid,
        out string assigneeId,
        out double changedWorldTime);

    internal delegate bool FindNearestJobDelegate(
        Vector3 position,
        float radiusMeters,
        string statusFilter,
        out string jobId,
        out Vector3 center,
        out float distanceMeters);

    internal delegate bool GetBlockingJobsDelegate(
        string firstRouteId,
        string secondRouteId,
        out IList<string> blockingJobIds);

    internal delegate bool ClaimJobDelegate(string jobId, string ownerModGuid, string assigneeId, out string reason);
    internal delegate bool AbandonJobDelegate(string jobId, string ownerModGuid, out string reason);
    internal delegate bool CompleteJobDelegate(string jobId, string ownerModGuid, string completedById, out string reason);
    internal delegate bool RestoreBridgeDelegate(string jobId, string ownerModGuid, bool forceClear, out string reason);

    internal delegate bool EvaluatePlayerBridgeDelegate(
        string jobId,
        out bool meetsDefaultSpec,
        out float spanCoverage,
        out int playerPieceCount,
        out float minDeckAboveWater,
        out string summary);

    private static Func<bool> _ready = () => false;
    private static Func<int> _revision = () => 0;
    private static Func<int> _networkVersion = () => 0;
    private static Func<IList<string>> _getJobIds = () => Array.Empty<string>();
    private static GetJobDelegate? _tryGetJob;
    private static GetJobDetailsDelegate? _tryGetJobDetails;
    private static GetJobStatusDelegate? _tryGetJobStatus;
    private static FindNearestJobDelegate? _tryFindNearestJob;
    private static GetBlockingJobsDelegate? _tryGetBlockingJobs;
    private static ClaimJobDelegate? _tryClaimJob;
    private static AbandonJobDelegate? _tryAbandonJob;
    private static CompleteJobDelegate? _tryCompleteJob;
    private static RestoreBridgeDelegate? _tryRestoreBridge;
    private static EvaluatePlayerBridgeDelegate? _tryEvaluatePlayerBridge;

    internal static bool Available { get; private set; }
    internal static string Status { get; private set; } = "Bridge jobs API requires compatible ProceduralRoads.";

    internal static void Initialize()
    {
        if (!Chainloader.PluginInfos.ContainsKey(RoadTravelBridge.RoadsGuid)) return;

        try
        {
            Type? api = AccessTools.TypeByName("ProceduralRoads.RoadBridgeJobsApi");
            if (api == null)
            {
                Status = "Bridge jobs API not present in installed ProceduralRoads.";
                PraetorisClientPlugin.Log.LogInfo(Status);
                return;
            }

            FieldInfo? versionField = api.GetField("ApiVersion", BindingFlags.Public | BindingFlags.Static);
            if (versionField == null || !versionField.IsLiteral || Convert.ToInt32(versionField.GetRawConstantValue()) != ExpectedApiVersion)
                throw new NotSupportedException("Bridge jobs API version differs");

            _ready = Bind<Func<bool>>(api, "get_Ready");
            _revision = Bind<Func<int>>(api, "get_Revision");
            _networkVersion = Bind<Func<int>>(api, "get_NetworkVersion");
            _getJobIds = Bind<Func<IList<string>>>(api, "GetJobIds");
            _tryGetJob = Bind<GetJobDelegate>(api, "TryGetJob");
            _tryGetJobDetails = Bind<GetJobDetailsDelegate>(api, "TryGetJobDetails");
            _tryGetJobStatus = Bind<GetJobStatusDelegate>(api, "TryGetJobStatus");
            _tryFindNearestJob = Bind<FindNearestJobDelegate>(api, "TryFindNearestJob");
            _tryGetBlockingJobs = Bind<GetBlockingJobsDelegate>(api, "TryGetBlockingJobs");
            _tryClaimJob = Bind<ClaimJobDelegate>(api, "TryClaimJob");
            _tryAbandonJob = Bind<AbandonJobDelegate>(api, "TryAbandonJob");
            _tryCompleteJob = Bind<CompleteJobDelegate>(api, "TryCompleteJob");
            _tryRestoreBridge = Bind<RestoreBridgeDelegate>(api, "TryRestoreBridge");
            _tryEvaluatePlayerBridge = Bind<EvaluatePlayerBridgeDelegate>(api, "TryEvaluatePlayerBridge");

            Available = true;
            Status = "Bridge jobs integration ready.";
            PraetorisClientPlugin.Log.LogInfo(Status);
        }
        catch (Exception e)
        {
            Available = false;
            Status = "Bridge jobs unavailable: " + e.Message;
            PraetorisClientPlugin.Log.LogWarning(Status);
        }
    }

    internal static bool Ready() => Available && _ready();
    internal static int Revision() => Available ? _revision() : 0;
    internal static int NetworkVersion() => Available ? _networkVersion() : 0;
    internal static IList<string> GetJobIds() => Available ? _getJobIds() : Array.Empty<string>();

    internal static bool TryGetJob(
        string jobId,
        out Vector3 center,
        out Vector3 fromBank,
        out Vector3 toBank,
        out float spanMeters,
        out float deckHeight,
        out int biome,
        out string crossingType,
        out string kit,
        out int priority)
    {
        if (Available && _tryGetJob != null)
        {
            return _tryGetJob(jobId, out center, out fromBank, out toBank, out spanMeters, out deckHeight,
                out biome, out crossingType, out kit, out priority);
        }
        center = fromBank = toBank = default;
        spanMeters = deckHeight = 0f;
        biome = priority = 0;
        crossingType = kit = "";
        return false;
    }

    internal static bool TryGetJobDetails(
        string jobId,
        out float centerX,
        out float centerY,
        out float centerZ,
        out float fromX,
        out float fromY,
        out float fromZ,
        out float toX,
        out float toY,
        out float toZ,
        out float spanMeters,
        out float deckHeight,
        out int biome,
        out string crossingType,
        out string kit,
        out int priority)
    {
        if (Available && _tryGetJobDetails != null)
        {
            return _tryGetJobDetails(jobId, out centerX, out centerY, out centerZ, out fromX, out fromY, out fromZ,
                out toX, out toY, out toZ, out spanMeters, out deckHeight, out biome, out crossingType, out kit, out priority);
        }
        centerX = centerY = centerZ = fromX = fromY = fromZ = toX = toY = toZ = spanMeters = deckHeight = 0f;
        biome = priority = 0;
        crossingType = kit = "";
        return false;
    }

    internal static bool TryGetJobStatus(
        string jobId,
        out string status,
        out string ownerModGuid,
        out string assigneeId,
        out double changedWorldTime)
    {
        if (Available && _tryGetJobStatus != null)
            return _tryGetJobStatus(jobId, out status, out ownerModGuid, out assigneeId, out changedWorldTime);
        status = ownerModGuid = assigneeId = "";
        changedWorldTime = 0.0;
        return false;
    }

    internal static bool TryFindNearestJob(
        Vector3 position,
        float radiusMeters,
        string statusFilter,
        out string jobId,
        out Vector3 center,
        out float distanceMeters)
    {
        if (Available && _tryFindNearestJob != null)
            return _tryFindNearestJob(position, radiusMeters, statusFilter, out jobId, out center, out distanceMeters);
        jobId = "";
        center = default;
        distanceMeters = 0f;
        return false;
    }

    internal static bool TryGetBlockingJobs(string firstRouteId, string secondRouteId, out IList<string> blockingJobIds)
    {
        if (Available && _tryGetBlockingJobs != null)
            return _tryGetBlockingJobs(firstRouteId, secondRouteId, out blockingJobIds);
        blockingJobIds = Array.Empty<string>();
        return false;
    }

    internal static bool TryClaimJob(string jobId, string ownerModGuid, string assigneeId, out string reason)
    {
        if (Available && _tryClaimJob != null)
            return _tryClaimJob(jobId, ownerModGuid, assigneeId, out reason);
        reason = Status;
        return false;
    }

    internal static bool TryAbandonJob(string jobId, string ownerModGuid, out string reason)
    {
        if (Available && _tryAbandonJob != null)
            return _tryAbandonJob(jobId, ownerModGuid, out reason);
        reason = Status;
        return false;
    }

    internal static bool TryCompleteJob(string jobId, string ownerModGuid, string completedById, out string reason)
    {
        if (Available && _tryCompleteJob != null)
            return _tryCompleteJob(jobId, ownerModGuid, completedById, out reason);
        reason = Status;
        return false;
    }

    internal static bool TryRestoreBridge(string jobId, string ownerModGuid, bool forceClear, out string reason)
    {
        if (Available && _tryRestoreBridge != null)
            return _tryRestoreBridge(jobId, ownerModGuid, forceClear, out reason);
        reason = Status;
        return false;
    }

    internal static bool TryEvaluatePlayerBridge(
        string jobId,
        out bool meetsDefaultSpec,
        out float spanCoverage,
        out int playerPieceCount,
        out float minDeckAboveWater,
        out string summary)
    {
        if (Available && _tryEvaluatePlayerBridge != null)
        {
            return _tryEvaluatePlayerBridge(jobId, out meetsDefaultSpec, out spanCoverage, out playerPieceCount,
                out minDeckAboveWater, out summary);
        }
        meetsDefaultSpec = false;
        spanCoverage = minDeckAboveWater = 0f;
        playerPieceCount = 0;
        summary = Status;
        return false;
    }

    internal static bool TryGetJobInfo(string jobId, out BridgeJobInfo info)
    {
        if (TryGetJob(jobId, out Vector3 center, out Vector3 fromBank, out Vector3 toBank, out float spanMeters,
                out float deckHeight, out int biome, out string crossingType, out string kit, out int priority))
        {
            info = new BridgeJobInfo(jobId, center, fromBank, toBank, spanMeters, deckHeight, biome, crossingType, kit, priority);
            return true;
        }
        info = default;
        return false;
    }

    internal static bool TryGetJobStatusInfo(string jobId, out BridgeJobStatusInfo status)
    {
        if (TryGetJobStatus(jobId, out string state, out string ownerModGuid, out string assigneeId, out double changedWorldTime))
        {
            status = new BridgeJobStatusInfo(jobId, state, ownerModGuid, assigneeId, changedWorldTime);
            return true;
        }
        status = default;
        return false;
    }

    internal static bool TryEvaluateBridge(string jobId, out BridgeEvaluationInfo eval)
    {
        if (TryEvaluatePlayerBridge(jobId, out bool meetsDefaultSpec, out float spanCoverage, out int playerPieceCount,
                out float minDeckAboveWater, out string summary))
        {
            eval = new BridgeEvaluationInfo(meetsDefaultSpec, spanCoverage, playerPieceCount, minDeckAboveWater, summary);
            return true;
        }
        eval = default;
        return false;
    }

    private static T Bind<T>(Type type, string method) where T : Delegate =>
        (T)Delegate.CreateDelegate(
            typeof(T),
            type.GetMethod(method, BindingFlags.Public | BindingFlags.Static)
                ?? throw new MissingMethodException(type.FullName, method));
}
