# Generator agent guidance

Read the [root agent guidance](../AGENTS.md) before changing this module.

The generator owns compile-time service discovery and registry emission. Keep discovery semantic, deterministic, limited to the consuming compilation, and
independent of route syntax. Report unsupported concrete candidates as errors. Keep runtime activation and assembly selection in the Laravel library.

The library package delivers this assembly as an analyzer, not a runtime dependency. Use the build and test commands in the [root README](../README.md) and
maintain generator-driver coverage in `Laravel.Tests/`. Document diagnostics in the module README and follow the static analysis policy.
Migration diagnostics check declarations in the consuming compilation only; runtime identity and reservation checks remain authoritative across assemblies.
The migration adapter generator emits every mapped family in the library build only; consumer compilations use the compiled library types. The module README
describes the pinned baseline, diagnostics, upgrade checks, package delivery, and retained seams. Preserve expression ownership, embedded-script assembly selection,
deferred schema queries, mutable index and column data-type conversions, and native callbacks.
