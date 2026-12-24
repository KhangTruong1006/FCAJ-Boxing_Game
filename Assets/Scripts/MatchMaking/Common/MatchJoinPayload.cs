using System;

// JSON field names are the existing connection-approval wire contract.
[Serializable]
public class MatchJoinPayload
{
    public string sub;
    public string matchToken;
}
