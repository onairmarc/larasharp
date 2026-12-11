namespace Laravel.Database;

public abstract class MigrationOperations
{
    public abstract MigrationTable CreateTable(string name);

    public abstract void DropTable(string name);

    public abstract MigrationRename Rename { get; }

    public abstract MigrationSchema Schema { get; }

    public abstract MigrationDelete Delete { get; }

    public abstract MigrationCreate Create { get; }

    public abstract MigrationAlter Alter { get; }

    public abstract MigrationInsert Insert { get; }

    public abstract MigrationUpdate Update { get; }

    public abstract MigrationExecute Execute { get; }

    public abstract MigrationIfDatabase IfDatabase(params string[] databaseType);

    public abstract MigrationIfDatabase IfDatabase(Predicate<string> databaseTypePredicate);
}

public abstract class MigrationTable
{
    public abstract MigrationColumn Int64(string name);

    public abstract MigrationColumn String(string name, int length);

    public MigrationColumn String(string name) => String(name, 255).NotNullable();

    public MigrationColumn Id() => Int64("id").PrimaryKey().Identity();
}

public abstract class MigrationColumn
{
    public abstract MigrationColumn PrimaryKey();

    public abstract MigrationColumn Identity();

    public abstract MigrationColumn StartingValue(int value);

    public abstract MigrationColumn Nullable();

    public abstract MigrationColumn NotNullable();

    public abstract MigrationColumn Int64(string name);

    public abstract MigrationColumn String(string name, int length);

    public MigrationColumn Id() => Int64("id").PrimaryKey().Identity();

    public MigrationColumn String(string name) => String(name, 255).NotNullable();
}
