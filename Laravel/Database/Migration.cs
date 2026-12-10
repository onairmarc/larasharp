namespace Laravel.Database;

public abstract class Migration
{
    public abstract void Up(MigrationOperations operations);

    public abstract void Down(MigrationOperations operations);
}
