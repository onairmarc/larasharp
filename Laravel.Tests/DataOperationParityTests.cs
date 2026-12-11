using FluentMigrator.Builders.Delete;
using FluentMigrator.Builders.Execute;
using FluentMigrator.Builders.IfDatabase;
using FluentMigrator.Builders.Insert;
using FluentMigrator.Builders.Update;
using Laravel.Database;
using Laravel.Tests.TestSupport;
using Xunit;

namespace Laravel.Tests;

public class DataOperationParityTests
{
    private static readonly (Type Native, Type Owned, string Member, Type[] Parameters)[] MemberInventory =
    [
        (typeof(IInsertExpressionRoot), typeof(MigrationInsert), "IntoTable", [typeof(string)]),
        (typeof(IInsertDataOrInSchemaSyntax), typeof(MigrationInsertDataOrSchema), "InSchema", [typeof(string)]),
        (typeof(IInsertDataSyntax), typeof(MigrationInsertData), "Row", [typeof(object)]),
        (typeof(IInsertDataSyntax), typeof(MigrationInsertData), "Row", [typeof(IDictionary<string, object>)]),
        (typeof(IInsertDataSyntax), typeof(MigrationInsertData), "Rows", [typeof(object[])]),
        (typeof(IInsertDataSyntax), typeof(MigrationInsertData), "Rows", [typeof(IDictionary<string, object>[])]),
        (typeof(IUpdateExpressionRoot), typeof(MigrationUpdate), "Table", [typeof(string)]),
        (typeof(IUpdateSetOrInSchemaSyntax), typeof(MigrationUpdateSetOrSchema), "InSchema", [typeof(string)]),
        (typeof(IUpdateSetSyntax), typeof(MigrationUpdateSet), "Set", [typeof(object)]),
        (typeof(IUpdateSetSyntax), typeof(MigrationUpdateSet), "Set", [typeof(IDictionary<string, object>)]),
        (typeof(IUpdateWhereSyntax), typeof(MigrationUpdateWhere), "Where", [typeof(object)]),
        (typeof(IUpdateWhereSyntax), typeof(MigrationUpdateWhere), "Where", [typeof(IDictionary<string, object>)]),
        (typeof(IUpdateWhereSyntax), typeof(MigrationUpdateWhere), "AllRows", []),
        (typeof(IDeleteExpressionRoot), typeof(MigrationDelete), "FromTable", [typeof(string)]),
        (typeof(IDeleteDataOrInSchemaSyntax), typeof(MigrationDeleteDataOrSchema), "InSchema", [typeof(string)]),
        (typeof(IDeleteDataSyntax), typeof(MigrationDeleteData), "Row", [typeof(object)]),
        (typeof(IDeleteDataSyntax), typeof(MigrationDeleteData), "AllRows", []),
        (typeof(IDeleteDataSyntax), typeof(MigrationDeleteData), "IsNull", [typeof(string)]),
        (typeof(IExecuteExpressionRoot), typeof(MigrationExecute), "Sql", [typeof(string)]),
        (typeof(IExecuteExpressionRoot), typeof(MigrationExecute), "Sql", [typeof(string), typeof(IDictionary<string, string>)]),
        (typeof(IExecuteExpressionRoot), typeof(MigrationExecute), "Sql", [typeof(string), typeof(string)]),
        (typeof(IExecuteExpressionRoot), typeof(MigrationExecute), "Sql", [typeof(string), typeof(string), typeof(IDictionary<string, string>)]),
        (typeof(IExecuteExpressionRoot), typeof(MigrationExecute), "Script", [typeof(string)]),
        (typeof(IExecuteExpressionRoot), typeof(MigrationExecute), "Script", [typeof(string), typeof(IDictionary<string, string>)]),
        (typeof(IExecuteExpressionRoot), typeof(MigrationExecute), "EmbeddedScript", [typeof(string)]),
        (typeof(IExecuteExpressionRoot), typeof(MigrationExecute), "EmbeddedScript", [typeof(string), typeof(IDictionary<string, string>)]),
        (typeof(IExecuteExpressionRoot), typeof(MigrationExecute), "WithConnection", [typeof(Action<System.Data.IDbConnection, System.Data.IDbTransaction>)]),
        (typeof(IExecuteExpressionRoot), typeof(MigrationExecute), "WithConnection", [typeof(Action<System.Data.IDbConnection, System.Data.IDbTransaction>), typeof(string)]),
        (typeof(IIfDatabaseExpressionRoot), typeof(MigrationIfDatabase), "get_Alter", []),
        (typeof(IIfDatabaseExpressionRoot), typeof(MigrationIfDatabase), "get_Create", []),
        (typeof(IIfDatabaseExpressionRoot), typeof(MigrationIfDatabase), "get_Delete", []),
        (typeof(IIfDatabaseExpressionRoot), typeof(MigrationIfDatabase), "get_Rename", []),
        (typeof(IIfDatabaseExpressionRoot), typeof(MigrationIfDatabase), "get_Insert", []),
        (typeof(IIfDatabaseExpressionRoot), typeof(MigrationIfDatabase), "get_Execute", []),
        (typeof(IIfDatabaseExpressionRoot), typeof(MigrationIfDatabase), "get_Schema", []),
        (typeof(IIfDatabaseExpressionRoot), typeof(MigrationIfDatabase), "get_Update", []),
        (typeof(IIfDatabaseExpressionRoot), typeof(MigrationIfDatabase), "Delegate", [typeof(Action)])
    ];

    [Fact]
    public void DataAndExecutionStages_PinnedNativeMembers_HaveOwnedEquivalents()
    {
        var mappings = new Dictionary<Type, Type>
        {
            [typeof(IInsertExpressionRoot)] = typeof(MigrationInsert),
            [typeof(IInsertDataOrInSchemaSyntax)] = typeof(MigrationInsertDataOrSchema),
            [typeof(IInsertDataSyntax)] = typeof(MigrationInsertData),
            [typeof(IUpdateExpressionRoot)] = typeof(MigrationUpdate),
            [typeof(IUpdateSetOrInSchemaSyntax)] = typeof(MigrationUpdateSetOrSchema),
            [typeof(IUpdateSetSyntax)] = typeof(MigrationUpdateSet),
            [typeof(IUpdateWhereSyntax)] = typeof(MigrationUpdateWhere),
            [typeof(IDeleteDataOrInSchemaSyntax)] = typeof(MigrationDeleteDataOrSchema),
            [typeof(IDeleteDataSyntax)] = typeof(MigrationDeleteData),
            [typeof(IExecuteExpressionRoot)] = typeof(MigrationExecute),
            [typeof(IIfDatabaseExpressionRoot)] = typeof(MigrationIfDatabase),
            [typeof(FluentMigrator.Builders.Alter.IAlterExpressionRoot)] = typeof(MigrationAlter),
            [typeof(FluentMigrator.Builders.Create.ICreateExpressionRoot)] = typeof(MigrationCreate),
            [typeof(IDeleteExpressionRoot)] = typeof(MigrationDelete),
            [typeof(FluentMigrator.Builders.Rename.IRenameExpressionRoot)] = typeof(MigrationRename),
            [typeof(FluentMigrator.Builders.Schema.ISchemaExpressionRoot)] = typeof(MigrationSchema),
            [typeof(void)] = typeof(void)
        };
        Type[] stages =
        [
            typeof(IInsertExpressionRoot), typeof(IInsertDataOrInSchemaSyntax), typeof(IInsertDataSyntax),
            typeof(IUpdateExpressionRoot), typeof(IUpdateSetOrInSchemaSyntax), typeof(IUpdateSetSyntax), typeof(IUpdateWhereSyntax),
            typeof(IDeleteDataOrInSchemaSyntax), typeof(IDeleteDataSyntax), typeof(IExecuteExpressionRoot), typeof(IIfDatabaseExpressionRoot)
        ];
        Type[] activeStages =
        [
            typeof(IInsertExpressionRoot), typeof(IInsertDataOrInSchemaSyntax), typeof(IInsertDataSyntax),
            typeof(IUpdateExpressionRoot), typeof(IUpdateSetOrInSchemaSyntax), typeof(IUpdateSetSyntax), typeof(IUpdateWhereSyntax),
            typeof(IDeleteDataOrInSchemaSyntax), typeof(IDeleteDataSyntax)
        ];

        foreach (var (native, owned, member, parameters) in MemberInventory)
        {
            var nativeMethod = native.GetMethod(member, parameters);
            var ownedMethod = owned.GetMethod(member, parameters);
            Assert.NotNull(nativeMethod);
            Assert.NotNull(ownedMethod);
            Assert.Equal(mappings.GetValueOrDefault(nativeMethod.ReturnType, nativeMethod.ReturnType), ownedMethod.ReturnType);
        }

        var inactiveStages = stages.Except(activeStages).ToArray();
        var recordedMembers = MemberInventory.Where(entry => inactiveStages.Contains(entry.Native))
            .Select(entry => (Stage: entry.Native, Method: entry.Native.GetMethod(entry.Member, entry.Parameters)!)).ToHashSet();
        var omittedOverload = (typeof(IExecuteExpressionRoot),
            typeof(IExecuteExpressionRoot).GetMethod("Sql", [typeof(string), typeof(string)])!);
        Assert.Contains(omittedOverload, recordedMembers);

        var allStages = new[]
        {
            CreateConstraintParityTests.Mapping, CreateForeignKeyParityTests.Mapping, CreateIndexParityTests.Mapping,
            CreateSequenceParityTests.Mapping, CreateTableStageParityTests.Mapping, AlterTableStageParityTests.Mapping,
            ColumnEntryStageParityTests.Mapping, DeleteStageParityTests.Mapping, RenameStageParityTests.Mapping,
            SchemaInspectionParityTests.TypeMapping
        }.SelectMany(mapping => mapping).Concat(mappings).GroupBy(entry => entry.Key)
            .ToDictionary(group => group.Key, group => group.First().Value);
        allStages.Add(typeof(FluentMigrator.Builders.Create.Schema.ICreateSchemaOptionsSyntax), typeof(MigrationCreateSchemaOptions));
        var additiveDataStages = SchemaStageReachability.Reachable(typeof(IIfDatabaseExpressionRoot))
            .Where(type => !allStages.ContainsKey(type)).ToHashSet();
        Assert.Empty(SchemaStageReachability.Unmapped(typeof(IIfDatabaseExpressionRoot), allStages, additiveDataStages));
        var missingConditionalStage = allStages.Where(pair => pair.Key != typeof(IUpdateWhereSyntax))
            .ToDictionary(pair => pair.Key, pair => pair.Value);
        Assert.Contains(typeof(IUpdateWhereSyntax), SchemaStageReachability.Unmapped(typeof(IIfDatabaseExpressionRoot), missingConditionalStage, additiveDataStages));

        var incomplete = mappings.Where(pair => pair.Key != typeof(IInsertDataSyntax)).ToDictionary(pair => pair.Key, pair => pair.Value);
        Assert.Contains(typeof(IInsertDataSyntax), SchemaStageReachability.Unmapped(typeof(IInsertExpressionRoot), incomplete));

        var nativeConditions = typeof(FluentMigrator.MigrationBase).GetMethods()
            .Where(method => method.Name == nameof(MigrationOperations.IfDatabase)).ToArray();
        var ownedConditions = typeof(MigrationOperations).GetMethods()
            .Where(method => method.Name == nameof(MigrationOperations.IfDatabase)).ToArray();
        Assert.Equal(2, nativeConditions.Length);
        Assert.Equal(nativeConditions.Length, ownedConditions.Length);
        foreach (var method in nativeConditions)
        {
            var parameters = method.GetParameters().Select(parameter => parameter.ParameterType).ToArray();
            var equivalent = typeof(MigrationOperations).GetMethod(method.Name, parameters);
            Assert.NotNull(equivalent);
            Assert.Equal(typeof(MigrationIfDatabase), equivalent.ReturnType);
        }
    }
}
