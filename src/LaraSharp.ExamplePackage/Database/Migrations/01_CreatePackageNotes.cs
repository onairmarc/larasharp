using LaraSharp.Database.Migrations;
using LaraSharp.Database.Schemas;
using Migration = LaraSharp.Database.Migrations.Migration;

namespace LaraSharp.ExamplePackage.Database.Migrations;

public sealed class CreatePackageNotes : Migration
{
    public static MigrationRegistration Registration
        => new("202612190002_create_package_notes", () => new CreatePackageNotes());

    protected override void Up(Schema schema)
        => schema.Create("package_notes", table =>
        {
            table.Id();
            table.String("text");
        });

    public override void Down(Schema schema)
        => schema.Drop("package_notes");
}