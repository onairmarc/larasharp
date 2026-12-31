using LaraSharp.Database.Migrations;
using LaraSharp.Database.Schemas;
using Migration = LaraSharp.Database.Migrations.Migration;

namespace LaraSharp.ExampleApp.Database.Migrations;

public sealed class CreateWidgets : Migration
{
    public static MigrationRegistration Registration
        => new("202612190001_create_widgets", () => new CreateWidgets());

    protected override void Up(Schema schema)
        => schema.Create("widgets", table =>
        {
            table.Id();
            table.String("name").Unique();
            table.Int("quantity");
            table.Timestamps();
        });

    public override void Down(Schema schema)
        => schema.Drop("widgets");
}
