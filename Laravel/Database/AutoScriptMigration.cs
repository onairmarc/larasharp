namespace Laravel.Database;

public abstract class AutoScriptMigration : Migration
{
    public sealed override void Up(MigrationOperations operations) =>
        throw new InvalidOperationException("Automatic scripts require the migration runner.");

    public sealed override void Down(MigrationOperations operations) =>
        throw new InvalidOperationException("Automatic scripts require the migration runner.");
}
