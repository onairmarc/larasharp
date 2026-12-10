using System.Data;
using System.Data.Common;
using System.Reflection;
using FluentMigrator;
using FluentMigrator.Expressions;
using FluentMigrator.Model;
using FluentMigrator.Runner;
using FluentMigrator.Runner.Generators;

namespace Laravel.Database.Internal;

internal sealed class MigrationIdentityReservations(
    LaravelMigrationCatalog catalog,
    IMigrationProcessor processor,
    IGeneratorAccessor generator,
    IVersionLoader versions,
    IMigrationInformationLoader loader,
    IMigrationParameterSyntax parameterSyntax,
    IServiceProvider services)
{
    public void ValidateAndReserve()
    {
        loader.LoadMigrations();
        var identities = catalog.Types.Select(type =>
        {
            var metadata = type.GetCustomAttribute<MigrationVersionAttribute>()
                           ?? throw new InvalidOperationException($"Migration {type.FullName} has no migration version.");
            if (!MigrationServiceCollectionExtensions.IsValidId(metadata.MigrationId))
                throw Failure($"Migration {type.FullName} has an invalid migration ID.", new MigrationFailureContext(metadata.Version, null, null));

            return new Identity(metadata.Version, catalog.Origin(type, metadata), metadata.MigrationId);
        }).ToArray();
        var duplicateVersion = identities.GroupBy(identity => identity.Version).FirstOrDefault(group => group.Count() > 1);
        if (duplicateVersion is not null)
        {
            var identity = duplicateVersion.First();
            throw Failure($"Migration version {identity.Version} is declared more than once.",
                new MigrationFailureContext(identity.Version, identity.Origin, identity.Id));
        }

        var duplicateIdentity = identities.GroupBy(identity => (identity.Origin, identity.Id)).FirstOrDefault(group => group.Count() > 1);
        if (duplicateIdentity is not null)
        {
            var identity = duplicateIdentity.First();
            throw Failure($"Migration identity {identity.Origin}/{identity.Id} is declared under multiple versions.",
                new MigrationFailureContext(identity.Version, identity.Origin, identity.Id));
        }

        if (!processor.TableExists(null, "migration_identities"))
        {
            var table = new CreateTableExpression { TableName = "migration_identities" };
            table.Columns.Add(new ColumnDefinition
            {
                Name = "version", TableName = table.TableName, ModificationType = ColumnModificationType.Create,
                Type = DbType.Int64, IsPrimaryKey = true, IsNullable = false
            });
            table.Columns.Add(new ColumnDefinition
            {
                Name = "origin", TableName = table.TableName, ModificationType = ColumnModificationType.Create,
                Type = DbType.String, Size = 200, IsNullable = false
            });
            table.Columns.Add(new ColumnDefinition
            {
                Name = "migration_id", TableName = table.TableName, ModificationType = ColumnModificationType.Create,
                Type = DbType.String, Size = 200, IsNullable = false
            });
            processor.Process(table);
        }

        var existing = ReadIdentities();
        versions.LoadVersionInfo();
        foreach (var version in versions.VersionInfo.AppliedMigrations())
        {
            if (existing.All(identity => identity.Version != version))
                throw Failure($"Applied migration version {version} has no identity reservation.", new MigrationFailureContext(version, null, null));
        }

        foreach (var identity in identities)
        {
            var sameVersion = existing.FirstOrDefault(item => item.Version == identity.Version);
            if (sameVersion is not null && sameVersion != identity)
                throw Failure($"Migration version {identity.Version} conflicts with its reserved identity.",
                    new MigrationFailureContext(identity.Version, identity.Origin, identity.Id));
            if (existing.Any(item => item.Version != identity.Version && item.Origin == identity.Origin && item.Id == identity.Id))
                throw Failure($"Migration identity {identity.Origin}/{identity.Id} is reserved under another version.",
                    new MigrationFailureContext(identity.Version, identity.Origin, identity.Id));
        }

        foreach (var identity in identities.Where(identity => !existing.Contains(identity)))
        {
            try
            {
                Insert(identity);
            }
            catch (Exception error)
            {
                MigrationFailureContext.Attach(error, new MigrationFailureContext(identity.Version, identity.Origin, identity.Id));
                throw;
            }
        }
    }

    private List<Identity> ReadIdentities()
    {
        var result = new List<Identity>();
        processor.Process(new PerformDBOperationExpression
        {
            Operation = (connection, transaction) =>
            {
                using var command = connection.CreateCommand();
                command.Transaction = transaction;
                command.CommandText = $"SELECT {Column("version")}, {Column("origin")}, {Column("migration_id")} FROM {Table()}";
                using var reader = command.ExecuteReader();
                while (reader.Read())
                    result.Add(new Identity(Convert.ToInt64(reader.GetValue(0)), reader.GetString(1), reader.GetString(2)));
            }
        });
        return result;
    }

    private void Insert(Identity identity)
    {
        try
        {
            processor.Process(new PerformDBOperationExpression
            {
                Operation = (connection, transaction) =>
                {
                    using var command = connection.CreateCommand();
                    command.Transaction = transaction;
                    command.CommandText = $"INSERT INTO {Table()} ({Column("version")}, {Column("origin")}, {Column("migration_id")}) " +
                                          $"VALUES ({parameterSyntax.Placeholder(0)}, {parameterSyntax.Placeholder(1)}, {parameterSyntax.Placeholder(2)})";
                    AddParameter(command, parameterSyntax.ParameterName(0), identity.Version);
                    AddParameter(command, parameterSyntax.ParameterName(1), identity.Origin);
                    AddParameter(command, parameterSyntax.ParameterName(2), identity.Id);
                    command.ExecuteNonQuery();
                }
            });
        }
        catch (Exception error) when (IsUniqueViolation(error))
        {
            if (!ReadIdentities().Contains(identity))
                throw;
        }
    }

    private bool IsUniqueViolation(Exception error) =>
        error is DbException { SqlState: "23505" } ||
        services.GetService(typeof(IMigrationUniqueViolationDetector)) is IMigrationUniqueViolationDetector detector && detector.IsUniqueViolation(error);

    private static InvalidOperationException Failure(string message, MigrationFailureContext context)
    {
        var error = new InvalidOperationException(message);
        MigrationFailureContext.Attach(error, context);
        return error;
    }

    private string Table() => generator.Generator.Quoter.QuoteTableName("migration_identities");

    private string Column(string name) => generator.Generator.Quoter.QuoteColumnName(name);

    private static void AddParameter(IDbCommand command, string name, object value)
    {
        var parameter = command.CreateParameter();
        parameter.ParameterName = name;
        parameter.Value = value;
        command.Parameters.Add(parameter);
    }

    private sealed record Identity(long Version, string Origin, string Id);
}
