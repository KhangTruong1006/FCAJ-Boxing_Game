using System;
using System.Globalization;
using System.Text;
using UnityEngine;
using UnityEngine.Networking;

// JSON helpers preserve explicit null values expected by the Lambda endpoints.
public static class MmJson
{
    public static string Str(string value)
    {
        if (value == null) return MatchmakingStrings.Json.Null;
        var sb = new StringBuilder(value.Length + 2);
        sb.Append('"');
        foreach (char c in value)
        {
            switch (c)
            {
                case '"': sb.Append("\\\""); break;
                case '\\': sb.Append("\\\\"); break;
                case '\n': sb.Append("\\n"); break;
                case '\r': sb.Append("\\r"); break;
                case '\t': sb.Append("\\t"); break;
                default:
                    if (c < 0x20)
                        sb.Append(MatchmakingStrings.Json.UnicodeEscape)
                          .Append(((int)c).ToString(MatchmakingStrings.Json.HexFormat));
                    else sb.Append(c);
                    break;
            }
        }
        return sb.Append('"').ToString();
    }

    public static string Num(float value) =>
        value.ToString(MatchmakingStrings.Json.NumberFormat, CultureInfo.InvariantCulture);

    // Values must already be encoded using Str, Num, Integer or Obj.
    public static string Obj(params (string key, string jsonValue)[] fields)
    {
        var sb = new StringBuilder().Append('{');
        for (int i = 0; i < fields.Length; i++)
        {
            if (i > 0) sb.Append(',');
            sb.Append(Str(fields[i].key)).Append(':').Append(fields[i].jsonValue);
        }
        return sb.Append('}').ToString();
    }

    public static string Integer(int value) => value.ToString(CultureInfo.InvariantCulture);

    public static T Parse<T>(string text) where T : class
    {
        if (string.IsNullOrEmpty(text)) return null;
        try { return JsonUtility.FromJson<T>(text); }
        catch (Exception) { return null; }
    }

    // Kept for backwards compatibility with any external callers.
    public static UnityWebRequest Request(string method, string url, string jsonBody,
        string contentType = MatchmakingStrings.Api.JsonContentType)
    {
        var request = new UnityWebRequest(url, method)
        {
            downloadHandler = new DownloadHandlerBuffer(),
            timeout = MatchmakingConfig.RequestTimeoutSec
        };
        if (jsonBody != null)
        {
            request.uploadHandler = new UploadHandlerRaw(Encoding.UTF8.GetBytes(jsonBody));
            request.SetRequestHeader(MatchmakingStrings.Api.ContentType, contentType);
        }
        return request;
    }
}
