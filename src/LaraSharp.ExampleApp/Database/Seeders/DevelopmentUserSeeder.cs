using LaraSharp.Auth;
using Microsoft.AspNetCore.Identity;
using Microsoft.Extensions.Options;

namespace LaraSharp.ExampleApp.Database.Seeders;

internal sealed class DevelopmentUserOptions
{
    public bool Enabled { get; set; }
    public string Email { get; set; } = "";
    public string Password { get; set; } = "";
}

internal sealed class DevelopmentUserSeeder(IServiceScopeFactory scopes, IOptions<DevelopmentUserOptions> options) : IHostedService
{
    public async Task StartAsync(CancellationToken cancellationToken)
    {
        var settings = options.Value;

        if (!settings.Enabled)
        {
            return;
        }

        if (string.IsNullOrWhiteSpace(settings.Email) || string.IsNullOrWhiteSpace(settings.Password))
        {
            throw new InvalidOperationException("Set DevelopmentUser:Email and DevelopmentUser:Password to create a development user.");
        }

        await using var scope = scopes.CreateAsyncScope();
        var users = scope.ServiceProvider.GetRequiredService<UserManager<User>>();

        if (await users.FindByEmailAsync(settings.Email) is not null)
        {
            return;
        }

        var result = await users.CreateAsync(new User { Email = settings.Email }, settings.Password);

        if (!result.Succeeded)
        {
            throw new InvalidOperationException($"Could not create the development user: {string.Join(", ", result.Errors.Select(error => error.Code))}.");
        }
    }

    public Task StopAsync(CancellationToken cancellationToken)
        => Task.CompletedTask;
}
