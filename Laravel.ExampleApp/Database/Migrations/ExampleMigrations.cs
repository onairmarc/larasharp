using Laravel.Database.Migrations;
using Laravel.Database.Schemas;
using Migration = Laravel.Database.Migrations.Migration;

namespace Laravel.ExampleApp.Database.Migrations;

public static class ExampleMigrations
{
    public static MigrationRegistration[] All
        =>
        [
            CreateWidgets.Registration,
            AddWidgetDescription.Registration
        ];
}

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

public sealed class AddWidgetDescription : Migration
{
    public static MigrationRegistration Registration
        => new("202612190003_add_widget_description", () => new AddWidgetDescription());

    protected override void Up(Schema schema)
    {
        schema.NativeBuilder.AddColumn<string>("description", "widgets", nullable: true);
    }

    public override void Down(Schema schema)
        => schema.Table("widgets", table => table.DropColumn("description"));
}