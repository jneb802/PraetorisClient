using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using UnityEngine;

namespace PraetorisClient.RoadTravel;

/// <summary>
/// Road travel in both directions between a road wagon and the shipping ports its road reaches. The server lists the
/// destinations with their fares and approves each trip; More World Locations' port map shows them, takes the fare and
/// teleports the player.
/// </summary>
internal static class RoadTravelService
{
    private const string Request = "Praetoris.RoadTravel.Request3", Response = "Praetoris.RoadTravel.Response3";
    /// <summary>The furthest a player may stand from a wagon's driver, or from a port's trader, to ask for or take a trip.</summary>
    private const float StopReach = 8f, PortReach = 15f;
    private const float ScanInterval = 10f;
    internal sealed class Destination
    {
        internal ZDOID Id;
        internal string Name = "", Route = "", Identity = "", Key = "";
        internal Vector3 Position, Arrival;
        internal long Placed;
    }
    private sealed class Offer
    {
        internal ZDOID Id;
        internal string Identity = "";
        internal int Fare;
    }
    private sealed class Quote
    {
        internal string Id = "";
        internal bool FromPort;
        internal ZDOID Source;
        internal string SourceIdentity = "";
        internal ZNetPeer? Peer;
        internal float Expires;
        internal readonly Dictionary<string, Offer> Offers = new(StringComparer.Ordinal);
    }
    private static readonly Dictionary<long, Quote> Quotes = new();
    private static readonly Dictionary<long, float> Requests = new();
    private static ZNet? _session;
    private static float _requestDeadline;
    private static string _menu = "", _awaiting = "";
    private static Vector3 _origin;
    private static ZDO? _fromPort;
    private static Action? _proceed;
    private static readonly Dictionary<string, string> Names = new(StringComparer.Ordinal);
    // Server: the wagons found by the last complete scan. They are also sent to every client, so placement can check spacing.
    private static List<ZDO> _stops = new();
    private static List<ZDO>? _scan;
    private static int _scanIndex;
    private static float _nextScan;
    internal static bool Ready => RoadTravelPiece.Enabled != null && RoadTravelPiece.Enabled.Value && RoadTravelBridge.Available && RoadTravelBridge.Ready() && ZNet.instance != null;
    internal static string Status => RoadTravelPiece.Enabled == null || !RoadTravelPiece.Enabled.Value ? "Road travel is disabled." :
        !RoadTravelBridge.Available ? RoadTravelBridge.Status : ZNet.instance == null ? "Join a world to use road travel." :
        !RoadTravelBridge.Ready() ? (ZNet.instance.IsServer() ? "The road network is unavailable. Ask a server administrator to check it." : "Waiting for the server's road network.") :
        "Road travel is available.";
    internal static string LastResult { get; private set; } = "No road travel requested.";

    internal static void Register(ZRoutedRpc rpc)
    {
        rpc.Register<ZPackage>(Request, OnRequest);
        rpc.Register<ZPackage>(Response, OnResponse);
    }

    /// <summary>Wagon → port: asks the server which ports the wagon's road reaches; the port map opens with its answer.</summary>
    internal static void Open(ZDOID stop, Vector3 stopPosition)
    {
        if (!Ready) { Show(Status); return; }
        if (!StartRequest()) return;
        _origin = stopPosition;
        ZPackage package = new(); package.Write("ports"); package.Write(_menu); package.Write(stop);
        Send(package);
    }

    /// <summary>Port → wagon: MWL's port map opened from a port. Asks the server which wagons that port's road reaches.</summary>
    internal static void OnPortMapOpened(ZDO port, Vector3 position)
    {
        if (!Ready || !StartRequest()) { AddToMap(port, new List<(string, string, Vector3, int)>()); return; }
        _fromPort = port;
        ZPackage package = new(); package.Write("wagons"); package.Write(_menu); package.Write(port.m_uid);
        Send(package);
    }

    private static bool StartRequest()
    {
        if (_awaiting.Length > 0) { Show("A travel request is already active."); return false; }
        _menu = Guid.NewGuid().ToString("N"); _proceed = null; _fromPort = null; Names.Clear();
        _requestDeadline = Time.unscaledTime + 15;
        return true;
    }

    /// <summary>The port map's confirmation: ask the server, and pay and teleport (<paramref name="proceed"/>) once it approves.</summary>
    private static void Approve(string key, Action proceed)
    {
        if (_menu.Length == 0 || _awaiting.Length > 0) return;
        _awaiting = _menu; _proceed = proceed;
        _requestDeadline = Time.unscaledTime + 15;
        ZPackage package = new(); package.Write("travel"); package.Write(_menu); package.Write(key);
        Send(package);
    }
    private static void Send(ZPackage package)
    {
        if (ZNet.instance.IsServer()) { package.SetPos(0); OnRequest(ZNet.GetUID(), package); }
        else ZRoutedRpc.instance.InvokeRoutedRPC(ZRoutedRpc.instance.GetServerPeerID(), Request, package);
    }
    private static void Reply(long peer, ZPackage package)
    {
        if (peer == ZNet.GetUID() && ZNet.instance.IsServer()) { package.SetPos(0); OnResponse(peer, package); }
        else ZRoutedRpc.instance.InvokeRoutedRPC(peer, Response, package);
    }
    private static bool Authenticated(long sender, out ZNetPeer? peer, out Vector3 position)
    {
        peer = PlayerResolver.FindPeerBySender(sender); position = default;
        if (peer != null && peer.IsReady() && ZDOMan.instance.GetZDO(peer.m_characterID) is ZDO player)
        { position = player.GetPosition(); return true; }
        if (sender == ZNet.GetUID() && Player.m_localPlayer != null) { position = Player.m_localPlayer.transform.position; return true; }
        return false;
    }

    private static void OnRequest(long sender, ZPackage package)
    {
        if (ZNet.instance == null || !ZNet.instance.IsServer() || !RoadTravelBridge.Available ||
            !Authenticated(sender, out ZNetPeer? peer, out Vector3 position)) return;
        try
        {
            string operation = package.ReadString();
            string nonce = package.ReadString();
            if (nonce.Length != 32) return;
            if (operation is "ports" or "wagons")
            {
                ZDOID id = package.ReadZDOID();
                if (Requests.TryGetValue(sender, out float next) && Time.unscaledTime < next)
                { Reject(sender, nonce, "Please wait a moment and try again."); return; }
                Requests[sender] = Time.unscaledTime + 0.5f;
                bool fromPort = operation == "wagons";
                Destination source;
                if (fromPort)
                {
                    if (!TryResolvePort(id, out source))
                    {
                        // A shipping port can have no road. Keep ordinary port destinations.
                        ZPackage empty = new(); empty.Write(operation); empty.Write(nonce); empty.Write(0);
                        Reply(sender, empty); return;
                    }
                    if (Utils.DistanceXZ(position, source.Position) > PortReach)
                    { Reject(sender, nonce, "Stand beside the port's trader."); return; }
                }
                else if (!TryResolveStop(id, out source) || Vector3.Distance(position, source.Position) > StopReach)
                { Reject(sender, nonce, "Stand beside a road travel wagon."); return; }
                if (!fromPort && Crowded(source))
                { Reject(sender, nonce, SpacingMessage); return; }
                Quote quote = new() { Id = nonce, FromPort = fromPort, Source = id, SourceIdentity = source.Identity, Peer = peer, Expires = Time.unscaledTime + 120 };
                List<Destination> destinations = fromPort ? ConnectedStops(source) : ConnectedPorts(source);
                // With nothing reachable, say which ruined bridge cuts the road. From a port, the port map stays open
                // with its ordinary port destinations.
                if (destinations.Count == 0 && TryDescribeBlockedRoute(source, fromPort ? BlockedStops(source) : BlockedPorts(source),
                        fromPort ? "a road travel wagon" : null, out string blockedMessage))
                { Reject(sender, nonce, blockedMessage); return; }
                ZPackage result = new(); result.Write(operation); result.Write(nonce); result.Write(destinations.Count);
                foreach (Destination destination in destinations)
                {
                    int fare = Fare(source, destination);
                    quote.Offers[destination.Key] = new Offer { Id = destination.Id, Identity = destination.Identity, Fare = fare };
                    result.Write(destination.Key); result.Write(destination.Name); result.Write(destination.Arrival); result.Write(fare);
                }
                Quotes[sender] = quote; Reply(sender, result); return;
            }
            if (operation == "travel")
            {
                string key = package.ReadString();
                if (!Quotes.TryGetValue(sender, out Quote quote) || quote.Id != nonce || !ReferenceEquals(quote.Peer, peer) ||
                    Time.unscaledTime > quote.Expires || !quote.Offers.TryGetValue(key, out Offer offer))
                { Reject(sender, nonce, "The travel offer expired. Ask again."); return; }
                Quotes.Remove(sender); // Consume the offer before replying. Repeated input cannot approve a second trip.
                Destination source = new(), destination = new();
                bool valid = quote.FromPort
                    ? TryResolvePort(quote.Source, out source) && Utils.DistanceXZ(position, source.Position) <= PortReach &&
                      TryResolveStop(offer.Id, out destination) && !Crowded(destination)
                    : TryResolveStop(quote.Source, out source) && Vector3.Distance(position, source.Position) <= StopReach && !Crowded(source) &&
                      TryResolvePort(offer.Id, out destination);
                if (!valid || source.Identity != quote.SourceIdentity || destination.Identity != offer.Identity ||
                    !RoadTravelBridge.Connected(source.Route, destination.Route) || Fare(source, destination) != offer.Fare)
                { Reject(sender, nonce, "The road connection, the wagon or the port changed. Ask again."); return; }
                ZPackage result = new(); result.Write("travel"); result.Write(nonce); result.Write(key);
                Reply(sender, result);
                PraetorisClientPlugin.Log.LogInfo("Approved road travel from " + source.Name + " to " + destination.Name + " for " + offer.Fare + " coins.");
            }
        }
        catch (Exception e) when (e is IOException || e is ArgumentException)
        { PraetorisClientPlugin.Log.LogWarning("Rejected malformed road travel request: " + e.Message); }
    }
    private static void Reject(long sender, string nonce, string message)
    {
        ZPackage result = new(); result.Write("error"); result.Write(nonce); result.Write(message); Reply(sender, result);
    }
    internal static string SpacingMessage => "Another road travel wagon stands within " + Mathf.RoundToInt(RoadTravelPiece.Spacing) + " m on this road.";

    /// <summary>The fare: <c>FarePerMeter</c> for each metre between the two places, at least <c>MinimumFare</c>.</summary>
    private static int Fare(Destination from, Destination to) =>
        Mathf.Max(Mathf.Max(0, RoadTravelPiece.MinimumFare.Value),
            Mathf.CeilToInt(Utils.DistanceXZ(from.Position, to.Position) * Mathf.Max(0, RoadTravelPiece.FarePerMeter.Value)));

    /// <summary>A built wagon beside a road: its route, and its saved identity (set by the server on first use).</summary>
    internal static bool TryResolveStop(ZDOID id, out Destination stop)
    {
        stop = new();
        return Ready && ZDOMan.instance != null && ZDOMan.instance.GetZDO(id) is ZDO zdo && TryResolveStop(zdo, out stop);
    }
    private static bool TryResolveStop(ZDO zdo, out Destination stop)
    {
        stop = new();
        if (zdo.GetPrefab() != RoadTravelPiece.StopPrefab.GetStableHashCode() || !RoadTravelPiece.TryGetRoute(zdo.GetPosition(), out string route)) return false;
        string identity = zdo.GetString(RoadStop.IdentityKey);
        if (string.IsNullOrEmpty(identity) && ZNet.instance.IsServer())
        { identity = Guid.NewGuid().ToString("N"); zdo.Set(RoadStop.IdentityKey, identity); }
        if (!Guid.TryParse(identity, out _)) return false;
        Vector3 position = zdo.GetPosition();
        // The driver faces the road; arrive between the driver and the road.
        Vector3 arrival = position + zdo.GetRotation() * Vector3.forward * 2f + Vector3.up * 0.5f;
        stop = new Destination { Id = zdo.m_uid, Route = route, Identity = World + ":stop:" + identity, Key = identity,
            Position = position, Arrival = arrival, Placed = zdo.GetLong(RoadStop.PlacedKey),
            Name = "Road travel wagon (" + Mathf.RoundToInt(position.x) + ", " + Mathf.RoundToInt(position.z) + ")" };
        return true;
    }

    /// <summary>A shipping port's trader, resolved to its location and the road that ends there.</summary>
    internal static bool TryResolvePort(ZDOID id, out Destination port)
    {
        port = new();
        if (!Ready || ZDOMan.instance == null || ZDOMan.instance.GetZDO(id) is not ZDO zdo) return false;
        if (!RoadTravelBridge.Port(zdo, out string guid, out string name) || !RoadTravelBridge.Location(zdo, out Vector3 location) ||
            !RoadTravelBridge.Access(location, out string route, out _, out _, out _)) return false;
        port = new Destination { Id = id, Route = route, Key = guid, Identity = World + ":port:" + guid, Name = name,
            Position = zdo.GetPosition(), Arrival = zdo.GetPosition() };
        return true;
    }

    private readonly struct BlockedRoute
    {
        internal readonly Destination Destination;
        internal readonly IList<string> BlockingJobIds;

        internal BlockedRoute(Destination destination, IList<string> blockingJobIds)
        {
            Destination = destination;
            BlockingJobIds = blockingJobIds;
        }
    }

    private static List<Destination> ConnectedPorts(Destination stop)
    {
        List<Destination> result = new();
        foreach (ZDO candidate in RoadTravelBridge.Ports())
            if (TryResolvePort(candidate.m_uid, out Destination port) && RoadTravelBridge.Connected(stop.Route, port.Route)) result.Add(port);
        return Sorted(result);
    }

    private static List<Destination> ConnectedStops(Destination port)
    {
        List<Destination> stops = Stops();
        return Sorted(stops.Where(stop => RoadTravelBridge.Connected(port.Route, stop.Route) && !Crowded(stop, stops)).ToList());
    }

    /// <summary>Server: ports on the road network unreachable from <paramref name="stop"/> due to uncompleted bridge jobs.</summary>
    private static List<BlockedRoute> BlockedPorts(Destination stop)
    {
        List<BlockedRoute> result = new();
        if (!RoadBridgeJobsBridge.Ready()) return result;
        foreach (ZDO candidate in RoadTravelBridge.Ports())
        {
            if (!TryResolvePort(candidate.m_uid, out Destination port) || RoadTravelBridge.Connected(stop.Route, port.Route)) continue;
            if (RoadBridgeJobsBridge.TryGetBlockingJobs(stop.Route, port.Route, out IList<string> blockingIds) && blockingIds.Count > 0)
                result.Add(new BlockedRoute(port, blockingIds));
        }
        return result;
    }

    /// <summary>Server: road travel wagons unreachable from <paramref name="port"/> due to uncompleted bridge jobs.</summary>
    private static List<BlockedRoute> BlockedStops(Destination port)
    {
        List<BlockedRoute> result = new();
        if (!RoadBridgeJobsBridge.Ready()) return result;
        List<Destination> stops = Stops();
        foreach (Destination stop in stops)
        {
            if (Crowded(stop, stops) || RoadTravelBridge.Connected(port.Route, stop.Route)) continue;
            if (RoadBridgeJobsBridge.TryGetBlockingJobs(port.Route, stop.Route, out IList<string> blockingIds) && blockingIds.Count > 0)
                result.Add(new BlockedRoute(stop, blockingIds));
        }
        return result;
    }

    private const float PlaceNameMinSpacing = 1024f;
    private static readonly string[] CompassPoints =
        { "north", "northeast", "east", "southeast", "south", "southwest", "west", "northwest" };

    /// <summary>
    /// The player's message for the blocked route from <paramref name="from"/> that the fewest bridges cut (then the
    /// nearest): how many ruined bridges cut it, where the nearest one is, and whether they are being repaired.
    /// <paramref name="target"/> names the destination in the message; null uses the destination's own name.
    /// </summary>
    private static bool TryDescribeBlockedRoute(Destination from, List<BlockedRoute> blocked, string? target, out string message)
    {
        message = "";
        if (blocked.Count == 0) return false;

        BlockedRoute best = blocked
            .OrderBy(r => r.BlockingJobIds.Count)
            .ThenBy(r => Utils.DistanceXZ(from.Position, r.Destination.Position))
            .ThenBy(r => r.Destination.Name, StringComparer.Ordinal)
            .ThenBy(r => r.Destination.Key, StringComparer.Ordinal)
            .First();

        int count = best.BlockingJobIds.Count;
        int claimed = best.BlockingJobIds.Count(RoadBridgeJobsBridge.IsClaimed);
        string where = TryFindNearestBlockingJobCenter(from.Position, best.BlockingJobIds, out Vector3 nearestCenter)
            ? DescribeBridgeLocation(from.Position, nearestCenter) : "";
        string cut = $"The road to {target ?? best.Destination.Name} is cut by ";
        if (count == 1)
        {
            message = cut + "a ruined bridge" + (where.Length > 0 ? " " + where : "") +
                (claimed == 1 ? " that is being repaired." : " — repair it to restore wagon travel.");
        }
        else
        {
            message = cut + count + " ruined bridges" + (where.Length > 0 ? " (nearest " + where + ")" : "") +
                (claimed == count ? ", all being repaired."
                    : claimed == 0 ? " — repair them to restore wagon travel."
                    : "; " + claimed + (claimed == 1 ? " is" : " are") + " being repaired — repair the others to restore wagon travel.");
        }
        return true;
    }

    private static string DescribeBridgeLocation(Vector3 origin, Vector3 bridgeCenter)
    {
        if (Islands.IslandApi.TryGetPlaceName(bridgeCenter, PlaceNameMinSpacing, out string placeName) && !string.IsNullOrWhiteSpace(placeName))
            return "near " + placeName;

        float dx = bridgeCenter.x - origin.x;
        float dz = bridgeCenter.z - origin.z;
        float distance = Mathf.Sqrt(dx * dx + dz * dz);
        if (distance < 10f)
            return "nearby";

        int meters = Mathf.Max(10, Mathf.RoundToInt(distance / 10f) * 10);
        float bearing = Mathf.Atan2(dx, dz) * Mathf.Rad2Deg;
        if (bearing < 0f) bearing += 360f;
        int sector = Mathf.FloorToInt((bearing + 22.5f) / 45f) % 8;
        return $"about {meters} m {CompassPoints[sector]}";
    }

    private static bool TryFindNearestBlockingJobCenter(Vector3 origin, IList<string> jobIds, out Vector3 center)
    {
        center = default;
        float bestDistance = float.MaxValue;
        bool found = false;
        for (int i = 0; i < jobIds.Count; i++)
        {
            if (!RoadBridgeJobsBridge.TryGetJobCenter(jobIds[i], out Vector3 jobCenter)) continue;
            float distance = Utils.DistanceXZ(origin, jobCenter);
            if (!found || distance < bestDistance)
            {
                bestDistance = distance;
                center = jobCenter;
                found = true;
            }
        }
        return found;
    }
    private static List<Destination> Sorted(List<Destination> list) =>
        list.OrderBy(d => d.Name, StringComparer.Ordinal).ThenBy(d => d.Key, StringComparer.Ordinal).ToList();

    /// <summary>Server: every wagon from the last scan that still resolves to a road.</summary>
    private static List<Destination> Stops()
    {
        List<Destination> result = new();
        foreach (ZDO zdo in _stops)
            if (zdo.IsValid() && TryResolveStop(zdo, out Destination stop)) result.Add(stop);
        return result;
    }

    /// <summary>
    /// Server: true when an older wagon on the same road network stands closer than <c>MinimumSpacing</c>. Placement
    /// refuses such a spot; this catches wagons placed at the same time, or before the rule existed.
    /// </summary>
    // A pair placed since the last scan must obey the same rule on the first trip.
    internal static void NearbyWagons(Vector3 position, List<ZDO> result)
    {
        result.Clear();
        float spacing = RoadTravelPiece.Spacing;
        if (spacing <= 0) return;
        if (spacing > 512f)
        {
            // Avoid an unbounded sector search for unusually large configured distances.
            int index = 0;
            while (!ZDOMan.instance.GetAllZDOsWithPrefabIterative(RoadTravelPiece.StopPrefab, result, ref index)) { }
            return;
        }
        int radius = Mathf.CeilToInt(spacing / ZoneSystem.c_ZoneSize);
        ZDOMan.instance.FindSectorObjects(ZoneSystem.GetZone(position), new SimulationDistance(radius, 0, classic: true), result);
        int prefab = RoadTravelPiece.StopPrefab.GetStableHashCode();
        result.RemoveAll(zdo => !zdo.IsValid() || zdo.GetPrefab() != prefab);
    }

    private static bool Crowded(Destination stop)
    {
        List<ZDO> nearby = new();
        NearbyWagons(stop.Position, nearby);
        foreach (ZDO zdo in nearby)
            if (zdo.m_uid != stop.Id && TryResolveStop(zdo, out Destination other) && Blocks(stop, other)) return true;
        return false;
    }
    private static bool Crowded(Destination stop, List<Destination> stops) =>
        stops.Any(other => other.Id != stop.Id && Blocks(stop, other));
    private static bool Blocks(Destination stop, Destination other) =>
        Utils.DistanceXZ(other.Position, stop.Position) < RoadTravelPiece.Spacing &&
            (other.Placed < stop.Placed || (other.Placed == stop.Placed && string.CompareOrdinal(other.Key, stop.Key) < 0)) &&
            RoadTravelBridge.Connected(other.Route, stop.Route);

    private static void OnResponse(long sender, ZPackage package)
    {
        if (ZNet.instance == null || ZRoutedRpc.instance == null || sender != ZRoutedRpc.instance.GetServerPeerID()) return;
        try
        {
            string operation = package.ReadString();
            string nonce = package.ReadString();
            if (nonce != _menu) return;
            if (operation == "error") { Fail(package.ReadString()); return; }
            if (operation is "ports" or "wagons")
            {
                _requestDeadline = 0;
                int count = package.ReadInt();
                if (count < 0 || count > 10000) return;
                List<(string Key, string Name, Vector3 Arrival, int Fare)> entries = new();
                for (int i = 0; i < count; i++) entries.Add((package.ReadString(), package.ReadString(), package.ReadVector3(), package.ReadInt()));
                foreach (var entry in entries) Names[entry.Key] = entry.Name;
                LastResult = "Road travel destinations: " + count;
                if (operation == "wagons") { if (_fromPort != null) AddToMap(_fromPort, entries); _fromPort = null; return; }
                if (count == 0) { Show("No shipping port is connected to this road."); return; }
                Dictionary<string, int> fares = entries.ToDictionary(e => e.Key, e => e.Fare, StringComparer.Ordinal);
                if (!RoadTravelBridge.OpenMap(_origin, "Road travel wagon", fares, Approve)) Show("Road travel needs the map.");
                return;
            }
            if (operation == "travel" && _awaiting == nonce && _proceed != null)
            {
                string key = package.ReadString();
                Action proceed = _proceed;
                Cancel();
                proceed();
                LastResult = "Road travel approved to " + (Names.TryGetValue(key, out string name) ? name : key) + ".";
                PraetorisClientPlugin.Log.LogInfo(LastResult);
            }
        }
        catch (Exception e) when (e is IOException || e is ArgumentException)
        { Fail("Road travel response was invalid: " + e.Message); }
    }

    private static void AddToMap(ZDO port, List<(string Key, string Name, Vector3 Arrival, int Fare)> entries) =>
        RoadTravelBridge.AddDestinations(port, entries.Select(e => e.Key).ToList(), entries.Select(e => e.Name).ToList(),
            entries.Select(e => e.Arrival).ToList(), entries.Select(e => e.Fare).ToList(), Approve);

    private static void Fail(string message)
    {
        if (_fromPort != null) AddToMap(_fromPort, new());
        Cancel();
        Show(message);
    }
    private static void Cancel() { _awaiting = _menu = ""; _proceed = null; _fromPort = null; _requestDeadline = 0; }
    private static string World => ZNet.instance?.GetWorldUID().ToString() ?? "";

    internal static void Update()
    {
        if (!ReferenceEquals(_session, ZNet.instance))
        {
            _session = ZNet.instance;
            Quotes.Clear(); Requests.Clear(); Names.Clear(); Cancel();
            _stops = new(); _scan = null; _nextScan = 0;
        }
        if (_requestDeadline > 0 && Time.unscaledTime > _requestDeadline)
            Fail("Road travel request timed out. No coins were taken.");
        ScanStops();
    }

    // Server: finds every wagon a few hundred sectors per frame, every 10 s, and sends them to every client.
    private static void ScanStops()
    {
        if (ZNet.instance == null || !ZNet.instance.IsServer() || ZDOMan.instance == null || !RoadTravelBridge.Available) return;
        if (_scan == null)
        {
            if (Time.unscaledTime < _nextScan) return;
            _scan = new(); _scanIndex = 0;
        }
        if (!ZDOMan.instance.GetAllZDOsWithPrefabIterative(RoadTravelPiece.StopPrefab, _scan, ref _scanIndex)) return;
        _stops = _scan; _scan = null; _nextScan = Time.unscaledTime + ScanInterval;
        foreach (ZDO stop in _stops) ZDOMan.instance.ForceSendZDO(stop.m_uid);
    }

    internal static void Show(string text)
    {
        LastResult = text; Player.m_localPlayer?.Message(MessageHud.MessageType.Center, text);
        PraetorisClientPlugin.Log.LogInfo(text);
    }
}
