using LaraSharp.Database.Migrations;
using LaraSharp.Database.Schemas;
using Microsoft.EntityFrameworkCore.Migrations;
using Migration = LaraSharp.Database.Migrations.Migration;

namespace LaraSharp.Auth.Database.Migrations;

internal sealed class SupportServiceAccountTokens : Migration
{
    private const string Tokens = "personal_access_tokens";
    private const string OwnerKey = "FK_personal_access_tokens_users_user_id";
    private const string AccountKey = "FK_personal_access_tokens_service_accounts_service_account_id";
    private const string CreatorKey = "FK_personal_access_tokens_users_created_by";

    public static MigrationRegistration Registration
        => new("202612310003_support_service_account_tokens", () => new SupportServiceAccountTokens());

    protected override void Up(Schema schema)
    {
        var builder = schema.NativeBuilder;
        ChangeUserId(builder, nullable: true);
        builder.AddColumn<long>("service_account_id", Tokens, nullable: true);
        builder.AddColumn<long>("created_by", Tokens, nullable: true);
        builder.CreateIndex("IX_personal_access_tokens_service_account_id", Tokens, "service_account_id");
        builder.CreateIndex("IX_personal_access_tokens_created_by", Tokens, "created_by");
        builder.AddForeignKey(AccountKey, Tokens, "service_account_id", "service_accounts", principalColumn: "id", onDelete: ReferentialAction.Cascade);
        builder.AddForeignKey(CreatorKey, Tokens, "created_by", "users", principalColumn: "id", onDelete: ReferentialAction.SetNull);
    }

    public override void Down(Schema schema)
    {
        var builder = schema.NativeBuilder;
        // MySQL rejects a second scalar subquery row. Stop before any DDL if the old schema cannot represent every owner.
        builder.Sql("""
                    SELECT (
                        SELECT 1
                        UNION ALL
                        SELECT 1 WHERE EXISTS (
                            SELECT 1 FROM personal_access_tokens WHERE service_account_id IS NOT NULL OR user_id IS NULL
                        )
                    )
                    """);
        builder.DropForeignKey(CreatorKey, Tokens);
        builder.DropForeignKey(AccountKey, Tokens);
        builder.DropColumn("created_by", Tokens);
        builder.DropColumn("service_account_id", Tokens);
        ChangeUserId(builder, nullable: false);
    }

    private static void ChangeUserId(MigrationBuilder builder, bool nullable)
    {
        builder.DropForeignKey(OwnerKey, Tokens);
        builder.AlterColumn<long>("user_id", Tokens, nullable: nullable, oldClrType: typeof(long), oldNullable: !nullable);
        builder.AddForeignKey(OwnerKey, Tokens, "user_id", "users", principalColumn: "id", onDelete: ReferentialAction.Cascade);
    }
}
