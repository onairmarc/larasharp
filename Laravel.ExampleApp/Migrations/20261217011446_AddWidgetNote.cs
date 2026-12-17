using Laravel.Database.Migrations;
using Laravel.Database.Schemas;

#nullable disable

namespace Laravel.ExampleApp.Migrations
{
    /// <inheritdoc />
    public partial class AddWidgetNote : Migration
    {
        /// <inheritdoc />
        protected override void Up(Schema schema)
        {
            schema.NativeBuilder.AddColumn<long>(
                name: "package_note_id",
                table: "widgets",
                type: "INTEGER",
                nullable: true);

            schema.Table("widgets", table =>
            {
                table.Index("IX_widgets_package_note_id", ["package_note_id"]);
                table.ForeignKey("FK_widgets_package_notes_package_note_id", ["package_note_id"], "package_notes", ["id"]);
            });
        }

        /// <inheritdoc />
        public override void Down(Schema schema)
        {
            schema.Table("widgets", table =>
            {
                table.DropForeignKey("FK_widgets_package_notes_package_note_id");
                table.DropIndex("IX_widgets_package_note_id");
                table.DropColumn("package_note_id");
            });
        }
    }
}
