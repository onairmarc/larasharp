# Static analysis

Run the C# compiler and enabled .NET analyzers and fix their findings at the root cause.

Compiler and analyzer findings expose defects that a formatter cannot fix, including invalid contracts and nullability errors.

**Rules:**

- Developers and agents must run `dotnet build LaraSharp.sln --no-restore` from the repository root before completing a change. Run `dotnet restore LaraSharp.sln`
  first on a fresh checkout or after changing project paths or dependencies.
- [Directory.Build.props](../../../Directory.Build.props) treats build and code-analysis warnings as errors. Fix encountered findings, including ones outside the
  current change. Building one project misses checks in other projects under `src/` and `tests/`.
- Do not suppress findings, exclude files, weaken rules, or add baselines to pass the check.
- For a false positive, clarify the code or type information, or fix the analyzer defect. The ban on suppressions still applies.
- Do not create or update analyzer release tracking files, including `AnalyzerReleases.Shipped.md` and `AnalyzerReleases.Unshipped.md`. Document analyzer
  diagnostics in the owning module's documentation instead.
- Keep static analysis separate from formatting; [formatter authority](./formatter-authority.md) prohibits agents from running formatting tools.

**Example:** Check for `null` and handle the missing value instead of suppressing a nullability warning.

> Severity for plan review: **BLOCK**.
