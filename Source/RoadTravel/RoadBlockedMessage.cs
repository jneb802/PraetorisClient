using System;

namespace PraetorisClient.RoadTravel;

/// <summary>
/// The player's message when ruined bridges cut every road from a road travel wagon or a port. It names the destination
/// and says where the nearest ruined bridge is only when the player knows the route's port and the nearest ruined bridge
/// lies on the player's explored map; otherwise it says only how many ruined bridges cut the road and whether they are
/// being repaired.
/// </summary>
internal static class RoadBlockedMessage
{
    /// <summary>One blocked route, as the client judges it.</summary>
    internal sealed class Route
    {
        /// <summary>The destination's name in the message.</summary>
        internal string Target = "";
        internal int Bridges, Claimed;
        /// <summary>The player knows the route's port: the destination port from a wagon; always from a port, whose
        /// message names no port.</summary>
        internal bool PortKnown;
        /// <summary>The nearest ruined bridge lies on the player's explored map.</summary>
        internal bool BridgeExplored;
        /// <summary>The nearest ruined bridge's offset east and north from the wagon or port, in metres.</summary>
        internal float BridgeEast, BridgeNorth;
    }

    /// <summary>The blocked route as the server sends it, after the general message of its "error" reply.</summary>
    internal sealed class Sent
    {
        /// <summary>The destination port's PortGUID from a wagon; empty from a port, whose message names no port.</summary>
        internal string Port = "";
        internal string Target = "";
        internal int Bridges, Claimed;
        /// <summary>The server found the nearest ruined bridge's centre.</summary>
        internal bool Located;
        internal float OriginX, OriginZ, BridgeX, BridgeZ;
    }

    /// <summary>What the route's fields are written to and read from: a ZPackage in the game.</summary>
    internal interface IWire
    {
        void Write(string value);
        void Write(int value);
        void Write(bool value);
        void Write(float value);
        string ReadString();
        int ReadInt();
        bool ReadBool();
        float ReadSingle();
    }

    internal static void Write(IWire wire, Sent route)
    {
        wire.Write(route.Port); wire.Write(route.Target);
        wire.Write(route.Bridges); wire.Write(route.Claimed);
        wire.Write(route.Located);
        wire.Write(route.OriginX); wire.Write(route.OriginZ); wire.Write(route.BridgeX); wire.Write(route.BridgeZ);
    }

    /// <summary>Reads a route <see cref="Write"/> wrote; throws <see cref="ArgumentException"/> for impossible counts.</summary>
    internal static Sent Read(IWire wire)
    {
        Sent route = new()
        {
            Port = wire.ReadString(), Target = wire.ReadString(),
            Bridges = wire.ReadInt(), Claimed = wire.ReadInt(),
            Located = wire.ReadBool(),
            OriginX = wire.ReadSingle(), OriginZ = wire.ReadSingle(), BridgeX = wire.ReadSingle(), BridgeZ = wire.ReadSingle()
        };
        if (route.Bridges < 1 || route.Claimed < 0 || route.Claimed > route.Bridges)
            throw new ArgumentException("Invalid blocked route");
        return route;
    }

    /// <summary>
    /// The client's judgement of a sent route: <paramref name="knownPort"/> is asked about the destination port only (a
    /// route from a port names none), <paramref name="explored"/> about the nearest ruined bridge's x and z only when the
    /// server located it.
    /// </summary>
    internal static Route Judge(Sent sent, Func<string, bool> knownPort, Func<float, float, bool> explored) => new()
    {
        Target = sent.Target, Bridges = sent.Bridges, Claimed = sent.Claimed,
        PortKnown = sent.Port.Length == 0 || knownPort(sent.Port),
        BridgeExplored = sent.Located && explored(sent.BridgeX, sent.BridgeZ),
        BridgeEast = sent.BridgeX - sent.OriginX, BridgeNorth = sent.BridgeZ - sent.OriginZ
    };

    private static readonly string[] CompassPoints =
        { "north", "northeast", "east", "southeast", "south", "southwest", "west", "northwest" };

    /// <summary>
    /// The message for the best blocked route: named, with its nearest ruined bridge described by
    /// <paramref name="placeName"/> (a place name, or empty) or else by distance and compass direction, when the player may
    /// hear about it; else general.
    /// </summary>
    internal static string Describe(Route route, Func<Route, string>? placeName = null)
    {
        if (!route.PortKnown || !route.BridgeExplored)
            return Compose("The road", route.Bridges, route.Claimed, "");
        string place = placeName?.Invoke(route) ?? "";
        string where = place.Trim().Length > 0 ? "near " + place : Direction(route.BridgeEast, route.BridgeNorth);
        return Compose("The road to " + route.Target, route.Bridges, route.Claimed, where);
    }

    private static string Compose(string road, int count, int claimed, string where)
    {
        string cut = road + " is cut by ";
        if (count <= 1)
            return cut + "a ruined bridge" + (where.Length > 0 ? " " + where : "") +
                (claimed >= 1 ? " that is being repaired." : " — repair it to restore wagon travel.");
        return cut + count + " ruined bridges" + (where.Length > 0 ? " (nearest " + where + ")" : "") +
            (claimed >= count ? ", all being repaired."
                : claimed == 0 ? " — repair them to restore wagon travel."
                : "; " + claimed + (claimed == 1 ? " is" : " are") + " being repaired — repair the others to restore wagon travel.");
    }

    /// <summary>"nearby", or the distance to the nearest 10 m and the compass point of an offset east and north.</summary>
    internal static string Direction(float east, float north)
    {
        double distance = Math.Sqrt(east * east + north * north);
        if (distance < 10) return "nearby";
        int meters = Math.Max(10, (int)Math.Round(distance / 10) * 10);
        double bearing = Math.Atan2(east, north) * 180 / Math.PI;
        if (bearing < 0) bearing += 360;
        int sector = (int)Math.Floor((bearing + 22.5) / 45) % 8;
        return $"about {meters} m {CompassPoints[sector]}";
    }
}
