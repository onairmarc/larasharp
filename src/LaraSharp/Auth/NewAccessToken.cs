using System.Text.Json.Serialization;

namespace LaraSharp.Auth;

public sealed class NewAccessToken
{
    internal NewAccessToken(PersonalAccessToken accessToken, string plainTextToken)
    {
        AccessToken = accessToken;
        PlainTextToken = plainTextToken;
    }

    public PersonalAccessToken AccessToken { get; }

    /// <summary>Return this credential to the caller once. Only its hash is stored.</summary>
    [JsonIgnore]
    public string PlainTextToken { get; }
}
