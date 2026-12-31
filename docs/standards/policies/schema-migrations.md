# Schema migrations

Ship schema changes as reversible migrations; never alter the behavior of a merged migration.

An amended migration gives fresh databases a different history from existing ones. Reversible, append-only changes keep the evolution of a schema reviewable.

**Rules:**

- Design the migration system to feel natural to both C# and Laravel developers, drawing on FluentMigrator and Laravel migrations.
- Create every schema change through migration tooling rather than manual edits.
- Keep migrations in `Database/Migrations/` under the owning project or feature. The [app](../../../src/LaraSharp.ExampleApp/Program.cs) registers widget
  migrations and the [package provider](../../../src/LaraSharp.ExamplePackage/Providers/ExamplePackageServiceProvider.cs) registers `CreatePackageNotes`.
  Framework auth migrations live in `src/LaraSharp/Auth/Database/Migrations/` and the auth provider registers them.
- For framework migrations, register each migration explicitly using `MigrationRegistration`. Implement `Up(Schema)` and override `Down(Schema)` because the
  [base implementation](../../../src/LaraSharp/Database/Migrations/Migration.cs) leaves `Down` empty.
- Pass registrations to `WithMigrations`. Apply pending migrations through `MigrationRunner.MigrateAsync()` or opt in to `MigrateOnStartup()`. Native EF migration
  commands manage a separate history. See [LaraSharp migrations](../../../src/LaraSharp/README.md#migrations).
- Implement and test a reverse operation for every migration. Apply the migration, roll it back, and compare the resulting schema with the original. A working
  reverse operation does not guarantee that a provider can undo partially applied DDL in a transaction.
- Add a new migration instead of modifying a merged migration.
- Restate every attribute that a modified column must retain.
- Separate data movement from schema changes so each can be run and rolled back independently.

**Example:** The [package migration](../../../src/LaraSharp.ExamplePackage/Database/Migrations/01_CreatePackageNotes.cs) creates `package_notes` in `Up` and
drops it in `Down`. To rename a column later, add a migration that reverses the rename in its own `Down`.

The app leaves `CreateWidgets` intact and adds a nullable column in
[AddWidgetDescription](../../../src/LaraSharp.ExampleApp/Database/Migrations/02_AddWidgetDescription.cs). Rolling back this migration removes only that column:

```csharp
protected override void Up(Schema schema)
    => schema.NativeBuilder.AddColumn<string>("description", "widgets", nullable: true);

public override void Down(Schema schema)
    => schema.Table("widgets", table => table.DropColumn("description"));
```

> Severity for plan review: **WARN**.
