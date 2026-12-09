#if GENERATOR_REJECTION_FIXTURE
namespace Laravel.Tests.TestSupport;

[Laravel.Http.Controller]
internal sealed class UnsupportedController<T>;

internal sealed class Container
{
    [Laravel.Http.Controller]
    private sealed class InaccessibleController;
}
#endif
