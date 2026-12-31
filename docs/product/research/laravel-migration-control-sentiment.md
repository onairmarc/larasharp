# Laravel migration control sentiment

Research date: December 16, 2026. These examples are a convenience sample of public discussions, not a survey or a measure of ecosystem-wide preference. They
show that developers make different choices, not how many prefer each choice.

## Summary

Laravel documents an explicit migration command, which an operator can run manually or automate in a deployment. Some developers choose container startup
automation; others describe a separate deployment step. A release command that runs automatically is not the same as a migration hidden in every application
startup. The evidence supports making execution timing an operator choice, not claiming that Laravel developers reject all automation.

Package migration ownership is a separate decision. Package-supplied files can be registered for an explicit migration command, while published files live in
the application. Both have advocates. The choice of file location does not decide whether execution happens manually, during deployment, or at startup.

## Documented Laravel behavior

- Laravel 5.4's [package documentation](https://laravel.com/docs/5.4/packages#migrations) says `loadMigrationsFrom` registers a package path and that registered
  migrations run when `php artisan migrate` is executed, without export to the application. This is command-time discovery, not proof of automatic migration at
  application startup.
- Laravel 12's [package documentation](https://laravel.com/docs/12.x/packages#migrations) instead documents `publishesMigrations`, which publishes files into the
  application and updates their filename timestamps. The difference in examples across documentation versions is not proof that the older API was removed.
- Laravel 12's [migration documentation](https://laravel.com/php/docs/12.x/migrations/sections/4-running-migrations.md) documents `migrate`, `migrate:status`, and
  `--pretend`; production commands prompt for confirmation unless forced. Its `--isolated` option uses a cache-backed atomic lock for concurrent migration
  attempts; participating servers must share the cache. A contender that does not run migrations still exits successfully, so success alone does not prove that
  particular invocation applied them.
- [Fly.io's Laravel migration guide](https://docs.fly.io/laravel/database-guides/laravel-db-migrations) documents both a deploy `release_command` and a startup
  script, plus manual SSH commands. These are platform options, not a claim about Laravel's default or community preference.

## Execution: first-person accounts

- In October 2019, [Simone Bernardi asked about automatic production migrations on Heroku][heroku-migrations]. Tim replied, “I think it depends on how well you
  test your code and migrations,” and raised migration duration and maintenance mode. Another respondent raised compatibility during zero-downtime deployments.
  The question concerns automatic deployment, not necessarily each application startup.
- In October 2023, [robsontenorio shared a deployment script](https://github.com/livewire/livewire/discussions/7131) containing
  `php artisan migrate --seed --force`. In November, dakira described a different setup: “The container has a laravel-automations startup-script that handles the
  rest (migrations, caching, storage linking...).” Both are individual accounts; the latter shows that startup automation has users, not that it is a Laravel
  default or safe for every topology.
- In December 2022,
  [Javier Mora described wanting a migration on each deploy](https://learn.microsoft.com/en-us/answers/questions/1127137/run-laravel-artisan-migrate-after-each-deploy)
  before the site comes online, and asked whether to use deployment hooks or an Azure startup command. A Microsoft moderator suggested startup. This is a concrete
  convenience and ordering goal, not evidence that all startup patterns are equivalent.
- In May 2026, [bjoycerobo wrote](https://github.com/php/frankenphp/discussions/993#discussioncomment-17077351), “I would usually avoid running migrations during
  the image build” and suggested deploy/startup time, when production database environment variables are available. This view groups deploy and startup together;
  it does not argue that every replica should independently migrate.

These accounts do not establish the relative prevalence of startup and deployment execution. A separate, operator-invoked deployment step preserves a clear
execution boundary and can itself be automated. Startup can be convenient for a chosen deployment, but multiple instances and startup failures change the
operational tradeoff. The Laravel lock described above addresses concurrent command execution only under its documented conditions; it does not establish schema
compatibility with old and new application versions.

## Package ownership: first-person accounts

- In April 2017, [torkiljohnsen proposed loading migrations](https://github.com/spatie/laravel-medialibrary/issues/620) for “Less steps to go through in the
  installer.” Spatie member sebastiandedeyne replied that they deliberately avoided `loadMigrationsFrom` because users would not be able to publish and edit the
  migration file. This is the maintainer's account of that package and period, not a general statement about every possible override design.
- In July 2020, [DarkGhostHunter reported duplicate named migration classes](https://github.com/laravel/framework/discussions/33495) when a package migration was
  both loaded and published, and favored publishing so users could adjust it. Laravel maintainer driesvints disagreed: “Exporting the migrations and modifying is
  actually the thing that should be discouraged imo.” He said publishing and editing remained possible but he discouraged it. The reported collision is historical
  and specific to that setup; it should not be generalized to all modern migration formats.
- In September 2021, [bilogic asked why Media Library required publishing](https://github.com/spatie/laravel-medialibrary/discussions/2594), suggesting
  `loadMigrationsFrom` for its required table. Maintainer freekmurze said, “In generally we like all of the migrations to be in the `database/migrations`
  directory,” citing possible confusion when files are outside the local project. Bilogic reported repeated publishing causing duplicate migrations and extra
  steps for dependent packages. These are competing experiences, not verified prevalence estimates.
- In January 2025, [Sophist-UK proposed](https://github.com/spatie/laravel-package-tools/discussions/156) distinguishing publish-only migration stubs from PHP
  migrations that could also be loaded when `runMigrations()` is selected. The author explicitly ties running to `php artisan migrate` and recognizes
  backward-compatibility implications. The discussion had no replies when inspected; it is a proposal, not an adopted rule.

## Reading the evidence

The strongest documented baseline is an explicit migration operation, with package discovery or publishing as independent inputs. For a Laravel-inspired design,
an explicit execution path that deployment tooling may automate fits that baseline and leaves room for opt-in startup automation. Package-owned migrations offer
fewer installation steps and centrally maintained definitions; published migrations offer local visibility and editing but add copying and upgrade coordination.
Neither ownership model implies a choice of execution time.

Sources span 2017–2026, including a 2025 package proposal and a 2026 deployment comment. Older reports describe the versions and situations at the time. GitHub
discussion votes and accepted answers can change, are self-selected, and do not measure the wider ecosystem; this note does not treat them as a poll.

[heroku-migrations]: https://stackoverflow.com/questions/58299633/is-it-a-good-practice-to-run-automatically-php-artisan-migrate-in-production-aft
