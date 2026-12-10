using FluentMigrator.Builders.Alter;
using FluentMigrator.Builders.Create;
using FluentMigrator.Builders.Delete;
using FluentMigrator.Builders.Execute;
using FluentMigrator.Builders.Insert;
using FluentMigrator.Builders.Rename;
using FluentMigrator.Builders.Schema;
using FluentMigrator.Builders.Update;
using Laravel.Database;
using Xunit;

namespace Laravel.Tests;

public class MigrationRootInventoryTests
{
    private static readonly (string Name, Type Native, Type Owned)[] Roots =
    [
        ("Alter", typeof(IAlterExpressionRoot), typeof(MigrationAlter)),
        ("Create", typeof(ICreateExpressionRoot), typeof(MigrationCreate)),
        ("Delete", typeof(IDeleteExpressionRoot), typeof(MigrationDelete)),
        ("Execute", typeof(IExecuteExpressionRoot), typeof(MigrationExecute)),
        ("Insert", typeof(IInsertExpressionRoot), typeof(MigrationInsert)),
        ("Rename", typeof(IRenameExpressionRoot), typeof(MigrationRename)),
        ("Schema", typeof(ISchemaExpressionRoot), typeof(MigrationSchema)),
        ("Update", typeof(IUpdateExpressionRoot), typeof(MigrationUpdate))
    ];

    [Fact]
    public void MigrationRoots_PinnedProperties_AreInventoriedAndOwned()
    {
        var nativeRoots = typeof(FluentMigrator.Migration).GetProperties()
            .Where(property => property.PropertyType.Namespace?.StartsWith("FluentMigrator.Builders", StringComparison.Ordinal) == true)
            .ToArray();

        Assert.Equal(nativeRoots.Length, Roots.Length);
        foreach (var (name, native, owned) in Roots)
        {
            Assert.Equal(native, Assert.Single(nativeRoots, property => property.Name == name).PropertyType);
            Assert.Equal(owned, typeof(MigrationOperations).GetProperty(name)!.PropertyType);
        }
    }
}
