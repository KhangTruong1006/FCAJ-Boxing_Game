using System;
using System.Runtime.InteropServices;
using System.Text;
using UnityEngine;
using Auth = MatchmakingStrings.Auth;

// Stores authentication received from the existing browser/Lambda flow.
// JWT decoding here extracts identity only. API Gateway validates the token.
internal sealed class MatchmakingAuthSession
{
    [Serializable]
    private class BrowserAuthSession
    {
        public string accessToken;
        public string username;
        public int expiresIn;
    }

    [Serializable]
    private class JwtPayload { public string sub; }

    public string AccessToken { get; private set; }
    public string Username { get; private set; }
    public string PlayerId { get; private set; }
    private float expiresAt;

    public bool IsExpired => string.IsNullOrEmpty(AccessToken) ||
                             Time.realtimeSinceStartup >= expiresAt;

    public bool TryReceive(string json)
    {
        var received = MmJson.Parse<BrowserAuthSession>(json);
        if (received == null || string.IsNullOrEmpty(received.accessToken) || received.expiresIn <= 0)
        {
            Debug.LogWarning(Auth.InvalidSession);
            return false;
        }

        string playerId = ReadPlayerId(received.accessToken);
        if (string.IsNullOrEmpty(playerId))
        {
            Debug.LogWarning(Auth.MissingIdentity);
            return false;
        }

        // Reject account switches, including during an active match.
        if (!string.IsNullOrEmpty(PlayerId) && PlayerId != playerId)
        {
            Debug.LogWarning(Auth.UnexpectedIdentity);
            return false;
        }

        AccessToken = received.accessToken;
        Username = received.username;
        PlayerId = playerId;
        expiresAt = Time.realtimeSinceStartup + received.expiresIn;
        Debug.Log(Auth.SessionReceived);
        return true;
    }

    public void Clear()
    {
        AccessToken = Username = PlayerId = null;
        expiresAt = 0f;
    }

    public static void LogoutBrowser()
    {
#if UNITY_WEBGL && !UNITY_EDITOR
        CognitoLogout();
#endif
    }

#if UNITY_WEBGL && !UNITY_EDITOR
    [DllImport(Auth.BrowserLibrary)]
    private static extern void CognitoLogout();
#endif

    private static string ReadPlayerId(string jwt)
    {
        try
        {
            string part = jwt.Split('.')[1].Replace('-', '+').Replace('_', '/');
            part = part.PadRight(part.Length + (4 - part.Length % 4) % 4, '=');
            string json = Encoding.UTF8.GetString(Convert.FromBase64String(part));
            return MmJson.Parse<JwtPayload>(json)?.sub;
        }
        catch (Exception e)
        {
            Debug.LogError(Auth.JwtError(e.Message));
            return null;
        }
    }
}
