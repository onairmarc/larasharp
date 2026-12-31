# Schema migrations

Ship schema changes as reversible migrations; never alter the behavior of a merged migration.

An amended migration gives fresh databases a different history from existing ones. Reversible, append-only changes keep the evolution of a schema reviewable.

**Rules:**

- Design the migration system to feel natural to both C# and Laravel developers, drawing on FluentMigrator and Laravel migrations.
- Create every schema change through migration tooling rather than manual edits.
- For framework migrations, register each migration explicitly using `MigrationRegistration`. Implement `Up(Schema)` and override `Down(Schema)` because
  the [base implementation](../../../src/LaraSharp/Database/Migrations/Migration.cs) leaves `Down` empty.
- Implement and test a reverse operation for every migration. Apply the migration, roll it back, and compare the resulting schema with the original.
  A working reverse operation does not guarantee that a provider can undo partially applied DDL in a transaction.
- Add a new migration instead of modifying a merged migration.
- Restate every attribute that a modified column must retain.
- Separate data movement from schema changes so each can be run and rolled back independently.

**Example:** The [example package migration](../../../src/LaraSharp.ExamplePackage/Database/Migrations/01_CreatePackageNotes.cs) creates `package_notes` in `Up`
and drops it in `Down`. To rename a column later, add a migration that reverses the rename in its own `Down`.

> Severity for plan review: **WARN**.
