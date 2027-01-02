using System.Collections.Generic;
using PraetorisClient.RoadTravel;
using Xunit;

namespace PraetorisClient.Tests
{
    public class RoadBlockedMessageTests
    {
        private const string General = "The road is cut by a ruined bridge — repair it to restore wagon travel.";

        /// <summary>A route to Hidden Cove, cut by one ruined bridge about 300 m northeast of the wagon.</summary>
        private static RoadBlockedMessage.Route Cove(bool portKnown, bool bridgeExplored) => new()
        {
            Target = "Hidden Cove", Bridges = 1, Claimed = 0, PortKnown = portKnown, BridgeExplored = bridgeExplored,
            BridgeEast = 212f, BridgeNorth = 212f
        };

        [Fact]
        public void UnknownPortGetsTheGeneralMessage()
        {
            string message = RoadBlockedMessage.Describe(Cove(portKnown: false, bridgeExplored: true), _ => "Seidstrand");

            Assert.Equal(General, message);
        }

        [Fact]
        public void KnownPortWithAnUnexploredBridgeGetsTheGeneralMessage()
        {
            string message = RoadBlockedMessage.Describe(Cove(portKnown: true, bridgeExplored: false), _ => "Seidstrand");

            Assert.Equal(General, message);
        }

        [Fact]
        public void KnownPortAndExploredBridgeNameThePortAndTheBridgeDirection()
        {
            string message = RoadBlockedMessage.Describe(Cove(portKnown: true, bridgeExplored: true));

            Assert.Equal("The road to Hidden Cove is cut by a ruined bridge about 300 m northeast — repair it to restore wagon travel.", message);
        }

        [Fact]
        public void KnownPortAndExploredBridgeUseThePlaceNameWhenThereIsOne()
        {
            string message = RoadBlockedMessage.Describe(Cove(portKnown: true, bridgeExplored: true), _ => "Seidstrand");

            Assert.Equal("The road to Hidden Cove is cut by a ruined bridge near Seidstrand — repair it to restore wagon travel.", message);
        }

        [Fact]
        public void ANamedMessageCountsTheRepairsUnderWay()
        {
            RoadBlockedMessage.Route known = new()
            {
                Target = "Old Harbour", Bridges = 2, Claimed = 1, PortKnown = true, BridgeExplored = true,
                BridgeEast = -500f, BridgeNorth = 0f
            };

            Assert.Equal("The road to Old Harbour is cut by 2 ruined bridges (nearest about 500 m west); 1 is being repaired — " +
                "repair the others to restore wagon travel.", RoadBlockedMessage.Describe(known));
        }

        /// <summary>The fields in the order written, as a ZPackage keeps them.</summary>
        private sealed class QueueWire : RoadBlockedMessage.IWire
        {
            internal readonly Queue<object> Fields = new();
            public void Write(string value) => Fields.Enqueue(value);
            public void Write(int value) => Fields.Enqueue(value);
            public void Write(bool value) => Fields.Enqueue(value);
            public void Write(float value) => Fields.Enqueue(value);
            public string ReadString() => (string)Fields.Dequeue();
            public int ReadInt() => (int)Fields.Dequeue();
            public bool ReadBool() => (bool)Fields.Dequeue();
            public float ReadSingle() => (float)Fields.Dequeue();
        }

        private static RoadBlockedMessage.Sent SentCove(string port) => new()
        {
            Port = port, Target = "Hidden Cove", Bridges = 2, Claimed = 1, Located = true,
            OriginX = 100f, OriginZ = -50f, BridgeX = 312f, BridgeZ = 162f
        };

        [Fact]
        public void ASentRouteReadsBackFieldForField()
        {
            QueueWire wire = new();
            RoadBlockedMessage.Write(wire, SentCove("cove-guid"));

            RoadBlockedMessage.Sent read = RoadBlockedMessage.Read(wire);

            Assert.Equal(("cove-guid", "Hidden Cove", 2, 1, true), (read.Port, read.Target, read.Bridges, read.Claimed, read.Located));
            Assert.Equal((100f, -50f, 312f, 162f), (read.OriginX, read.OriginZ, read.BridgeX, read.BridgeZ));
            Assert.Empty(wire.Fields);
        }

        [Theory]
        [InlineData(0, 0)]
        [InlineData(2, 3)]
        [InlineData(2, -1)]
        public void AnImpossibleSentRouteIsRefused(int bridges, int claimed)
        {
            QueueWire wire = new();
            RoadBlockedMessage.Sent bad = SentCove("cove-guid");
            bad.Bridges = bridges; bad.Claimed = claimed;
            RoadBlockedMessage.Write(wire, bad);

            Assert.Throws<System.ArgumentException>(() => RoadBlockedMessage.Read(wire));
        }

        [Fact]
        public void JudgingAsksAboutTheDestinationPortAndTheBridgeItself()
        {
            string? asked = null; (float, float)? at = null;

            RoadBlockedMessage.Route route = RoadBlockedMessage.Judge(SentCove("cove-guid"),
                port => { asked = port; return true; }, (x, z) => { at = (x, z); return true; });

            Assert.Equal("cove-guid", asked);
            Assert.Equal((312f, 162f), at);
            Assert.True(route.PortKnown && route.BridgeExplored);
            Assert.Equal((212f, 212f), (route.BridgeEast, route.BridgeNorth));
        }

        [Fact]
        public void FromAPortNoPortIsAskedAboutAndTheExploredBridgeIsDescribed()
        {
            RoadBlockedMessage.Sent fromPort = SentCove("");
            fromPort.Target = "a road travel wagon"; fromPort.Bridges = 1; fromPort.Claimed = 0;

            RoadBlockedMessage.Route route = RoadBlockedMessage.Judge(fromPort, _ => throw new System.InvalidOperationException(), (_, _) => true);

            Assert.Equal("The road to a road travel wagon is cut by a ruined bridge about 300 m northeast — repair it to restore wagon travel.",
                RoadBlockedMessage.Describe(route));
        }

        [Fact]
        public void AnUnlocatedBridgeIsNeverExplored()
        {
            RoadBlockedMessage.Sent sent = SentCove("cove-guid");
            sent.Located = false;

            Assert.False(RoadBlockedMessage.Judge(sent, _ => true, (_, _) => true).BridgeExplored);
        }

        [Fact]
        public void TheGeneralMessageKeepsTheBestRoutesBridgeCountAndRepairs()
        {
            RoadBlockedMessage.Route best = new() { Target = "Hidden Cove", Bridges = 3, Claimed = 3, BridgeEast = 40f };

            Assert.Equal("The road is cut by 3 ruined bridges, all being repaired.", RoadBlockedMessage.Describe(best));
        }

        [Theory]
        [InlineData(0f, 5f, "nearby")]
        [InlineData(0f, 100f, "about 100 m north")]
        [InlineData(0f, -1234f, "about 1230 m south")]
        [InlineData(-70.7f, -70.7f, "about 100 m southwest")]
        public void DirectionIsDistanceAndCompassPoint(float east, float north, string expected) =>
            Assert.Equal(expected, RoadBlockedMessage.Direction(east, north));
    }
}
