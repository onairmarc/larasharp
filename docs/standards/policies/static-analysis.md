# Static analysis

Run the C# compiler and enabled .NET analyzers and fix their findings at the root cause.

Compiler and analyzer findings expose defects that a formatter cannot fix, including invalid contracts and nullability errors.

**Rules:**

- Agents must run `dotnet build Laravel.sln --no-restore` before calling a change done. Restore dependencies first when needed.
- `Directory.Build.props` treats build and code-analysis warnings as errors. Fix encountered findings, including ones outside the current change.
- Do not suppress findings, exclude files, weaken rules, or add baselines to pass the check.
- Do not create or update analyzer release tracking files, including `AnalyzerReleases.Shipped.md` and `AnalyzerReleases.Unshipped.md`. Document analyzer
  diagnostics in the owning module's documentation instead.
- Keep static analysis separate from formatting; [formatter authority](./formatter-authority.md) prohibits agents from running formatting tools.

**Example:** Check for `null` and handle the missing value instead of suppressing a nullability warning.

> Severity for plan review: **BLOCK**.
