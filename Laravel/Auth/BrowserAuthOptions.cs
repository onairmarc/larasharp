namespace Laravel.Auth;

public sealed class BrowserAuthOptions
{
    public bool RegisterMigrations { get; set; } = true;
    public string? LoginPath { get; set; }
    public string AuthenticatedPath { get; set; } = "/";
    public TimeSpan SessionLifetime { get; set; } = TimeSpan.FromMinutes(120);
    public TimeSpan RememberLifetime { get; set; } = TimeSpan.FromDays(400);
}
