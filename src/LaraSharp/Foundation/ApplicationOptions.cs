using Microsoft.AspNetCore.Builder;

namespace LaraSharp.Foundation;

public sealed class ApplicationOptions
{
    public ApplicationOptions(string[] args)
    {
        ArgumentNullException.ThrowIfNull(args);
        Args = Array.AsReadOnly((string[])args.Clone());
    }

    public IReadOnlyList<string> Args { get; }

    public string? ApplicationName { get; init; }
    public string? EnvironmentName { get; init; }
    public string? ContentRootPath { get; init; }
    public string? WebRootPath { get; init; }

    internal WebApplicationOptions ToWebApplicationOptions()
        => new()
        {
            Args = [.. Args],
            ApplicationName = ApplicationName,
            EnvironmentName = EnvironmentName,
            ContentRootPath = ContentRootPath,
            WebRootPath = WebRootPath
        };
}