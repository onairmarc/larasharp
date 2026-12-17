using Laravel.Database.Migrations;
using Laravel.Database.Schemas;

#nullable disable

namespace Laravel.ExampleApp.Migrations
{
    /// <inheritdoc />
    public partial class CreateExampleTables : Migration
    {
        /// <inheritdoc />
        protected override void Up(Schema schema)
        {
            schema.Create("package_notes", table =>
            {
                table.Id();
                table.String("text");
            });

            schema.Create("widgets", table =>
            {
                table.Id();
                table.String("name").Unique();
                table.Int("quantity");
                table.Timestamps();
            });
        }

        /// <inheritdoc />
        public override void Down(Schema schema)
        {
            schema.Drop("package_notes");
            schema.Drop("widgets");
        }
    }
}
