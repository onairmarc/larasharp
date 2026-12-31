using LaraSharp.Database.Schemas;
using Microsoft.EntityFrameworkCore.Migrations;
using EFMigration = Microsoft.EntityFrameworkCore.Migrations.Migration;

namespace LaraSharp.Database.Migrations;

public abstract class Migration : EFMigration
{
    protected abstract void Up(Schema schema);

    public virtual void Down(Schema schema)
    {
    }

    protected override sealed void Up(MigrationBuilder migrationBuilder)
        => Up(new Schema(migrationBuilder));

    protected override sealed void Down(MigrationBuilder migrationBuilder)
        => Down(new Schema(migrationBuilder));
}
