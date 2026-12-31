using LaraSharp.Database.Migrations;
using LaraSharp.Database.Schemas;
using Migration = LaraSharp.Database.Migrations.Migration;

namespace LaraSharp.ExampleApp.Database.Migrations;

public sealed class LinkPackageNotes : Migration
{
    public static MigrationRegistration Registration
        => new("202612190004_link_package_notes", () => new LinkPackageNotes());

    protected override void Up(Schema schema)
    {
        schema.NativeBuilder.AddColumn<long>("package_note_id", "widgets", nullable: true);
        schema.Table("widgets", table =>
        {
            table.Index("IX_widgets_package_note_id", ["package_note_id"]);
            table.ForeignKey("FK_widgets_package_notes_package_note_id", ["package_note_id"], "package_notes", ["id"]);
        });
        schema.Table("package_notes", table => table.Index("IX_package_notes_text", ["text"]));
    }

    public override void Down(Schema schema)
    {
        schema.Table("package_notes", table => table.DropIndex("IX_package_notes_text"));
        schema.Table("widgets", table =>
        {
            table.DropForeignKey("FK_widgets_package_notes_package_note_id");
            table.DropIndex("IX_widgets_package_note_id");
            table.DropColumn("package_note_id");
        });
    }
}