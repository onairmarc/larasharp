using System.Data;
using FluentMigrator.Expressions;
using FluentMigrator.Infrastructure;
using FluentMigrator.Model;
using FluentMigrator.Builders.Rename;

namespace Laravel.Database.Internal;

[LaravelMigrationConstraint]
internal sealed class LaravelMigrationAdapter(
    Migration migration,
    MigrationFailureTracker tracker,
    MigrationFailureContext failureContext) : FluentMigrator.IMigration
{
    public string ConnectionString { get; private set; } = "";

    public void GetUpExpressions(IMigrationContext context)
    {
        tracker.Current = failureContext;
        ConnectionString = context.Connection;
        if (migration is AutoScriptMigration)
        {
            AddAutomaticScript(context, FluentMigrator.MigrationDirection.Up);
            return;
        }

        migration.Up(new Operations(context, migration.GetType().Assembly));
    }

    public void GetDownExpressions(IMigrationContext context)
    {
        tracker.Current = failureContext;
        ConnectionString = context.Connection;

        if (migration is AutoScriptMigration)
        {
            AddAutomaticScript(context, FluentMigrator.MigrationDirection.Down);
            return;
        }

        if (migration is AutoReversingMigration)
        {
            migration.Up(new Operations(context, migration.GetType().Assembly));
            context.Expressions = context.Expressions.Select(expression => expression.Reverse()).Reverse().ToList();
            return;
        }

        migration.Down(new Operations(context, migration.GetType().Assembly));
    }

    private void AddAutomaticScript(IMigrationContext context, FluentMigrator.MigrationDirection direction)
    {
        var type = migration.GetType();
        var metadata = type.GetCustomAttributes(typeof(MigrationVersionAttribute), false).Cast<MigrationVersionAttribute>().Single();
        var names = context.QuerySchema is null
            ? []
            : new[] { context.QuerySchema.DatabaseType }.Concat(context.QuerySchema.DatabaseTypeAliases).ToArray();

        context.Expressions.Add(new AutomaticScriptExpression(type, metadata.Version, direction, names));
    }

    private sealed class Operations(IMigrationContext context, System.Reflection.Assembly assembly) : MigrationOperations
    {
        public override MigrationRename Rename => new RenameOperations(new RenameExpressionRoot(context));

        public override MigrationSchema Schema => new SchemaOperations(new FluentMigrator.Builders.Schema.SchemaExpressionRoot(context));

        public override MigrationDelete Delete => new DeleteOperations(new FluentMigrator.Builders.Delete.DeleteExpressionRoot(context));

        public override MigrationCreate Create => new CreateOperations(new FluentMigrator.Builders.Create.CreateExpressionRoot(context));

        public override MigrationAlter Alter => new AlterOperations(new FluentMigrator.Builders.Alter.AlterExpressionRoot(context));

        public override MigrationInsert Insert => new InsertOperations(new FluentMigrator.Builders.Insert.InsertExpressionRoot(context));

        public override MigrationUpdate Update => new UpdateOperations(new FluentMigrator.Builders.Update.UpdateExpressionRoot(context));

        public override MigrationExecute Execute => new ExecuteOperations(new FluentMigrator.Builders.Execute.ExecuteExpressionRoot(context), assembly);

        public override MigrationIfDatabase IfDatabase(params string[] databaseType) =>
            new ConditionalOperations(new FluentMigrator.Builders.IfDatabase.IfDatabaseExpressionRoot(context, databaseType), assembly);

        public override MigrationIfDatabase IfDatabase(Predicate<string> databaseTypePredicate) =>
            new ConditionalOperations(new FluentMigrator.Builders.IfDatabase.IfDatabaseExpressionRoot(context, databaseTypePredicate), assembly);

        public override MigrationTable CreateTable(string name)
        {
            var expression = new CreateTableExpression { TableName = name };
            context.Expressions.Add(expression);
            return new Table(expression);
        }

        public override void DropTable(string name) =>
            context.Expressions.Add(new DeleteTableExpression { TableName = name });
    }

    private sealed class Table(CreateTableExpression expression) : MigrationTable
    {
        public override MigrationColumn Int64(string name) => Add(name, DbType.Int64, null);

        public override MigrationColumn String(string name, int length) => Add(name, DbType.String, length);

        private MigrationColumn Add(string name, DbType type, int? size)
        {
            var column = new ColumnDefinition
            {
                Name = name,
                Type = type,
                Size = size,
                IsNullable = false,
                TableName = expression.TableName,
                ModificationType = ColumnModificationType.Create
            };
            expression.Columns.Add(column);
            return new Column(this, column);
        }
    }

    internal const string IdentityStartingValue = "SqlServerIdentitySeed";

    private sealed class Column(Table table, ColumnDefinition column) : MigrationColumn
    {
        public override MigrationColumn PrimaryKey()
        {
            column.IsPrimaryKey = true;
            return this;
        }

        public override MigrationColumn Identity()
        {
            column.IsIdentity = true;
            return this;
        }

        public override MigrationColumn StartingValue(int value)
        {
            column.IsIdentity = true;
            column.AdditionalFeatures[IdentityStartingValue] = value;
            return this;
        }

        public override MigrationColumn Nullable()
        {
            column.IsNullable = true;
            return this;
        }

        public override MigrationColumn NotNullable()
        {
            column.IsNullable = false;
            return this;
        }

        public override MigrationColumn Int64(string name) => table.Int64(name);

        public override MigrationColumn String(string name, int length) => table.String(name, length);
    }
}
