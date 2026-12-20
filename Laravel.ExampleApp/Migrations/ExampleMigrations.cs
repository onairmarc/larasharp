using Laravel.Database.Migrations;
using Laravel.Database.Schemas;
using Microsoft.EntityFrameworkCore.Migrations;
using Migration = Laravel.Database.Migrations.Migration;

namespace Laravel.ExampleApp.Migrations;

public static class ExampleMigrations
{
    public static MigrationRegistration[] All =>
    [
        new("202612190001_create_widgets", () => new CreateWidgets()),
        new("202612190003_add_widget_description", () => new AddWidgetDescription())
    ];
}

public sealed class CreateWidgets : Migration
{
    protected override void Up(Schema schema)
        => schema.Create("widgets", table =>
        {
            table.Id();
            table.String("name").Unique();
            table.Int("quantity");
            table.Timestamps();
        });

    public override void Down(Schema schema) => schema.Drop("widgets");
}

public sealed class AddWidgetDescription : Migration
{
    protected override void Up(Schema schema)
    {
        schema.NativeBuilder.AddColumn<string>("description", "widgets", nullable: true);
    }

    public override void Down(Schema schema)
        => schema.Table("widgets", table => table.DropColumn("description"));
}
