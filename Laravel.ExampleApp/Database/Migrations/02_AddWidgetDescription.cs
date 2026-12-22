using Laravel.Database.Migrations;
using Laravel.Database.Schemas;
using Migration = Laravel.Database.Migrations.Migration;

namespace Laravel.ExampleApp.Database.Migrations;

public sealed class AddWidgetDescription : Migration
{
    public static MigrationRegistration Registration
        => new("202612190003_add_widget_description", () => new AddWidgetDescription());

    protected override void Up(Schema schema)
        => schema.NativeBuilder.AddColumn<string>("description", "widgets", nullable: true);

    public override void Down(Schema schema)
        => schema.Table("widgets", table => table.DropColumn("description"));
}
