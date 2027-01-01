using System.Globalization;
using System.Security.Claims;
using Microsoft.AspNetCore.Identity;

namespace LaraSharp.Auth;

public sealed class Auth<TUser> where TUser : Authenticatable
{
    private readonly SignInManager<TUser> _signIn;
    private readonly LoginThrottle _throttle;

    internal Auth(SignInManager<TUser> signIn, LoginThrottle throttle)
    {
        _signIn = signIn;
        _throttle = throttle;
    }

    private UserManager<TUser> Users
        => _signIn.UserManager;

    public bool Check()
        => CurrentScheme() is not null;

    public bool Guest()
        => !Check();

    public PersonalAccessToken? CurrentAccessToken()
        => ApiIdentity.CurrentToken(_signIn.Context);

    public ServiceAccount? CurrentServiceAccount()
        => ApiIdentity.CurrentServiceAccount(_signIn.Context);

    public async Task<IPrincipalIdentity?> IdentityAsync()
        => CurrentServiceAccount() is { } account ? account : await UserAsync();

    internal PrincipalId? CurrentPrincipalId()
    {
        if (CurrentServiceAccount() is { } account)
        {
            return new PrincipalId(account.Id, IsServiceAccount: true);
        }

        return Id() is long id ? new PrincipalId(id) : null;
    }

    public bool TokenCan(string ability)
        => ApiIdentity.TokenCan(_signIn.Context, ability);

    public bool TokenCant(string ability)
        => !TokenCan(ability);

    public long? Id()
    {
        if (ApplicationPrincipal() is not { } principal)
        {
            return null;
        }

        return long.TryParse(Users.GetUserId(principal), CultureInfo.InvariantCulture, out var id) ? id : null;
    }

    public Task<TUser?> UserAsync()
        => ApplicationPrincipal() is { } principal
            ? Users.GetUserAsync(principal)
            : Task.FromResult<TUser?>(null);

    public async Task<SignInResult> AttemptAsync(string email, string password, bool remember = false)
    {
        var user = await FindForAttemptAsync(email, password);

        return user is null
            ? SignInResult.Failed
            : await _signIn.PasswordSignInAsync(user, password, remember, lockoutOnFailure: true);
    }

    public async Task<bool> ValidateAsync(string email, string password)
    {
        var user = await FindForAttemptAsync(email, password);

        if (user is null)
        {
            return false;
        }

        var result = await _signIn.CheckPasswordSignInAsync(user, password, lockoutOnFailure: true);

        return result.Succeeded;
    }

    /// <summary>Signs in a trusted user without checking credentials or lockout.</summary>
    public Task LoginAsync(TUser user, bool remember = false)
        => _signIn.SignInAsync(user, remember);

    /// <summary>Signs in a trusted user ID without checking credentials or lockout.</summary>
    public async Task<bool> LoginUsingIdAsync(long id, bool remember = false)
    {
        var user = await Users.FindByIdAsync(id.ToString(CultureInfo.InvariantCulture));

        if (user is null)
        {
            return false;
        }

        await LoginAsync(user, remember);

        return true;
    }

    public async Task LogoutAsync()
    {
        await _signIn.SignOutAsync();
        _signIn.Context.User = new ClaimsPrincipal(new ClaimsIdentity());
    }

    private string? CurrentScheme()
    {
        if (CurrentAccessToken() is not null)
        {
            return ApiIdentity.TokenScheme;
        }

        return _signIn.IsSignedIn(_signIn.Context.User) ? _signIn.AuthenticationScheme : null;
    }

    private ClaimsPrincipal? ApplicationPrincipal()
    {
        if (CurrentServiceAccount() is not null || CurrentScheme() is not { } scheme)
        {
            return null;
        }

        var principal = _signIn.Context.User;

        if (!principal.Identities.Skip(1).Any())
        {
            return principal;
        }

        // Another scheme can supply a user ID before the application identity.
        var identities = principal.Identities.Where(identity => identity.AuthenticationType == scheme);

        return new ClaimsPrincipal(identities);
    }

    private Task<TUser?> FindForAttemptAsync(string email, string password)
    {
        if (string.IsNullOrWhiteSpace(email) || email.Length > Authenticatable.MaxEmailLength || string.IsNullOrEmpty(password))
        {
            return Task.FromResult<TUser?>(null);
        }

        var login = email.Trim();
        var normalizedEmail = Users.NormalizeEmail(login)!;

        return _throttle.TryAcquire(normalizedEmail, _signIn.Context.Connection.RemoteIpAddress)
            ? Users.FindByEmailAsync(login)
            : Task.FromResult<TUser?>(null);
    }
}
