using System;
using System.Collections.Generic;
using System.Reflection;
using BepInEx.Bootstrap;
using HarmonyLib;
using UnityEngine;

namespace PraetorisClient.RoadTravel;

/// <summary>
/// Binds the road wagon to ProceduralRoads' road API 2 and More World Locations' port API 1. Both are soft dependencies:
/// without them PraetorisClient loads as usual and only the wagon is unavailable.
/// </summary>
internal static class RoadTravelBridge
{
    internal const string RoadsGuid = "warpalicious.ProceduralRoads";
    private const int RoadsApi = 2, PortsApi = 1;
    internal delegate bool FindRoad(Vector3 position, float radius, out string route, out Vector3 point, out Vector3 direction, out float width);
    internal delegate bool LocationAccess(Vector3 center, out string route, out Vector3 point, out Vector3 direction, out float width);
    internal delegate bool PortId(ZDO port, out string guid, out string name);
    internal delegate bool PortLocation(ZDO port, out Vector3 center);
    internal delegate bool TravelMap(Vector3 origin, string originName, IDictionary<string, int> portFares, Action<string, Action> approve);
    internal delegate bool PortMapDestinations(ZDO fromPort, IList<string> ids, IList<string> names, IList<Vector3> positions,
        IList<int> fares, Action<string, Action> approve);
    internal static FindRoad Find = null!;
    internal static LocationAccess Access = null!;
    internal static Func<string, string, bool> Connected = null!;
    internal static Func<bool> Ready = () => false;
    internal static Func<List<ZDO>> Ports = null!;
    internal static PortId Port = null!;
    internal static PortLocation Location = null!;
    /// <summary>MWL's own known-port rule (the player has talked to the port's trader), which its port map uses.</summary>
    internal static Func<Player, string, bool> KnownPort = (_, _) => false;
    internal static TravelMap OpenMap = null!;
    internal static PortMapDestinations AddDestinations = null!;
    internal static bool Available { get; private set; }
    internal static string Status { get; private set; } = "Road travel requires compatible ProceduralRoads and More World Locations.";

    internal static void Initialize()
    {
        if (!Chainloader.PluginInfos.ContainsKey(RoadsGuid) || !Chainloader.PluginInfos.ContainsKey(ShippingPortDepartures.MwlGuid)) return;
        try
        {
            Type roads = AccessTools.TypeByName("ProceduralRoads.RoadTravelApi") ?? throw new TypeLoadException("Road API missing");
            Type ports = AccessTools.TypeByName("More_World_Locations_AIO.PortApi") ?? throw new TypeLoadException("Port API missing");
            // Roads API 2 answers on clients from the server's copy, which ProceduralRoads sends itself.
            if (ApiVersion(roads) != RoadsApi || ApiVersion(ports) != PortsApi)
                throw new NotSupportedException("Road travel API version differs");
            Find = Bind<FindRoad>(roads, "TryFindRoad"); Access = Bind<LocationAccess>(roads, "TryGetLocationAccess");
            Connected = Bind<Func<string, string, bool>>(roads, "Connected");
            Ready = Bind<Func<bool>>(roads, "get_Ready");
            Ports = Bind<Func<List<ZDO>>>(ports, "GetPorts"); Port = Bind<PortId>(ports, "TryGetPort");
            Location = Bind<PortLocation>(ports, "TryGetLocation"); KnownPort = Bind<Func<Player, string, bool>>(ports, "IsKnownPort");
            OpenMap = Bind<TravelMap>(ports, "OpenTravelMap");
            AddDestinations = Bind<PortMapDestinations>(ports, "AddPortMapDestinations");
            Bind<Action<Action<ZDO, Vector3>>>(ports, "AddPortMapSource")(RoadTravelService.OnPortMapOpened);
            Available = true; Status = "Road travel integration ready.";
            PraetorisClientPlugin.Log.LogInfo(Status);
        }
        catch (Exception e) { Status = "Road travel unavailable: " + e.Message; PraetorisClientPlugin.Log.LogWarning(Status); }
    }
    /// <summary>The soft-dependency API class's <c>ApiVersion</c> constant; -1 when it has none.</summary>
    internal static int ApiVersion(Type api) =>
        api.GetField("ApiVersion", BindingFlags.Public | BindingFlags.Static) is { IsLiteral: true } field ? Convert.ToInt32(field.GetRawConstantValue()) : -1;
    /// <summary>Binds a public static method, or a property getter as <c>get_Name</c>, of a soft-dependency API.</summary>
    internal static T Bind<T>(Type type, string method) where T : Delegate =>
        (T)Delegate.CreateDelegate(typeof(T), type.GetMethod(method, BindingFlags.Public | BindingFlags.Static)
            ?? throw new MissingMethodException(type.FullName, method));
}
