# Dependency licensing

Check every third-party dependency and its transitive dependencies against the license rules before adding or upgrading it.

License obligations apply to the resolved dependency tree, including development and test tools, and can affect how the project may be distributed.

**Rules:**

- Packages published by Encore Digital Group are exempt; their third-party transitive dependencies are not.
- Never add third-party GPL, AGPL, SSPL, or unlicensed dependencies, including build, tooling, and test-only dependencies. This ban has no override.
- LGPL, MPL-2.0, EPL, and CDDL require explicit approval recorded in the pull request.
- Verify licenses before adding dependencies and record them in the pull request. Recheck major upgrades. Treat a license change as a new decision and obtain any
  required approval before upgrading.
- Report a forbidden license immediately, even if the dependency already shipped. Stop implementation and commits until you replace the dependency with a
  permissively licensed alternative or independently reimplement the functionality in this repository. Do not copy the forbidden code.
- If approval or license information is unavailable, do not add the dependency until it can be resolved.
- After restore, run `dotnet package list --project LaraSharp.sln --include-transitive --no-restore` from the root to inventory packages under `src/` and
  `tests/`. Check [local tools](../../../.config/dotnet-tools.json) separately. The inventory lists versions, so review each resolved package's license expression
  or bundled license file manually. [CI](../../../.github/workflows/ci-framework.yml) does not verify licenses.
- Apply the same rules to dependencies outside the solution, including any added under `site/`. A README claim of free use alone does not establish a license.

| License class                       | Examples                     | Allowed                    |
|-------------------------------------|------------------------------|----------------------------|
| Permissive                          | MIT, Apache-2.0, BSD, ISC    | Yes                        |
| Public-domain-like                  | Unlicense, CC0-1.0           | Yes                        |
| Weak or file copyleft               | LGPL, MPL-2.0, EPL, CDDL     | Explicit approval required |
| Strong copyleft or source-available | GPL, AGPL, SSPL              | No                         |
| No license declared                 | No license metadata or grant | No                         |

**Example:** Check the licenses of both a proposed package and all of its transitive packages before adding it to a project.

> Severity for plan review: **BLOCK**. The ban on third-party GPL, AGPL, SSPL, and unlicensed dependencies has no override.
