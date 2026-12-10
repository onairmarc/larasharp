using FluentMigrator.Builders.Create.Sequence;
using Laravel.Database;
using Laravel.Tests.TestSupport;
using Xunit;

namespace Laravel.Tests;

public class CreateSequenceParityTests
{
    internal static readonly IReadOnlyDictionary<Type, Type> Mapping = new Dictionary<Type, Type>
        {
            [typeof(ICreateSequenceInSchemaSyntax)] = typeof(MigrationCreateSequenceInSchema),
            [typeof(ICreateSequenceSyntax)] = typeof(MigrationCreateSequence),
            [typeof(string)] = typeof(string),
            [typeof(long)] = typeof(long)
        };

    internal static readonly (Type NativeTarget, Type LaravelStage, string Member, Type[] Parameters)[] MemberInventory =
        [
            (typeof(ICreateSequenceInSchemaSyntax), typeof(MigrationCreateSequenceInSchema), nameof(MigrationCreateSequenceInSchema.InSchema), [typeof(string)]),
            (typeof(ICreateSequenceSyntax), typeof(MigrationCreateSequence), nameof(MigrationCreateSequence.IncrementBy), [typeof(long)]),
            (typeof(ICreateSequenceSyntax), typeof(MigrationCreateSequence), nameof(MigrationCreateSequence.MinValue), [typeof(long)]),
            (typeof(ICreateSequenceSyntax), typeof(MigrationCreateSequence), nameof(MigrationCreateSequence.MaxValue), [typeof(long)]),
            (typeof(ICreateSequenceSyntax), typeof(MigrationCreateSequence), nameof(MigrationCreateSequence.StartWith), [typeof(long)]),
            (typeof(ICreateSequenceSyntax), typeof(MigrationCreateSequence), nameof(MigrationCreateSequence.Cache), [typeof(long)]),
            (typeof(ICreateSequenceSyntax), typeof(MigrationCreateSequence), nameof(MigrationCreateSequence.Cycle), [])
        ];

    [Fact]
    public void SequenceStages_PinnedMembers_HaveOwnedSignatures()
    {
        var typeMapping = Mapping;
        var inventory = MemberInventory;
        Assert.Equal(typeMapping.Keys.Where(type => type.IsInterface).Sum(type => type.GetMethods().Length), inventory.Length);
        Assert.Distinct(inventory.Select(entry => entry.NativeTarget.GetMethod(entry.Member, entry.Parameters)));
        foreach (var (nativeTarget, laravelStage, member, parameters) in inventory)
        {
            Assert.Equal(typeMapping[nativeTarget], laravelStage);
            Assert.NotNull(nativeTarget.GetMethod(member, parameters));
            Assert.NotNull(laravelStage.GetMethod(member, parameters));
        }

        Assert.Empty(SchemaStageReachability.Unmapped(typeof(ICreateSequenceInSchemaSyntax), typeMapping));
        var incomplete = typeMapping.Where(pair => pair.Key != typeof(ICreateSequenceSyntax))
            .ToDictionary(pair => pair.Key, pair => pair.Value);
        Assert.Contains(typeof(ICreateSequenceSyntax), SchemaStageReachability.Unmapped(typeof(ICreateSequenceInSchemaSyntax), incomplete));

        foreach (var (native, owned) in typeMapping.Where(pair => pair.Key.IsInterface))
        {
            var nativeMethods = native.GetMethods();
            var ownedMethods = owned.GetMethods();

            Assert.Equal(nativeMethods.Length, ownedMethods.Length);
            foreach (var method in nativeMethods)
            {
                Assert.True(typeMapping.TryGetValue(method.ReturnType, out var returnType));
                var parameterTypes = method.GetParameters().Select(parameter => typeMapping[parameter.ParameterType]).ToArray();
                var equivalent = owned.GetMethod(method.Name, parameterTypes);

                Assert.NotNull(equivalent);
                Assert.Equal(returnType, equivalent.ReturnType);
            }
        }
    }
}
