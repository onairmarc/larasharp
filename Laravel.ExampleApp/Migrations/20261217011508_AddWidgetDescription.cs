using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Laravel.ExampleApp.Migrations
{
    /// <inheritdoc />
    public partial class AddWidgetDescription : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<string>(
                name: "description",
                table: "widgets",
                type: "TEXT",
                nullable: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "description",
                table: "widgets");
        }
    }
}
