using System;
using System.Collections;
using System.IO;
using UnityEngine;
using UnityEngine.Networking;
using Api = MatchmakingStrings.Api;
using Server = MatchmakingStrings.Server;

// Runtime identity and secret resolution. No server credentials in Unity assets.
internal sealed class ServerIdentity
{
    public string Id { get; private set; }
    public string Ip { get; private set; }
    public string Host { get; private set; }
    public ushort Port { get; }

    public ServerIdentity(ushort port) => Port = port;

    public IEnumerator Resolve()
    {
        Id = CommandLineArgs.ReadValue(Server.ServerIdArg);
        Ip = CommandLineArgs.ReadValue(Server.PublicIpArg);
        Host = CommandLineArgs.ReadValue(Server.PublicHostArg);

        bool onCloud = !Application.isEditor && Application.platform == RuntimePlatform.LinuxServer;
        if (onCloud && (Id == null || Ip == null || Host == null))
        {
            string token = null;
            using (var request = MmJson.Request(Api.Put, Server.MetadataTokenUrl, null))
            {
                request.timeout = MatchmakingConfig.MetadataTimeoutSec;
                request.SetRequestHeader(Server.MetadataTtlHeader, Server.MetadataTtl);
                yield return request.SendWebRequest();
                if (request.result == UnityWebRequest.Result.Success)
                    token = request.downloadHandler.text;
            }
            if (!string.IsNullOrEmpty(token))
            {
                if (Id == null) yield return ReadMetadata(Server.InstanceId, token, value => Id = value);
                if (Ip == null) yield return ReadMetadata(Server.PublicIpv4, token, value => Ip = value);
                if (Host == null) yield return ReadMetadata(Server.PublicHostname, token, value => Host = value);
            }
        }

        if (string.IsNullOrEmpty(Id)) Id = Server.DefaultId(Environment.MachineName, Port);
        if (string.IsNullOrEmpty(Ip)) Ip = MatchmakingStrings.Config.LocalAddress;
    }

    private static IEnumerator ReadMetadata(string path, string token, Action<string> done)
    {
        using (var request = MmJson.Request(Api.Get, Server.MetadataBaseUrl + path, null))
        {
            request.timeout = MatchmakingConfig.MetadataTimeoutSec;
            request.SetRequestHeader(Server.MetadataTokenHeader, token);
            yield return request.SendWebRequest();
            if (request.result == UnityWebRequest.Result.Success)
                done(request.downloadHandler.text.Trim());
        }
    }

    public static string ReadServerKey()
    {
        string key = CommandLineArgs.ReadValue(Server.ServerKeyArg);
        if (string.IsNullOrEmpty(key))
            key = Environment.GetEnvironmentVariable(Server.KeyEnvironmentVariable);

        if (string.IsNullOrEmpty(key))
        {
            try
            {
                string file = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile),
                    Server.KeyFileName);
                if (File.Exists(file)) key = File.ReadAllText(file);
            }
            catch (Exception) { /* Treat unreadable file as missing credentials. */ }
        }

        return key?.Trim();
    }
}
