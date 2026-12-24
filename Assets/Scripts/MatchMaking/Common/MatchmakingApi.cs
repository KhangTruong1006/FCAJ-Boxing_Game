using System;
using System.Collections;
using UnityEngine;
using Api = MatchmakingStrings.Api;

// Both client and server share one request implementation.
internal sealed class MmApiResponse
{
    public long Code { get; }
    public string Text { get; }
    public string Error { get; }

    public MmApiResponse(long code, string text, string error)
    {
        Code = code;
        Text = text;
        Error = error;
    }

    public T Parse<T>() where T : class => MmJson.Parse<T>(Text);

    public string Describe(string message = null) =>
        Code == 0 ? (Error ?? Api.NoResponse) : Api.Http(Code, message);
}

internal static class MatchmakingApi
{
    public static IEnumerator Match(string method, string accessToken, Action<MmApiResponse> done)
    {
        return Send(method, MatchmakingConfig.ApiBaseUrl + Api.MatchRoute,
            method == Api.Post ? Api.EmptyObject : null,
            Api.Authorization, Api.Bearer + accessToken, done);
    }

    public static IEnumerator Server(string action, string key, string body, Action<MmApiResponse> done)
    {
        return Send(Api.Post, MatchmakingConfig.ApiBaseUrl + Api.ServerRoute + action, body, Api.ServerKeyHeader, key, done);
    }

    private static IEnumerator Send(string method, string url, string body, string header,
        string value, Action<MmApiResponse> done)
    {
        using (var request = MmJson.Request(method, url, body))
        {
            request.SetRequestHeader(header, value);

            yield return request.SendWebRequest();

            done(new MmApiResponse(request.responseCode, request.downloadHandler.text, request.error));
        }
    }
}
