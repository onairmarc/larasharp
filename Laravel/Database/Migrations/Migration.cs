using Laravel.Database.Schemas;
using Microsoft.EntityFrameworkCore.Migrations;
using EFMigration = Microsoft.EntityFrameworkCore.Migrations.Migration;

namespace Laravel.Database.Migrations;

public abstract class Migration : EFMigration
{
    protected abstract void Up(Schema schema);

    public virtual void Down(Schema schema)
        => throw new NotSupportedException("This migration is irreversible.");

    protected override sealed void Up(MigrationBuilder migrationBuilder)
        => Up(new Schema(migrationBuilder));

    protected override sealed void Down(MigrationBuilder migrationBuilder)
        => Down(new Schema(migrationBuilder));
}