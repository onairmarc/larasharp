using FluentMigrator.Builders;
using FluentMigrator.Builders.Delete;
using FluentMigrator.Builders.Delete.Column;
using FluentMigrator.Builders.Delete.Constraint;
using FluentMigrator.Builders.Delete.DefaultConstraint;
using FluentMigrator.Builders.Delete.ForeignKey;
using FluentMigrator.Builders.Delete.Index;
using Laravel.Database;
using Xunit;

namespace Laravel.Tests;

public class DeleteRootParityTests
{
    internal static readonly (string Member, Type[] Parameters)[] MemberInventory =
    [
        (nameof(MigrationDelete.FromTable), [typeof(string)]),
        (nameof(MigrationDelete.Schema), [typeof(string)]),
        (nameof(MigrationDelete.Table), [typeof(string)]),
        (nameof(MigrationDelete.Column), [typeof(string)]),
        (nameof(MigrationDelete.Index), []),
        (nameof(MigrationDelete.Index), [typeof(string)]),
        (nameof(MigrationDelete.PrimaryKey), [typeof(string)]),
        (nameof(MigrationDelete.UniqueConstraint), []),
        (nameof(MigrationDelete.UniqueConstraint), [typeof(string)]),
        (nameof(MigrationDelete.DefaultConstraint), []),
        (nameof(MigrationDelete.ForeignKey), []),
        (nameof(MigrationDelete.ForeignKey), [typeof(string)]),
        (nameof(MigrationDelete.Sequence), [typeof(string)])
    ];

    [Fact]
    public void SchemaOperations_PinnedDeleteRootMembers_HaveOwnedSignatures()
    {
        var returnTypes = new Dictionary<Type, Type>
        {
            [typeof(void)] = typeof(void),
            [typeof(IDeleteDataOrInSchemaSyntax)] = typeof(MigrationDeleteDataOrSchema),
            [typeof(IIfExistsOrInSchemaSyntax)] = typeof(MigrationDeleteTable),
            [typeof(IDeleteColumnFromTableSyntax)] = typeof(MigrationDeleteColumn),
            [typeof(IDeleteIndexForTableSyntax)] = typeof(MigrationDeleteIndex),
            [typeof(IDeleteConstraintOnTableSyntax)] = typeof(MigrationDeleteConstraint),
            [typeof(IDeleteDefaultConstraintOnTableSyntax)] = typeof(MigrationDeleteDefaultConstraint),
            [typeof(IDeleteForeignKeyFromTableSyntax)] = typeof(MigrationDeleteForeignKey),
            [typeof(IDeleteForeignKeyOnTableSyntax)] = typeof(MigrationDeleteNamedForeignKey),
            [typeof(IInSchemaSyntax)] = typeof(MigrationDeleteInSchema)
        };
        var inventory = MemberInventory;
        Assert.Distinct(inventory.Select(entry => typeof(IDeleteExpressionRoot).GetMethod(entry.Member, entry.Parameters)));
        foreach (var (member, parameters) in inventory)
        {
            var method = typeof(IDeleteExpressionRoot).GetMethod(member, parameters);
            var owned = typeof(MigrationDelete).GetMethod(member, parameters);

            Assert.NotNull(method);
            Assert.NotNull(owned);
            Assert.True(returnTypes.TryGetValue(method.ReturnType, out var returnType));
            Assert.Equal(returnType, owned.ReturnType);
        }
    }
}
