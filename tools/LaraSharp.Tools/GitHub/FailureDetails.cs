using Octokit;

namespace LaraSharp.Tools.GitHub;

internal static class FailureDetails
{
    public static int? HttpStatus(Exception exception)
    {
        for (Exception? current = exception; current is not null; current = current.InnerException)
        {
            if (current is ApiException api) return (int)api.StatusCode;
            if (current is HttpRequestException { StatusCode: { } status }) return (int)status;
        }

        return null;
    }
}
