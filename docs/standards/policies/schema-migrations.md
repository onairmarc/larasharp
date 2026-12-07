# Schema migrations

Ship schema changes as reversible migrations; never alter the behavior of a merged migration.

An amended migration gives fresh databases a different history from existing ones. Reversible, append-only changes keep the evolution of a schema reviewable.

**Rules:**

- Design the migration system to feel natural to both C# and Laravel developers, drawing on FluentMigrator and Laravel migrations.
- Create every schema change through migration tooling rather than manual edits.
- Implement and test a reverse operation for each migration.
- Add a new migration instead of modifying a merged migration.
- Restate every attribute that a modified column must retain.
- Separate data movement from schema changes so each can be run and rolled back independently.

**Example:** Add a new migration to rename a column and reverse the rename in its rollback, rather than editing the migration that created the column.

> Severity for plan review: **WARN**.
