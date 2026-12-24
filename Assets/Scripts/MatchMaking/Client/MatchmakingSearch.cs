using System.Collections;
using UnityEngine;
using Api = MatchmakingStrings.Api;
using Menu = MatchmakingStrings.Menu;
using MatchResponse = MatchmakingClient.MatchResponse;

// Owns the matchmaking ticket workflow. The MonoBehaviour owns its coroutine
// and state, allowing the browser and Inspector entry points to remain unchanged.
internal sealed class MatchmakingSearch
{
    private readonly MatchmakingClient client;
    public MatchmakingSearch(MatchmakingClient client) => this.client = client;

    public IEnumerator Find()
    {
        MmApiResponse response = null;
        yield return MatchmakingApi.Match(Api.Post, client.AccessToken, r => response = r);
        if (CheckExpired(response)) 
        { 
            yield break; 
        }

        var match = response.Parse<MatchResponse>();

        if (response.Code != 200 && response.Code != 409)
        {
            client.FinishSearch(Menu.CannotStart(response.Describe(match?.message)));
            yield break;
        }

        if (TryConnect(match)) 
        { 
            yield break; 
        }

        float start = Time.realtimeSinceStartup;
        int networkErrors = 0;
        while (Time.realtimeSinceStartup - start < MatchmakingConfig.FindMatchTimeoutSec)
        {
            yield return new WaitForSecondsRealtime(MatchmakingConfig.PollIntervalSec);

            client.SetSearchStatus(Menu.SearchTime(Mathf.FloorToInt(Time.realtimeSinceStartup - client.SearchStartedAt)));

            yield return MatchmakingApi.Match(Api.Get, client.AccessToken, r => response = r);
            
            if (CheckExpired(response)) 
            { 
                yield break;          
            }

            if (response.Code == 0 || response.Code >= 500)
            {
                if (++networkErrors >= MatchmakingConfig.MaxConsecutiveNetworkErrors)
                {
                    client.FinishSearch(Menu.NetworkProblem(response.Describe()));
                    yield break;
                }
                continue;
            }

            networkErrors = 0;
            match = response.Parse<MatchResponse>();

            if (TryConnect(match)) 
            { 
                yield break; 
            }

            if (match?.status == Api.Waiting) 
            { 
                continue; 
            }

            client.FinishSearch(Menu.SearchStopped(match?.status ?? response.Describe(match?.message)));

            yield break;
        }

        // Timeout and manual cancellation use the same DELETE workflow.
        client.BeginCancellation();
        yield return Cancel(Menu.Timeout);
    }

    public IEnumerator Cancel(string successMessage)
    {
        MmApiResponse response = null;

        yield return MatchmakingApi.Match(Api.Delete, client.AccessToken, r => response = r);

        if (CheckExpired(response)) 
        { 
            yield break; 
        }

        var match = response.Parse<MatchResponse>();
        // Assignment may occur at the same moment as cancellation.
        if (response.Code == 409 && match?.status == Api.Matched)
        {
            yield return MatchmakingApi.Match(Api.Get, client.AccessToken, r => response = r);

            if (CheckExpired(response)) 
            { 
                yield break; 
            }

            match = response.Parse<MatchResponse>();
            if (TryConnect(match)) yield break;
        }

        bool success = response.Code >= 200 && response.Code < 300 && match?.status != Api.Matched && match?.status != Api.Waiting;

        client.FinishSearch(success ? successMessage : Menu.CancelFailed(response.Describe(match?.message)));
    }

    private bool CheckExpired(MmApiResponse response)
    {
        if (response.Code != 401) 
        { 
            return false; 
        }

        client.SessionExpired();

        return true;
    }

    private bool TryConnect(MatchResponse match)
    {
        if (match?.status != Api.Matched) 
        { 
            return false; 
        }
        client.ConnectToMatch(match);
        return true;
    }
}
