using System;
using System.Globalization;
using System.Text;
using UnityEngine;
using UnityEngine.Networking;

// Cấu hình matchmaking trên AWS (ap-southeast-1).
// API URL và Cognito App Client ID là thông tin công khai (bản WebGL nào cũng lộ ra), KHÔNG phải bí mật.
// Server key thì là bí mật: KHÔNG ghi vào đây, xem ServerAgent.cs.
public static class MatchmakingConfig
{
    public const string ApiBaseUrl = "https://0qqxa72gw0.execute-api.ap-southeast-1.amazonaws.com";
    public const string CognitoRegion = "ap-southeast-1";
    public const string CognitoClientId = "jfv9mhpatlq22t7irt7j78su6";

    // Kết nối game qua CloudFront (wss): trang https → wss://CloudFrontDomain/ws/<public DNS server>.
    // CloudFront Function mm-ws-router đọc DNS trong đường dẫn, chuyển tới server đó (port 7777, path /ws).
    public const string CloudFrontDomain = "d2t9n26dud37kh.cloudfront.net";
    public const string GameWebSocketPath = "/ws"; // server nghe ở đường dẫn này

    public const float PollIntervalSec = 1.5f;      // client hỏi GET /match
    public const float FindMatchTimeoutSec = 180f;  // tìm quá 3 phút thì huỷ
    public const float HeartbeatIntervalSec = 10f;  // server báo còn sống
    public const float NoShowTimeoutSec = 30f;      // được giao trận mà 30 giây chưa đủ 2 người → NO_SHOW
    public const int RequestTimeoutSec = 10;
}

// Helper nhỏ: tự ghép JSON (JsonUtility không ghi được giá trị null) + tạo request.
public static class MmJson
{
    public static string Str(string s)
    {
        if (s == null)
        {
            return "null";
        }

        var sb = new StringBuilder(s.Length + 2);
        sb.Append('"');
        
        foreach (char c in s)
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
                    {
                        sb.Append("\\u").Append(((int)c).ToString("x4"));
                    }

                    else
                    {
                        sb.Append(c);
                    }

                    break;
            }
        }

        sb.Append('"');

        return sb.ToString();
    }

    public static string Num(float f) => f.ToString("0.##", CultureInfo.InvariantCulture);

    public static T Parse<T>(string text) where T : class
    {
        if (string.IsNullOrEmpty(text))
        {
            return null;
        }

        try 
        { 
            return JsonUtility.FromJson<T>(text); 
        }
        catch (Exception) 
        { 
            return null; 
        }
    }

    public static UnityWebRequest Request(string method, string url, string jsonBody, string contentType = "application/json")
    {
        var req = new UnityWebRequest(url, method)
        {
            downloadHandler = new DownloadHandlerBuffer(),
            timeout = MatchmakingConfig.RequestTimeoutSec,
        };

        if (jsonBody != null)
        {
            req.uploadHandler = new UploadHandlerRaw(Encoding.UTF8.GetBytes(jsonBody));
            req.SetRequestHeader("Content-Type", contentType);
        }

        return req;
    }
}

// Dữ liệu client gửi kèm khi nối vào game server (NetworkConfig.ConnectionData)
[Serializable]
public class MatchJoinPayload
{
    public string sub;
    public string matchToken;
}
