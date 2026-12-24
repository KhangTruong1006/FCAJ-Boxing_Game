using System;
using Unity.Netcode.Transports.UTP;
using UnityEngine;
using Config = MatchmakingStrings.Config;
using Server = MatchmakingStrings.Server;
using Messages = MatchmakingStrings.Network;

// Direct WebSocket vs encrypted CloudFront WebSocket transport setup.
internal static class MatchTransport
{
    public static void ConfigureBase(UnityTransport transport)
    {
        transport.UseWebSockets = true;
        transport.UseEncryption = false;
        transport.MaxPacketQueueSize = MatchmakingConfig.MaxPacketQueueSize;
    }

    public static ushort ResolveServerPort(ushort defaultPort)
    {
        string arg = CommandLineArgs.ReadValue(Server.PortArg);
        return ushort.TryParse(arg, out ushort port) && port != 0 ? port : defaultPort;
    }

    public static void ConfigureServer(UnityTransport transport, ushort port)
    {
        transport.SetConnectionData(Config.ListenAddress, port, Config.ListenAddress);
        transport.ConnectionData.WebSocketPath = MatchmakingConfig.GameWebSocketPath;
    }

    public static void ConfigureClient(UnityTransport transport, string ip, ushort port,
        string host, bool forceCloudFront)
    {
        bool viaCloudFront = !string.IsNullOrEmpty(host) && ShouldUseCloudFront(forceCloudFront);

        if (viaCloudFront)
        {
            transport.SetConnectionData(true, MatchmakingConfig.CloudFrontDomain, MatchmakingConfig.CloudFrontPort);
            transport.ConnectionData.WebSocketPath = Messages.CloudFrontPath(host, port);
            transport.UseEncryption = true;
            transport.SetClientSecrets(MatchmakingConfig.CloudFrontDomain);
            Debug.Log(Messages.JoiningCloudFront(transport.ConnectionData.WebSocketPath));
        }
        else
        {
            transport.SetConnectionData(true, ip, port);
            transport.ConnectionData.WebSocketPath = MatchmakingConfig.GameWebSocketPath;
            transport.UseEncryption = false;
            Debug.Log(Messages.JoiningDirectly(ip, port));
        }
    }

    private static bool ShouldUseCloudFront(bool forceCloudFront)
    {
        if (forceCloudFront || CommandLineArgs.HasFlag(Server.CloudFrontArg)) return true;
        string url = Application.absoluteURL;
        return !string.IsNullOrEmpty(url) && url.StartsWith(Config.HttpsPrefix, StringComparison.OrdinalIgnoreCase);
    }
}
