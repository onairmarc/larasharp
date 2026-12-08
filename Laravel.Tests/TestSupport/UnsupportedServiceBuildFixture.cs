#if GENERATOR_REJECTION_FIXTURE
namespace Laravel.Tests.TestSupport;

[Laravel.Controller]
internal sealed class UnsupportedController<T>;

internal sealed class Container
{
    [Laravel.Controller]
    private sealed class InaccessibleController;
}
#endif
