---
slug: /container
---

# Service Container

- [Binding](#binding)
- [Resolving](#resolving)
- [Binding Interfaces to Implementations](#binding-interfaces-to-implementations)

## Binding

Suppose two services need to agree on a reference number for the current request. Register a scoped service so they share the same number for one request
and get a fresh number on the next.

In the [Bookshop application](../getting-started/installation.md), create `Services/RequestReference.cs`:

```csharp
namespace Bookshop.Services;

public sealed class RequestReference
{
    public Guid Id { get; } = Guid.NewGuid();
}
```

Add `using Bookshop.Services;` to `Program.cs` and `Routes/Web.cs`. In `Program.cs`, register the service before `BuildAsync()`:

```csharp
builder.AddScoped<RequestReference>();
```

Choose the lifetime based on how long the instance should live:

| Registration | When the container creates an instance |
| --- | --- |
| `AddTransient` | Each time a caller asks for the service |
| `AddScoped` | Once per scope, typically once per HTTP request |
| `AddSingleton` | Once for the application, shared across concurrent requests |

Avoid storing request data in a singleton. If your service needs a scoped dependency, resolve it within a scope.

## Resolving

Request the service as a handler parameter in `Routes/Web.cs`:

```csharp
routes.Get("/reference", (RequestReference first, RequestReference second) =>
    new { reference = first.Id, sameInstance = ReferenceEquals(first, second) });
```

Visit `/reference` twice. Each response contains a different `reference`, but `sameInstance` is `true` in both. Change the registration to
`AddTransient<RequestReference>()` and restart the server. Now `sameInstance` is `false`.

## Binding Interfaces to Implementations

If callers should depend on a contract, declare `public interface IRequestReference { Guid Id { get; } }` in the same namespace and change the class
declaration to `public sealed class RequestReference : IRequestReference`. Replace the registration with:

```csharp
builder.AddScoped<IRequestReference, RequestReference>();
```

Change both handler parameters to `IRequestReference`. The container supplies `RequestReference` for each one. For registrations that need a factory,
use `builder.NativeBuilder.Services` to access ASP.NET Core's `IServiceCollection`. Move related registrations into a [service provider](service-providers.md).
