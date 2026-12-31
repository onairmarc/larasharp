#if GENERATOR_REJECTION_FIXTURE
namespace LaraSharp.Tests.TestSupport;

[LaraSharp.Http.Controller]
internal sealed class UnsupportedController<T>;

internal sealed class Container
{
    [LaraSharp.Http.Controller]
    private sealed class InaccessibleController;
}
#endif