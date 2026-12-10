namespace Laravel.Database;

public abstract class ForwardOnlyMigration : Migration
{
    public sealed override void Down(MigrationOperations operations) =>
        throw new InvalidOperationException("Only forward migration is supported");
}
