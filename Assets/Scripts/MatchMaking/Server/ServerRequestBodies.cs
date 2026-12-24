using UnityEngine;
using Json = MatchmakingStrings.Json;

// Central JSON request contracts for register, heartbeat and result.
internal static class ServerRequestBodies
{
    public static string Register(ServerIdentity identity) =>
        MmJson.Obj(
            (Json.ServerId, MmJson.Str(identity.Id)),
            (Json.Ip, MmJson.Str(identity.Ip)),
            (Json.Port, MmJson.Integer(identity.Port)),
            (Json.Host, MmJson.Str(identity.Host)),
            (Json.BuildVersion, MmJson.Str(Application.version)));

    public static string Heartbeat(string serverId) =>
        MmJson.Obj((Json.ServerId, MmJson.Str(serverId)));

    public static string Result(string serverId, string matchId, string winner, string reason,
        float durationSec, float health1, float health2)
    {
        var fields = new System.Collections.Generic.List<(string key, string jsonValue)>
        {
            (Json.ServerId, MmJson.Str(serverId)),
            (Json.MatchId, MmJson.Str(matchId)),
            (Json.Winner, MmJson.Str(winner)),
            (Json.Reason, MmJson.Str(reason)),
            (Json.DurationSec, MmJson.Integer(Mathf.RoundToInt(durationSec)))
        };
        if (health1 >= 0f)
            fields.Add((Json.Health, MmJson.Obj((Json.P1, MmJson.Num(health1)), (Json.P2, MmJson.Num(health2)))));
        return MmJson.Obj(fields.ToArray());
    }
}
