using FluentMigrator;

namespace Laravel.ExampleApp.Database;

[Migration(20261208001)]
public sealed class CreateItems : Migration
{
    public override void Up()
        => Create
            .Table("items")
            .WithColumn("id").AsInt64().PrimaryKey().Identity()
            .WithColumn("name").AsString(255).NotNullable();

    public override void Down() => Delete.Table("items");
}
