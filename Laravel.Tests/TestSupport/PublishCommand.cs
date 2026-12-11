using Laravel.Foundation;

namespace Laravel.Tests.TestSupport;

static class PublishCommand
{
    // Expected publication failures write an operator message. Discard it so a passing test run is not mistaken for a failure.
    public static CommandDispatcher Create(string[] args, Action<ApplicationBuilder> configure) =>
        new(new ApplicationOptions(args), configure, TextWriter.Null);
}
