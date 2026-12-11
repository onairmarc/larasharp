using Microsoft.AspNetCore.Builder;

namespace Laravel.Foundation;

public sealed class ApplicationOptions
{
    private readonly IReadOnlyList<string> _args;

    public ApplicationOptions(string[] args)
    {
        ArgumentNullException.ThrowIfNull(args);
        _args = Array.AsReadOnly((string[])args.Clone());
    }

    public IReadOnlyList<string> Args => _args;
    public string? ApplicationName { get; init; }
    public string? EnvironmentName { get; init; }
    public string? ContentRootPath { get; init; }
    public string? WebRootPath { get; init; }

    internal ApplicationOptions WithArgs(string[] args) => new(args)
    {
        ApplicationName = ApplicationName,
        EnvironmentName = EnvironmentName,
        ContentRootPath = ContentRootPath,
        WebRootPath = WebRootPath,
    };

    internal WebApplicationOptions ToWebApplicationOptions() => new()
    {
        Args = [.. _args],
        ApplicationName = ApplicationName,
        EnvironmentName = EnvironmentName,
        ContentRootPath = ContentRootPath,
        WebRootPath = WebRootPath,
    };
}
