namespace Laravel.Auth;

public sealed class BrowserAuthOptions
{
    public string? LoginPath { get; set; }
    public string AuthenticatedPath { get; set; } = "/";
    public TimeSpan SessionLifetime { get; set; } = TimeSpan.FromMinutes(120);
    public TimeSpan RememberLifetime { get; set; } = TimeSpan.FromDays(400);
}
