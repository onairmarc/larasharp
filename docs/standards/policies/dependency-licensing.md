# Dependency licensing

Check every third-party dependency and its transitive dependencies against the license rules before adding or upgrading it.

License obligations apply to the resolved dependency tree, including development and test tools, and can affect how the project may be distributed.

**Rules:**

- Packages published by Encore Digital Group are exempt; their third-party transitive dependencies are not.
- Never add third-party GPL, AGPL, SSPL, or unlicensed dependencies, including build, tooling, and test-only dependencies. This ban has no override.
- LGPL, MPL-2.0, EPL, and CDDL require explicit approval recorded in the pull request.
- Verify licenses before adding dependencies and record them in the pull request. Recheck major upgrades and license changes.
- If a forbidden license is discovered, stop work that depends on it until it is replaced with a permissive dependency or independently reimplemented.
  Do not copy the forbidden code or leave a forbidden dependency in place because it already shipped.
- If approval or license information is unavailable, do not add the dependency until it can be resolved.
- Review NuGet package license metadata and the resolved dependency tree manually; no license-checking CI configuration was found.

| License class                       | Examples                     | Allowed                    |
|-------------------------------------|------------------------------|----------------------------|
| Permissive                          | MIT, Apache-2.0, BSD, ISC    | Yes                        |
| Public-domain-like                  | Unlicense, CC0-1.0           | Yes                        |
| Weak or file copyleft               | LGPL, MPL-2.0, EPL, CDDL     | Explicit approval required |
| Strong copyleft or source-available | GPL, AGPL, SSPL              | No                         |
| No license declared                 | No license metadata or grant | No                         |

**Example:** Check the licenses of both a proposed package and all of its transitive packages before adding it to a project.

> Severity for plan review: **BLOCK**. The ban on third-party GPL, AGPL, SSPL, and unlicensed dependencies has no override.
