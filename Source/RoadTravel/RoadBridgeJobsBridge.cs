using System;
using System.Collections.Generic;
using BepInEx.Bootstrap;
using HarmonyLib;
using UnityEngine;

namespace PraetorisClient.RoadTravel;

/// <summary>
/// Binds PraetorisClient to the parts of ProceduralRoads' <c>RoadBridgeJobsApi</c> v1 that road travel uses: which
/// uncompleted bridge jobs cut a road, where each one is, and whether a mod has claimed it. Soft dependency: without
/// ProceduralRoads, or on ProceduralRoads builds without bridge jobs, road travel works as before without these messages.
/// </summary>
internal static class RoadBridgeJobsBridge
{
    private const int ExpectedApiVersion = 1;
    private const string ClaimedStatus = "claimed";

    private delegate bool GetJobDelegate(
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

    private delegate bool GetJobStatusDelegate(
        string jobId,
        out string status,
        out string ownerModGuid,
        out string assigneeId,
        out double changedWorldTime);

    private delegate bool GetBlockingJobsDelegate(string firstRouteId, string secondRouteId, out IList<string> blockingJobIds);

    private static Func<bool> _ready = () => false;
    private static GetJobDelegate? _tryGetJob;
    private static GetJobStatusDelegate? _tryGetJobStatus;
    private static GetBlockingJobsDelegate? _tryGetBlockingJobs;

    internal static bool Available { get; private set; }

    internal static void Initialize()
    {
        if (!Chainloader.PluginInfos.ContainsKey(RoadTravelBridge.RoadsGuid)) return;
        try
        {
            Type? api = AccessTools.TypeByName("ProceduralRoads.RoadBridgeJobsApi");
            if (api == null)
            {
                PraetorisClientPlugin.Log.LogInfo("Bridge jobs API not present in installed ProceduralRoads.");
                return;
            }
            if (RoadTravelBridge.ApiVersion(api) != ExpectedApiVersion)
                throw new NotSupportedException("Bridge jobs API version differs");

            _ready = RoadTravelBridge.Bind<Func<bool>>(api, "get_Ready");
            _tryGetJob = RoadTravelBridge.Bind<GetJobDelegate>(api, "TryGetJob");
            _tryGetJobStatus = RoadTravelBridge.Bind<GetJobStatusDelegate>(api, "TryGetJobStatus");
            _tryGetBlockingJobs = RoadTravelBridge.Bind<GetBlockingJobsDelegate>(api, "TryGetBlockingJobs");
            Available = true;
            PraetorisClientPlugin.Log.LogInfo("Bridge jobs integration ready.");
        }
        catch (Exception e)
        {
            Available = false;
            PraetorisClientPlugin.Log.LogWarning("Bridge jobs unavailable: " + e.Message);
        }
    }

    /// <summary>True when bridge jobs are on for the road network in hand.</summary>
    internal static bool Ready() => Available && _ready();

    /// <summary>The open or claimed bridge jobs whose completion would join the two routes; false when none do.</summary>
    internal static bool TryGetBlockingJobs(string firstRouteId, string secondRouteId, out IList<string> blockingJobIds)
    {
        if (Available && _tryGetBlockingJobs != null)
            return _tryGetBlockingJobs(firstRouteId, secondRouteId, out blockingJobIds);
        blockingJobIds = Array.Empty<string>();
        return false;
    }

    /// <summary>The centre of the job's crossing.</summary>
    internal static bool TryGetJobCenter(string jobId, out Vector3 center)
    {
        if (Available && _tryGetJob != null)
            return _tryGetJob(jobId, out center, out _, out _, out _, out _, out _, out _, out _, out _);
        center = default;
        return false;
    }

    /// <summary>True when a mod has claimed the job to have it repaired.</summary>
    internal static bool IsClaimed(string jobId) =>
        Available && _tryGetJobStatus != null && _tryGetJobStatus(jobId, out string status, out _, out _, out _) &&
        string.Equals(status, ClaimedStatus, StringComparison.Ordinal);
}
