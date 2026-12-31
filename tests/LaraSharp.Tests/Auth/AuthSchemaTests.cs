using LaraSharp.Auth.Database.Migrations;
using Microsoft.EntityFrameworkCore.Migrations.Operations;
using Xunit;

namespace LaraSharp.Tests.Auth;

public sealed class AuthSchemaTests
{
    [Fact]
    public void CreateUsers_InitialMigration_PreservesOriginalSchema()
    {
        var migration = CreateUsers.Registration.CreateMigration();
        var table = Assert.Single(migration.UpOperations.OfType<CreateTableOperation>());
        Assert.Equal("users", table.Name);
        Assert.Equal("id", Assert.Single(Assert.IsType<AddPrimaryKeyOperation>(table.PrimaryKey).Columns));
        Assert.Equal(new[]
        {
            "id", "email", "normalized_email", "password_hash", "security_stamp", "concurrency_stamp",
            "email_verified_at", "lockout_end", "lockout_enabled", "access_failed_count"
        }, table.Columns.Select(column => column.Name));
        var index = Assert.Single(migration.UpOperations.OfType<CreateIndexOperation>());
        Assert.Equal("users", index.Table);
        Assert.True(index.IsUnique);
        Assert.Equal("normalized_email", Assert.Single(index.Columns));
        Assert.Equal("users", Assert.IsType<DropTableOperation>(Assert.Single(migration.DownOperations)).Name);
    }
}
