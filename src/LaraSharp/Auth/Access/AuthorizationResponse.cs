using Microsoft.AspNetCore.Http;

namespace LaraSharp.Auth.Access;

public sealed record AuthorizationResponse
{
    private AuthorizationResponse(int statusCode, string? message)
    {
        StatusCode = statusCode;
        Message = message;
    }

    public int StatusCode { get; }
    public string? Message { get; }

    public bool Allowed
        => StatusCode == StatusCodes.Status200OK;

    public bool Denied
        => !Allowed;

    public static AuthorizationResponse Allow(string? message = null)
        => new(StatusCodes.Status200OK, message);
    public static AuthorizationResponse Deny(string? message = null)
        => new(StatusCodes.Status403Forbidden, message);
    public static AuthorizationResponse DenyAsNotFound(string? message = null)
        => new(StatusCodes.Status404NotFound, message);

    public AuthorizationResponse Authorize()
        => Allowed ? this : throw new AuthorizationException(this);

    public static implicit operator AuthorizationResponse(bool allowed)
        => allowed ? Allow() : Deny();
}

public sealed class AuthorizationException(AuthorizationResponse response)
    : Exception(response.Message ?? "This action is unauthorized.")
{
    public int StatusCode { get; } = response.StatusCode;
}