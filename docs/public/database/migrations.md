---
slug: /migrations
---

# Migrations

- [Write a Migration](#write-a-migration)
- [Run Migrations on Startup](#run-migrations-on-startup)
- [Run or Roll Back a Batch Manually](#run-or-roll-back-a-batch-manually)

Use a migration to create the same `books` table in each copy of your application. Start with the `Bookshop` project from
[installation](../getting-started/installation.md) and [configure its MySQL connection](./getting-started.md). Use a development database where your account
can create and drop tables.

## Write a Migration

Create `Database/Migrations/CreateBooks.cs`. The `Up` method creates the table, and `Down` reverses the change:

```csharp
using LaraSharp.Database.Migrations;
using LaraSharp.Database.Schemas;

namespace Bookshop.Database.Migrations;

public sealed class CreateBooks : Migration
{
    public static MigrationRegistration Registration
        => new("202701010001_create_books", () => new CreateBooks());

    protected override void Up(Schema schema)
        => schema.Create("books", table =>
        {
            table.Id();
            table.String("title");
        });

    public override void Down(Schema schema)
        => schema.Drop("books");
}
```

`Id()` creates an auto-incrementing primary key. `String("title")` adds a required title of up to 255 characters.

LaraSharp runs pending migrations in order by registration name. Give each migration a unique, timestamped name. Once you've shared a migration, keep its name
and code intact and write a new migration for the next change.

## Run Migrations on Startup

In `Program.cs`, register the migration with `WithMigrations`. Call `MigrateOnStartup` to apply pending changes during `BuildAsync`, before routes are mapped:

```csharp
using Bookshop.Database;
using Bookshop.Database.Migrations;
using Bookshop.Routes;
using LaraSharp;

var app = await Application.Configure(args)
    .WithDatabase<BookshopContext>()
    .WithMigrations(CreateBooks.Registration)
    .MigrateOnStartup()
    .WithRoutes<WebRoutes>()
    .BuildAsync();

await app.RunAsync();
```

Run `dotnet run`, then inspect the `bookshop` database in your MySQL client. You'll see `books` and `migrations`. LaraSharp records the migration name and
batch number in `migrations`, so restarting the app skips `CreateBooks`. Native EF Core migrations have a separate history.

## Run or Roll Back a Batch Manually

If several instances share a database, run migrations from one process at a time. Remove `.MigrateOnStartup()` and add `using LaraSharp.Database.Migrations;`
to `Program.cs`. For a one-time run, change `var app` to `await using var app` and replace `await app.RunAsync();` with:

```csharp
await using var scope = app.NativeApp.Services.CreateAsyncScope();
var runner = scope.ServiceProvider.GetRequiredService<MigrationRunner>();
Console.WriteLine(await runner.MigrateAsync());
```

Run `dotnet run`. The command prints the number of migrations applied and exits. Expect `0` if you already ran `CreateBooks` on startup.

To undo the latest batch, replace `MigrateAsync()` with `RollbackAsync()`. This calls `Down` in reverse order for the entire batch.
**Rolling back `CreateBooks` deletes the table and all its books.** Try this example only on a disposable database.

If a migration fails, inspect both the schema and the `migrations` table before retrying. MySQL can commit a schema change before LaraSharp records it.
