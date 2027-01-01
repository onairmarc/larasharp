using LaraSharp.Database.Migrations;
using LaraSharp.Database.Schemas;

namespace LaraSharp.Auth.Database.Migrations;

internal sealed class CreateServiceAccounts : Migration
{
    public static MigrationRegistration Registration
        => new("202612310002_create_service_accounts", () => new CreateServiceAccounts());

    protected override void Up(Schema schema)
        => schema.Create("service_accounts", table =>
        {
            table.Id();
            table.String("name", 255);
            table.Int("is_enabled").NativeOperation.ClrType = typeof(bool);
        });

    public override void Down(Schema schema)
        => schema.Drop("service_accounts");
}
