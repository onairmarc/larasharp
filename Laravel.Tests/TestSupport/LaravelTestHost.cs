using Laravel.Foundation;

namespace Laravel.Tests.TestSupport;

static class LaravelTestHost
{
    // MVC discovers controllers from the host application name. A test runner's entry assembly is not the test assembly.
    public static ApplicationOptions Options() => new([])
    {
        ApplicationName = typeof(LaravelTestHost).Assembly.GetName().Name!,
    };
}
