using LaraSharp.Database.Migrations;
using LaraSharp.Database.Schemas;
using Migration = LaraSharp.Database.Migrations.Migration;

namespace LaraSharp.Auth.Database.Migrations;

internal sealed class CreateUsers : Migration
{
    public static MigrationRegistration Registration
        => new("202612280001_create_users", () => new CreateUsers());

    protected override void Up(Schema schema)
        => schema.Create("users", table =>
        {
            table.Id();
            table.String("email", 256);
            table.String("normalized_email", 256).Unique();
            table.String("password_hash").Nullable().NativeOperation.MaxLength = null;
            table.String("security_stamp", 36);
            table.String("concurrency_stamp", 36);
            table.DateTime("email_verified_at").Nullable();
            table.DateTime("lockout_end").Nullable();
            table.Int("lockout_enabled").NativeOperation.ClrType = typeof(bool);
            table.Int("access_failed_count");
        });

    public override void Down(Schema schema)
        => schema.Drop("users");
}
