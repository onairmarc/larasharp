using LaraSharp.Database.Migrations;
using LaraSharp.Database.Schemas;

namespace LaraSharp.Auth.Database.Migrations;

internal sealed class AddPersonalAccessTokenCreatedAtIndex : Migration
{
    private const string IndexName = "IX_personal_access_tokens_created_at";

    public static MigrationRegistration Registration
        => new("202701010001_add_personal_access_token_created_at_index", () => new AddPersonalAccessTokenCreatedAtIndex());

    protected override void Up(Schema schema)
        => schema.Table("personal_access_tokens", table => table.Index(IndexName, ["created_at"]));

    public override void Down(Schema schema)
        => schema.Table("personal_access_tokens", table => table.DropIndex(IndexName));
}
