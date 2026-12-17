using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Migrations;

namespace Laravel.Database.Migrations;

public interface IGeneratedMigration
{
    void Initialize(DbContext context);

    void CollectSchema(MigrationBuilder builder);
}
