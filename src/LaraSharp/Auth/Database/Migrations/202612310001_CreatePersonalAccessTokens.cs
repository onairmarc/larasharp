using LaraSharp.Database.Migrations;
using LaraSharp.Database.Schemas;
using Microsoft.EntityFrameworkCore.Migrations;
using Microsoft.EntityFrameworkCore.Migrations.Operations;
using Migration = LaraSharp.Database.Migrations.Migration;

namespace LaraSharp.Auth.Database.Migrations;

internal sealed class CreatePersonalAccessTokens : Migration
{
    public static MigrationRegistration Registration
        => new("202612310001_create_personal_access_tokens", () => new CreatePersonalAccessTokens());

    protected override void Up(Schema schema)
    {
        schema.Create("personal_access_tokens", table =>
        {
            table.Id();
            table.Long("user_id");
            table.String("name", 255);
            table.String("token", 64).Unique();
            var abilities = table.String("abilities").NativeOperation;
            abilities.MaxLength = null;
            abilities.ColumnType = "text";
            table.DateTime("last_used_at").Nullable();
            table.DateTime("expires_at").Nullable();
            table.DateTime("created_at");
            table.DateTime("updated_at");
            table.NativeOperation.ForeignKeys.Add(new AddForeignKeyOperation
            {
                Name = "FK_personal_access_tokens_users_user_id",
                Table = "personal_access_tokens",
                Columns = ["user_id"],
                PrincipalTable = "users",
                PrincipalColumns = ["id"],
                OnDelete = ReferentialAction.Cascade
            });
        });

        schema.Table("personal_access_tokens", table =>
        {
            table.Index("IX_personal_access_tokens_user_id", ["user_id"]);
            table.Index("IX_personal_access_tokens_expires_at", ["expires_at"]);
        });
    }

    public override void Down(Schema schema)
        => schema.Drop("personal_access_tokens");
}
