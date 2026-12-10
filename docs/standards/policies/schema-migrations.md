# Schema migrations

Ship schema changes as append-only migrations; never alter the behavior of a merged migration.

An amended migration gives fresh databases a different history from existing ones. Append-only changes keep the evolution of a schema reviewable.
Applications may choose reversible or forward-only migrations. The framework must support both choices.

**Rules:**

- Design the migration system to feel natural to both C# and Laravel developers, drawing on FluentMigrator and Laravel migrations.
- Create every schema change through migration tooling rather than manual edits.
- For reversible migrations, implement and test the reverse operation.
- For forward-only migrations, make rollback fail and document the application-specific recovery procedure.
- Add a new migration instead of modifying a merged migration.
- Restate every attribute that a modified column must retain.
- Separate data movement from schema changes so each can be run independently and, when supported, rolled back independently.

**Example:** Add a new migration to rename a column and reverse the rename in its rollback, rather than editing the migration that created the column.

> Severity for plan review: **WARN**.
