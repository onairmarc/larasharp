using LaraSharp.Database.Migrations;
using LaraSharp.Database.Schemas;
using Microsoft.EntityFrameworkCore.Migrations;
using Microsoft.EntityFrameworkCore.Migrations.Operations;
using Migration = LaraSharp.Database.Migrations.Migration;

namespace LaraSharp.Auth.Database.Migrations;

internal sealed class CreateRBACTables : Migration
{
    public static MigrationRegistration Registration
        => new("202612310004_create_RBAC_tables", () => new CreateRBACTables());

    protected override void Up(Schema schema)
    {
        CreateCatalog(schema, "roles");
        CreateCatalog(schema, "permissions");
        CreateAssignments(schema, "role_user", "user_id", "users", "role_id", "roles", scoped: true);
        CreateAssignments(schema, "role_service_account", "service_account_id", "service_accounts", "role_id", "roles", scoped: true);
        CreateAssignments(schema, "permission_role", "role_id", "roles", "permission_id", "permissions", scoped: false);
    }

    public override void Down(Schema schema)
    {
        schema.Drop("permission_role");
        schema.Drop("role_service_account");
        schema.Drop("role_user");
        schema.Drop("permissions");
        schema.Drop("roles");
    }

    private static void CreateCatalog(Schema schema, string name)
    {
        schema.Create(name, table =>
        {
            table.Id();
            var column = table.String("name", 255).Unique();

            if (schema.NativeBuilder.ActiveProvider == "Pomelo.EntityFrameworkCore.MySql")
            {
                column.NativeOperation.Collation = "utf8mb4_bin";
            }

            table.String("display_name", 255).Nullable();
            table.String("description", 1024).Nullable();
            table.Timestamps();
        });
    }

    private static void CreateAssignments(Schema schema, string name, string ownerId, string owners, string grantId, string grants, bool scoped)
    {
        schema.Create(name, table =>
        {
            table.Long(ownerId);

            if (scoped)
            {
                table.Long("team_id");
            }

            table.Long(grantId);
            table.NativeOperation.PrimaryKey = new AddPrimaryKeyOperation
            {
                Name = $"PK_{name}",
                Table = name,
                Columns = scoped ? [ownerId, "team_id", grantId] : [ownerId, grantId]
            };
            table.NativeOperation.ForeignKeys.Add(ForeignKey(name, ownerId, owners));
            table.NativeOperation.ForeignKeys.Add(ForeignKey(name, grantId, grants));
        });
        schema.Table(name, table => table.Index($"IX_{name}_{grantId}", [grantId]));
    }

    private static AddForeignKeyOperation ForeignKey(string table, string column, string principal)
        => new()
        {
            Name = $"FK_{table}_{principal}_{column}",
            Table = table,
            Columns = [column],
            PrincipalTable = principal,
            PrincipalColumns = ["id"],
            OnDelete = ReferentialAction.Cascade
        };
}