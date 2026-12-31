# Port guidance

Bring Laravel's useful developer experience to idiomatic C# and native ASP.NET Core. This project is not a one-to-one translation of any Laravel implementation.

**Rules:**

- Start with the user problem and observable behavior, not an upstream class, API name, or feature checklist.
- Implement runtime behavior in [LaraSharp](../../../src/LaraSharp/README.md). Verify the public API from the
  [example app](../../../src/LaraSharp.ExampleApp/README.md) and [example package](../../../src/LaraSharp.ExamplePackage/README.md). Keep framework types out of
  both examples.
- Compare the source and target runtimes, application lifetimes, language features, framework facilities, and operational costs before choosing an implementation.
- Define the developer-facing API that best serves the use case. Expose the same or similar Laravel APIs where they make sense, adapted to C# conventions and
  types.
- Choose native .NET and ASP.NET Core APIs, library-owned wrappers, or implementations based on that desired experience and the behavior required. Do not wrap
  native APIs merely to wrap them. Preserve native hosting, routing, dependency injection, and request-processing contracts.
- Separate native capabilities from missing library conveniences and genuinely unsupported behavior. Do not label a native feature missing merely because this
  library does not wrap it.
- Do not port an optimization or operational command solely for parity. Understand why the source platform needs it and whether the target platform has the same
  concern before choosing an approach.
- Preserve security and observable behavior where they are required, but document intentional differences and their rationale rather than promising blanket
  parity.
- Compare [Laravel PHP](https://github.com/laravel/framework), the official [Laravel Rust framework](https://github.com/laravel/rust-framework), and the official
  [Laravel Go framework](https://github.com/laravel/go-framework) as sources of ideas, not as mandatory specifications. Validate assumptions against the actual
  versions and code in use.

**Example:** Do not add PHP-style route caching just because Laravel PHP has it. Consider PHP's execution model and why the cache exists alongside this
project's route collection and freezing during startup in a long-running ASP.NET Core host. Choose an approach for the C# context rather than copying the
command by default.

> Severity for plan review: **BLOCK**.
