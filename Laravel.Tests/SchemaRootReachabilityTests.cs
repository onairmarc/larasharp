using FluentMigrator.Builders.Alter;
using FluentMigrator.Builders;
using FluentMigrator.Builders.Create;
using FluentMigrator.Builders.Create.Column;
using FluentMigrator.Builders.Create.Schema;
using FluentMigrator.Builders.Delete;
using FluentMigrator.Builders.Rename;
using FluentMigrator.Builders.Schema;
using Laravel.Database;
using Laravel.Tests.TestSupport;
using Xunit;

namespace Laravel.Tests;

public class SchemaRootReachabilityTests
{
    [Fact]
    public void SchemaAndRenameRoots_ReachableMembers_AreInventoried()
    {
        var roots = new[] { typeof(ISchemaExpressionRoot), typeof(IRenameExpressionRoot) };
        var reachableMembers = roots.SelectMany(root => SchemaStageReachability.Reachable(root))
            .SelectMany(stage => stage.GetMethods().Select(method => (NativeTarget: stage, Member: method.Name)))
            .ToHashSet();
        var inventory = SchemaInspectionParityTests.MemberInventory.Concat(RenameStageParityTests.MemberInventory)
            .Select(entry => (entry.NativeTarget, entry.Member))
            .ToHashSet();

        Assert.Empty(reachableMembers.Except(inventory));
        var omitted = (typeof(IRenameExpressionRoot), nameof(MigrationRename.Table));
        inventory.Remove(omitted);
        Assert.Contains(omitted, reachableMembers.Except(inventory));
    }

    [Fact]
    public void SchemaFamilies_RecordedStageMembers_AreReachableAndComplete()
    {
        var inventory = CreateConstraintParityTests.MemberInventory
            .Concat(CreateForeignKeyParityTests.MemberInventory)
            .Concat(CreateIndexParityTests.MemberInventory)
            .Concat(CreateSequenceParityTests.MemberInventory)
            .Concat(CreateTableStageParityTests.MemberInventory)
            .Concat(AlterTableStageParityTests.MemberInventory)
            .Concat(ColumnEntryStageParityTests.MemberInventory)
            .Concat(DeleteStageParityTests.MemberInventory)
            .ToArray();
        var reachableStages = new[] { typeof(ICreateExpressionRoot), typeof(IAlterExpressionRoot), typeof(IDeleteExpressionRoot) }
            .SelectMany(root => SchemaStageReachability.Reachable(root, new HashSet<Type> { typeof(IDeleteDataOrInSchemaSyntax) }))
            .ToHashSet();
        var inventoriedStages = inventory.Select(entry => entry.NativeTarget).ToHashSet();
        Assert.Empty(inventoriedStages.Except(reachableStages));

        var requiredMembers = reachableStages.SelectMany(stage => stage.GetMethods()
                .Where(method => method.ReturnType != typeof(IDeleteDataOrInSchemaSyntax))
                .Select(method => (Stage: stage, Method: method)))
            .ToHashSet();
        var recordedMembers = inventory.Select(entry => (Stage: entry.NativeTarget,
                Method: entry.NativeTarget.GetMethod(entry.Member, entry.Parameters) ?? throw new InvalidOperationException(entry.Member)))
            .ToHashSet();
        foreach (var entry in CreateRootParityTests.MemberInventory)
            recordedMembers.Add((typeof(ICreateExpressionRoot),
                typeof(ICreateExpressionRoot).GetMethod(entry.Member, entry.Parameters) ?? throw new InvalidOperationException(entry.Member)));
        foreach (var entry in DeleteRootParityTests.MemberInventory)
            recordedMembers.Add((typeof(IDeleteExpressionRoot),
                typeof(IDeleteExpressionRoot).GetMethod(entry.Member, entry.Parameters) ?? throw new InvalidOperationException(entry.Member)));
        foreach (var member in AlterRootParityTests.MemberInventory)
            recordedMembers.Add((typeof(IAlterExpressionRoot),
                typeof(IAlterExpressionRoot).GetMethod(member, [typeof(string)]) ?? throw new InvalidOperationException(member)));

        foreach (var stage in reachableStages.Where(stage => stage.IsGenericType))
        {
            var definition = stage.GetGenericTypeDefinition();
            if (definition == typeof(IColumnTypeSyntax<>) || definition == typeof(IColumnOptionSyntax<,>))
            {
                var entries = definition == typeof(IColumnTypeSyntax<>) ? ColumnStageParityTests.TypeInventory : ColumnStageParityTests.OptionInventory;
                foreach (var entry in entries)
                    recordedMembers.Add((stage, stage.GetMethod(entry.Member, entry.Parameters) ?? throw new InvalidOperationException(entry.Member)));
            }
            else if (definition == typeof(IForeignKeyCascadeSyntax<,>))
            {
                foreach (var member in ColumnStageParityTests.CascadeInventory)
                    recordedMembers.Add((stage, stage.GetMethod(member, [typeof(System.Data.Rule)]) ?? throw new InvalidOperationException(member)));
            }
        }
        Assert.Empty(requiredMembers.Except(recordedMembers));

        var rootMember = (typeof(ICreateExpressionRoot), typeof(ICreateExpressionRoot).GetMethod(nameof(MigrationCreate.Table), [typeof(string)])
            ?? throw new InvalidOperationException(nameof(MigrationCreate.Table)));
        var genericStage = typeof(IColumnTypeSyntax<ICreateColumnOptionSyntax>);
        var genericMember = (genericStage, genericStage.GetMethod("AsString", [typeof(int)]) ?? throw new InvalidOperationException("AsString"));
        recordedMembers.Remove(rootMember);
        recordedMembers.Remove(genericMember);
        Assert.Contains(rootMember, requiredMembers.Except(recordedMembers));
        Assert.Contains(genericMember, requiredMembers.Except(recordedMembers));
    }

    [Fact]
    public void SchemaRoots_ReachableStages_AreCoveredByFamilyMaps()
    {
        var createAndAlterMaps = new[]
        {
            CreateConstraintParityTests.Mapping,
            CreateForeignKeyParityTests.Mapping,
            CreateIndexParityTests.Mapping,
            CreateSequenceParityTests.Mapping,
            CreateTableStageParityTests.Mapping,
            AlterTableStageParityTests.Mapping,
            ColumnEntryStageParityTests.Mapping
        };
        var entries = createAndAlterMaps.SelectMany(map => map).GroupBy(pair => pair.Key).ToArray();
        foreach (var group in entries)
            Assert.Single(group.Select(pair => pair.Value).Distinct());

        var mapping = entries.ToDictionary(group => group.Key, group => group.First().Value);
        mapping.Add(typeof(ICreateExpressionRoot), typeof(MigrationCreate));
        mapping.Add(typeof(IAlterExpressionRoot), typeof(MigrationAlter));
        mapping.Add(typeof(ICreateSchemaOptionsSyntax), typeof(MigrationCreateSchemaOptions));
        mapping.Add(typeof(FluentMigrator.Model.IColumnDataType), typeof(MigrationColumnDataType));
        mapping.Add(typeof(FluentMigrator.SystemMethods), typeof(MigrationSystemMethod));

        foreach (var (native, owned) in mapping.Where(pair => pair.Key.IsGenericType && pair.Key.IsInterface))
        {
            var methods = native.GetMethods();
            Assert.Equal(methods.Length, owned.GetMethods().Length);
            foreach (var method in methods)
            {
                var parameters = method.GetParameters()
                    .Select(parameter => mapping.GetValueOrDefault(parameter.ParameterType, parameter.ParameterType))
                    .ToArray();
                var equivalent = owned.GetMethod(method.Name, parameters);
                Assert.NotNull(equivalent);
                Assert.Equal(mapping[method.ReturnType], equivalent.ReturnType);
            }
        }

        Assert.Empty(SchemaStageReachability.Unmapped(typeof(ICreateExpressionRoot), mapping));
        Assert.Empty(SchemaStageReachability.Unmapped(typeof(IAlterExpressionRoot), mapping));
        var omitted = typeof(IColumnTypeSyntax<ICreateColumnOptionSyntax>);
        var incomplete = mapping.Where(pair => pair.Key != omitted).ToDictionary(pair => pair.Key, pair => pair.Value);
        Assert.Contains(omitted, SchemaStageReachability.Unmapped(typeof(ICreateExpressionRoot), incomplete));
        Assert.Empty(SchemaStageReachability.Unmapped(typeof(IDeleteExpressionRoot), DeleteStageParityTests.Mapping,
            new HashSet<Type> { typeof(IDeleteDataOrInSchemaSyntax) }));
        Assert.Empty(SchemaStageReachability.Unmapped(typeof(IRenameExpressionRoot), RenameStageParityTests.Mapping));
        Assert.Empty(SchemaStageReachability.Unmapped(typeof(ISchemaExpressionRoot), SchemaInspectionParityTests.TypeMapping));
    }
}
