namespace Laravel.Database;

public abstract class AutoReversingMigration : Migration
{
    public sealed override void Down(MigrationOperations operations) =>
        throw new InvalidOperationException("Automatic reversal requires the migration runner.");
}
