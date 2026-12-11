using System.Runtime.CompilerServices;

namespace Laravel.Tests.TestSupport;

static class TestingEnvironment
{
    // The tests host the native builder directly. An IDE can start the test process with Development in the
    // ambient environment, which turns on native service validation and the developer exception page, so
    // failures surface as an AggregateException or a rendered 500 instead of a thrown exception. Pin the
    // environment so every runner builds the same host. A test that needs another environment passes it in args.
    [ModuleInitializer]
    internal static void Initialize()
    {
        Environment.SetEnvironmentVariable("ASPNETCORE_ENVIRONMENT", "Testing");
        Environment.SetEnvironmentVariable("DOTNET_ENVIRONMENT", "Testing");
    }
}
