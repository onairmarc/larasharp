using FluentMigrator.Runner.Conventions;
using FluentMigrator.Runner.Initialization;
using FluentMigrator.Runner.VersionTableInfo;
using Microsoft.Extensions.Options;

namespace Laravel.Database.Internal;

internal sealed class LaravelVersionTableMetaData(
    IConventionSet conventions,
    IOptions<RunnerOptions> options) : DefaultVersionTableMetaData(conventions, options)
{
    public override string TableName => "migrations";

    public override string UniqueIndexName => "UC_migrations_Version";
}
