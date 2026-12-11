using System;
using System.Linq;
using System.Net;
using System.Net.Sockets;
using System.Text;
using System.Threading;
using UnityEngine;

namespace PraetorisClient.MainMenu
{
    internal enum ServerState
    {
        Checking,
        Online,
        Full,
        NoAnswer,
        Unknown
    }

    internal sealed class ServerStatusResult
    {
        internal ServerStatusResult(ServerState state, int players = 0, int maxPlayers = 0)
        {
            State = state;
            Players = players;
            MaxPlayers = maxPlayers;
        }

        internal ServerState State { get; }
        internal int Players { get; }
        internal int MaxPlayers { get; }
    }

    // Reads the player count with the Steam server query (A2S_INFO) that the dedicated server answers on its query port.
    internal static class ServerStatus
    {
        private const float RefreshSeconds = 30f;
        private const int TimeoutMilliseconds = 2500;
        private static readonly byte[] InfoRequest = new byte[] { 0xFF, 0xFF, 0xFF, 0xFF }
            .Concat(Encoding.ASCII.GetBytes("TSource Engine Query\0")).ToArray();
        private static ServerStatusResult _latest = new(ServerState.Checking);
        private static int _running;
        private static float _nextQueryTime;

        internal static ServerStatusResult Latest => _latest;

        internal static void Tick()
        {
            if (Time.unscaledTime < _nextQueryTime || Interlocked.CompareExchange(ref _running, 1, 0) != 0)
            {
                return;
            }

            _nextQueryTime = Time.unscaledTime + RefreshSeconds;
            ServerJoinDataDedicated server = new(MainMenuSettings.ServerAddress.Value);
            int queryPort = MainMenuSettings.StatusQueryPort.Value > 0 ? MainMenuSettings.StatusQueryPort.Value : server.m_port + 1;
            string host = server.m_host ?? "";
            ThreadPool.QueueUserWorkItem(_ =>
            {
                try
                {
                    _latest = Query(host, queryPort);
                }
                finally
                {
                    Interlocked.Exchange(ref _running, 0);
                }
            });
        }

        private static ServerStatusResult Query(string host, int port)
        {
            try
            {
                IPAddress address = IPAddress.TryParse(host, out IPAddress parsed)
                    ? parsed
                    : Dns.GetHostAddresses(host).First(item => item.AddressFamily == AddressFamily.InterNetwork);
                using UdpClient client = new(AddressFamily.InterNetwork);
                client.Client.ReceiveTimeout = TimeoutMilliseconds;
                IPEndPoint endPoint = new(address, port);
                for (int attempt = 0; attempt < 2; attempt++)
                {
                    try
                    {
                        return Parse(Exchange(client, endPoint));
                    }
                    catch (SocketException exception) when (exception.SocketErrorCode == SocketError.TimedOut)
                    {
                    }
                }

                return new ServerStatusResult(ServerState.NoAnswer);
            }
            catch (Exception exception)
            {
                PraetorisClientPlugin.Log.LogInfo("Praetoris server status check failed: " + exception.Message);
                return new ServerStatusResult(ServerState.Unknown);
            }
        }

        private static byte[] Exchange(UdpClient client, IPEndPoint endPoint)
        {
            client.Send(InfoRequest, InfoRequest.Length, endPoint);
            IPEndPoint from = new(IPAddress.Any, 0);
            byte[] reply = client.Receive(ref from);
            if (reply.Length >= 9 && reply[4] == 0x41)
            {
                // The server asks for its challenge number to be sent back with the request.
                byte[] request = new byte[InfoRequest.Length + 4];
                Buffer.BlockCopy(InfoRequest, 0, request, 0, InfoRequest.Length);
                Buffer.BlockCopy(reply, 5, request, InfoRequest.Length, 4);
                client.Send(request, request.Length, endPoint);
                reply = client.Receive(ref from);
            }

            return reply;
        }

        private static ServerStatusResult Parse(byte[] reply)
        {
            if (reply.Length < 6 || reply[4] != 0x49)
            {
                return new ServerStatusResult(ServerState.Unknown);
            }

            int index = 6;
            for (int field = 0; field < 4; field++)
            {
                index = Array.IndexOf(reply, (byte)0, index) + 1;
                if (index <= 0)
                {
                    return new ServerStatusResult(ServerState.Unknown);
                }
            }

            index += 2;
            if (index + 1 >= reply.Length)
            {
                return new ServerStatusResult(ServerState.Unknown);
            }

            int players = reply[index];
            int maxPlayers = reply[index + 1];
            ServerState state = maxPlayers > 0 && players >= maxPlayers ? ServerState.Full : ServerState.Online;
            return new ServerStatusResult(state, players, maxPlayers);
        }
    }
}
