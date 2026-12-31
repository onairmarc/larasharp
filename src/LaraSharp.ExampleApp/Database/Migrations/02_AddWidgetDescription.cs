using LaraSharp.Database.Migrations;
using LaraSharp.Database.Schemas;
using Migration = LaraSharp.Database.Migrations.Migration;

namespace LaraSharp.ExampleApp.Database.Migrations;

public sealed class AddWidgetDescription : Migration
{
    public static MigrationRegistration Registration
        => new("202612190003_add_widget_description", () => new AddWidgetDescription());

    protected override void Up(Schema schema)
        => schema.NativeBuilder.AddColumn<string>("description", "widgets", nullable: true);

    public override void Down(Schema schema)
        => schema.Table("widgets", table => table.DropColumn("description"));
}
