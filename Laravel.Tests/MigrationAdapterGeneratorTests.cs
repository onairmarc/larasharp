using FluentMigrator.Builders.Insert;
using Laravel.Database;
using Laravel.Generators;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;
using System.Reflection;
using Xunit;

namespace Laravel.Tests;

public class MigrationAdapterGeneratorTests
{
    [Fact]
    public void InactiveCatalog_ContainsAllMappedChildSignatures()
    {
        var mappings = new[]
        {
            CreateTableStageParityTests.Mapping, CreateIndexParityTests.Mapping, CreateForeignKeyParityTests.Mapping,
            CreateConstraintParityTests.Mapping, CreateSequenceParityTests.Mapping, AlterTableStageParityTests.Mapping,
            ColumnEntryStageParityTests.Mapping
        };
        var types = mappings.SelectMany(mapping => mapping.Keys)
            .Where(type => type.IsInterface && type.Namespace?.StartsWith("FluentMigrator.Builders", StringComparison.Ordinal) == true)
            .Select(type => type.IsGenericType ? type.GetGenericTypeDefinition() : type)
            .Distinct();
        var compilation = CreateCompilation("");
        var generator = typeof(MigrationAdapterGenerator).Assembly;
        var contract = generator.GetType("Laravel.Generators.MigrationAdapterContract")!;
        var catalog = ((ValueTuple<string, string>[])contract.GetField("InactiveBaseline", BindingFlags.Static | BindingFlags.NonPublic)!
            .GetValue(null)!).ToHashSet();
        var formatter = generator.GetType("Laravel.Generators.MigrationAdapterBaseline")!
            .GetMethod("BaselineSignature", BindingFlags.Static | BindingFlags.NonPublic)!;
        var missing = new List<string>();

        foreach (var type in types)
        {
            var stage = type.FullName!;
            var symbol = compilation.GetTypeByMetadataName(stage)!;
            var methods = symbol.GetMembers().SelectMany(member => member switch
            {
                IMethodSymbol method => new[] { method },
                IPropertySymbol property => new[] { property.GetMethod, property.SetMethod }.OfType<IMethodSymbol>(),
                _ => Enumerable.Empty<IMethodSymbol>()
            });
            foreach (var method in methods)
            {
                var signature = (string)formatter.Invoke(null, [method])!;
                if (!catalog.Contains((stage, signature)))
                    missing.Add($"(\"{stage}\", \"{signature}\"),");
            }
        }

        Assert.True(missing.Count == 0, string.Join(Environment.NewLine, missing));
    }

    [Fact]
    public void Generator_ChangedGenericColumnMember_ReportsError()
    {
        const string source = """
            namespace Laravel.Database { public class MigrationOperations {} }
            namespace FluentMigrator.Builders
            {
                public interface IColumnTypeSyntax<TNext> { void AsBoolean(); }
            }
            """;
        GeneratorDriver driver = CSharpGeneratorDriver.Create(new MigrationAdapterGenerator().AsSourceGenerator());

        driver = driver.RunGenerators(CreateCompilation(source), TestContext.Current.CancellationToken);

        Assert.Contains(driver.GetRunResult().Diagnostics, diagnostic => diagnostic.Id == "LARAVEL102" &&
            diagnostic.Severity == DiagnosticSeverity.Error && diagnostic.GetMessage().Contains("AsBoolean", StringComparison.Ordinal));
        Assert.Empty(driver.GetRunResult().Results.Single().GeneratedSources);
    }

    [Fact]
    public void Generator_ChangedGenericColumnDefault_ReportsError()
    {
        const string source = """
            namespace Laravel.Database { public class MigrationOperations {} }
            namespace FluentMigrator.Builders
            {
                public interface IColumnOptionSyntax<TNext, TNextFk> { TNext Computed(string expression, bool stored = true); }
            }
            """;
        GeneratorDriver driver = CSharpGeneratorDriver.Create(new MigrationAdapterGenerator().AsSourceGenerator());

        driver = driver.RunGenerators(CreateCompilation(source), TestContext.Current.CancellationToken);

        Assert.Contains(driver.GetRunResult().Diagnostics, diagnostic => diagnostic.Id == "LARAVEL102" &&
            diagnostic.Severity == DiagnosticSeverity.Error && diagnostic.GetMessage().Contains("Computed", StringComparison.Ordinal));
        Assert.Empty(driver.GetRunResult().Results.Single().GeneratedSources);
    }

    [Fact]
    public void GeneratedPublicApi_ContainsFrozenSignatures()
    {
        var types = typeof(MigrationInsert).Assembly.GetExportedTypes()
            .Where(type => type.IsInterface && type.Namespace == "Laravel.Database")
            .Where(type => type.Name.StartsWith("Migration", StringComparison.Ordinal) ||
                type.Name.StartsWith("Rename", StringComparison.Ordinal));
        var actual = types.SelectMany(type => type.GetInterfaces().Append(type).SelectMany(parent => parent.GetMethods())
            .Select(method => $"{type.Name}.{method.Name}({string.Join(",", method.GetParameters().Select(ParameterName))}):{ApiType(method.ReturnType)}"))
            .ToHashSet(StringComparer.Ordinal);
        var expected = File.ReadAllLines(Path.Combine(AppContext.BaseDirectory, "TestSupport", "MigrationPublicApi.txt"));

        Assert.Subset(actual, expected.ToHashSet(StringComparer.Ordinal));
    }

    private static string ParameterName(ParameterInfo parameter) =>
        (parameter.IsDefined(typeof(ParamArrayAttribute)) ? "params " : "") + ApiType(parameter.ParameterType) +
        (parameter.HasDefaultValue ? $"={parameter.DefaultValue}" : "");

    private static string ApiType(Type type)
    {
        if (type.IsArray)
            return ApiType(type.GetElementType()!) + "[]";
        if (type.IsGenericType)
            return type.Name.Split('`')[0] + "<" + string.Join(",", type.GetGenericArguments().Select(ApiType)) + ">";
        if (type == typeof(string))
            return "string";
        if (type == typeof(object))
            return "object";
        return type == typeof(void) ? "void" : type.Name;
    }

    [Fact]
    public void Generator_LibraryCompilation_EmitsEveryMappedStageOnce()
    {
        var compilation = CreateCompilation("namespace Laravel.Database { public class MigrationOperations {} }");
        var first = Run(compilation);
        var second = Run(compilation);

        Assert.Equal(first, second);
        var declarations = CSharpSyntaxTree.ParseText(first, cancellationToken: TestContext.Current.CancellationToken)
            .GetRoot(TestContext.Current.CancellationToken).DescendantNodes().OfType<TypeDeclarationSyntax>().ToArray();
        var interfaces = declarations.OfType<InterfaceDeclarationSyntax>().Select(type => type.Identifier.ValueText).ToArray();
        var adapters = declarations.OfType<ClassDeclarationSyntax>().Select(type => type.Identifier.ValueText).ToArray();
        var contract = typeof(MigrationAdapterGenerator).Assembly.GetType("Laravel.Generators.MigrationAdapterContract")!;
        foreach (var catalog in new[] { "Stages", "ColumnStages" })
        {
            var stages = (Array)contract.GetField(catalog, BindingFlags.Static | BindingFlags.NonPublic)!.GetValue(null)!;
            foreach (var stage in stages)
            {
                var type = stage!.GetType();
                var owned = (string)type.GetProperty("Owned", BindingFlags.Instance | BindingFlags.NonPublic)!.GetValue(stage)!;
                var adapter = (string)type.GetProperty("Adapter", BindingFlags.Instance | BindingFlags.NonPublic)!.GetValue(stage)!;
                Assert.Single(interfaces, name => name == owned.Split('<')[0]);
                Assert.Single(adapters, name => name == adapter);
            }
        }
        foreach (var family in new[] { "Insert", "Update", "Delete", "Create", "Alter", "Rename", "Schema", "Execute", "IfDatabase" })
            Assert.Single(interfaces, name => name == "Migration" + family);
        foreach (var contractName in new[] { "MigrationColumnType", "MigrationColumnOptions", "MigrationColumnCascade", "MigrationCreateTableColumnOptions" })
            Assert.Single(interfaces, name => name == contractName);
        foreach (var cascade in new[] { "CreateColumn", "AlterColumn", "AlterTableColumn", "CreateTableColumn" })
        {
            Assert.Single(interfaces, name => name == "Migration" + cascade + "Cascade");
            Assert.Single(adapters, name => name == cascade + "Cascade");
        }
    }

    [Fact]
    public void Generator_ConsumerCompilation_DoesNotGenerateAdapters()
    {
        var compilation = CreateCompilation("public class Consumer {}")
            .AddReferences(MetadataReference.CreateFromFile(typeof(MigrationOperations).Assembly.Location));
        GeneratorDriver driver = CSharpGeneratorDriver.Create(new MigrationAdapterGenerator().AsSourceGenerator());

        driver = driver.RunGenerators(compilation, TestContext.Current.CancellationToken);

        Assert.Empty(driver.GetRunResult().Results.Single().GeneratedSources);
        Assert.Empty(driver.GetRunResult().Diagnostics);
    }

    [Theory]
    [InlineData("")]
    [InlineData("void IntoTable(string name);")]
    [InlineData("IInsertDataOrInSchemaSyntax IntoTable(object name);")]
    [InlineData("IInsertDataOrInSchemaSyntax IntoTable(ref string name);")]
    public void Generator_ChangedPinnedMember_ReportsError(string member)
    {
        var source = "namespace Laravel.Database { public class MigrationOperations {} } " +
            "namespace FluentMigrator.Builders.Insert { public interface IInsertExpressionRoot { " + member + " } }";
        var compilation = CreateCompilation(source);
        GeneratorDriver driver = CSharpGeneratorDriver.Create(new MigrationAdapterGenerator().AsSourceGenerator());

        driver = driver.RunGenerators(compilation, TestContext.Current.CancellationToken);
        var result = driver.GetRunResult();

        Assert.Contains(result.Diagnostics, diagnostic => diagnostic.Id == "LARAVEL102" && diagnostic.Severity == DiagnosticSeverity.Error);
        Assert.Empty(result.Results.Single().GeneratedSources);
    }

    [Fact]
    public void Generator_MissingDeleteRoot_ReportsError()
    {
        var compilation = CreateCompilation("namespace Laravel.Database { public class MigrationOperations {} }", includeFluentMigrator: false);
        GeneratorDriver driver = CSharpGeneratorDriver.Create(new MigrationAdapterGenerator().AsSourceGenerator());

        driver = driver.RunGenerators(compilation, TestContext.Current.CancellationToken);

        Assert.Contains(driver.GetRunResult().Diagnostics, diagnostic => diagnostic.Id == "LARAVEL100" &&
            diagnostic.GetMessage().Contains("IDeleteExpressionRoot", StringComparison.Ordinal));
    }

    [Fact]
    public void Generator_ChangedDeleteMember_ReportsError()
    {
        const string source = """
            namespace Laravel.Database { public class MigrationOperations {} }
            namespace FluentMigrator.Builders.Delete
            {
                public interface IDeleteExpressionRoot { string Schema(string name); }
            }
            """;
        GeneratorDriver driver = CSharpGeneratorDriver.Create(new MigrationAdapterGenerator().AsSourceGenerator());

        driver = driver.RunGenerators(CreateCompilation(source), TestContext.Current.CancellationToken);

        Assert.Contains(driver.GetRunResult().Diagnostics, diagnostic => diagnostic.Id == "LARAVEL102" &&
            diagnostic.GetMessage().Contains("IDeleteExpressionRoot.Schema", StringComparison.Ordinal));
        Assert.Empty(driver.GetRunResult().Results.Single().GeneratedSources);
    }

    [Fact]
    public void Generator_ChangedCreateMember_ReportsError()
    {
        const string source = """
            namespace Laravel.Database { public class MigrationOperations {} }
            namespace FluentMigrator.Builders.Create
            {
                public interface ICreateExpressionRoot { void Schema(string name); }
            }
            """;
        GeneratorDriver driver = CSharpGeneratorDriver.Create(new MigrationAdapterGenerator().AsSourceGenerator());

        driver = driver.RunGenerators(CreateCompilation(source), TestContext.Current.CancellationToken);

        Assert.Contains(driver.GetRunResult().Diagnostics, diagnostic => diagnostic.Id == "LARAVEL102" &&
            diagnostic.GetMessage().Contains("ICreateExpressionRoot.Schema", StringComparison.Ordinal));
        Assert.Empty(driver.GetRunResult().Results.Single().GeneratedSources);
    }

    [Fact]
    public void Generator_AdditionalInheritedCollision_ReportsInformation()
    {
        const string source = """
            namespace Laravel.Database { public class MigrationOperations {} }
            namespace FluentMigrator.Builders.Insert
            {
                public interface IInsertDataOrInSchemaSyntax : IInsertDataSyntax
                {
                    IInsertDataSyntax InSchema(string name);
                    new IInsertDataSyntax Row(object record);
                }
            }
            """;
        GeneratorDriver driver = CSharpGeneratorDriver.Create(new MigrationAdapterGenerator().AsSourceGenerator());

        driver = driver.RunGenerators(CreateCompilation(source), TestContext.Current.CancellationToken);

        Assert.Contains(driver.GetRunResult().Diagnostics, diagnostic => diagnostic.Id == "LARAVEL101" &&
            diagnostic.GetMessage().Contains("Row", StringComparison.Ordinal));
        Assert.DoesNotContain(driver.GetRunResult().Diagnostics, diagnostic => diagnostic.Severity == DiagnosticSeverity.Error);
    }

    [Fact]
    public void Generator_AdditionalProperty_ForwardsAccessors()
    {
        const string source = """
            namespace Laravel.Database { public class MigrationOperations {} }
            namespace FluentMigrator.Builders.Insert
            {
                public interface IInsertExpressionRoot
                {
                    IInsertDataOrInSchemaSyntax IntoTable(string name);
                    string Description { get; set; }
                }
            }
            """;

        var generated = Run(CreateCompilation(source));

        Assert.Contains("string Description { get; set; }", generated);
        Assert.Contains("get => builder.Description; set => builder.Description = value;", generated);
    }

    [Fact]
    public void Generator_AdditionalMembers_EmitsSupportedAndReportsUnsupported()
    {
        const string source = """
            namespace Laravel.Database { public class MigrationOperations {} }
            namespace FluentMigrator.Builders.Insert
            {
                public interface ExtraStage { }
                public interface IInsertExpressionRoot
                {
                    IInsertDataOrInSchemaSyntax IntoTable(string name);
                    string Describe(string name);
                    int Unsupported(int number);
                    ExtraStage Extra();
                    string Optional(string name = "");
                }
            }
            """;
        var compilation = CreateCompilation(source);
        GeneratorDriver driver = CSharpGeneratorDriver.Create(new MigrationAdapterGenerator().AsSourceGenerator());

        driver = driver.RunGenerators(compilation, TestContext.Current.CancellationToken);
        var result = driver.GetRunResult();
        var generated = result.Results.Single().GeneratedSources.Single().SourceText.ToString();

        Assert.Contains("Describe(", generated);
        Assert.DoesNotContain("Unsupported(", generated);
        Assert.DoesNotContain("Extra(", generated);
        Assert.DoesNotContain("Optional(", generated);
        Assert.Contains(result.Diagnostics, diagnostic => diagnostic.Id == "LARAVEL101" && diagnostic.Severity == DiagnosticSeverity.Info);
        Assert.DoesNotContain(result.Diagnostics, diagnostic => diagnostic.Severity == DiagnosticSeverity.Error);
    }

    [Fact]
    public void Generator_UnsupportedDeleteAddition_ReportsInformation()
    {
        const string source = """
            namespace Laravel.Database { public class MigrationOperations {} }
            namespace FluentMigrator.Builders.Delete
            {
                public interface IDeleteDataOrInSchemaSyntax : IDeleteDataSyntax
                {
                    IDeleteDataSyntax InSchema(string name);
                }
                public interface IDeleteDataSyntax
                {
                    IDeleteDataSyntax Row(object data);
                    void AllRows();
                    void IsNull(string name);
                    int Unsupported(int number);
                }
            }
            """;
        GeneratorDriver driver = CSharpGeneratorDriver.Create(new MigrationAdapterGenerator().AsSourceGenerator());

        driver = driver.RunGenerators(CreateCompilation(source), TestContext.Current.CancellationToken);
        var result = driver.GetRunResult();

        Assert.Contains(result.Diagnostics, diagnostic => diagnostic.Id == "LARAVEL101" &&
            diagnostic.Severity == DiagnosticSeverity.Info && diagnostic.GetMessage().Contains("Unsupported", StringComparison.Ordinal));
        Assert.DoesNotContain(result.Diagnostics, diagnostic => diagnostic.Severity == DiagnosticSeverity.Error);
        Assert.DoesNotContain("Unsupported(", result.Results.Single().GeneratedSources.Single().SourceText.ToString());
    }

    private static CSharpCompilation CreateCompilation(string source, bool includeFluentMigrator = true)
    {
        var paths = ((string)AppContext.GetData("TRUSTED_PLATFORM_ASSEMBLIES")!).Split(Path.PathSeparator);
        var references = paths.Where(path => includeFluentMigrator ||
                !Path.GetFileName(path).StartsWith("FluentMigrator", StringComparison.OrdinalIgnoreCase))
            .Select(path => MetadataReference.CreateFromFile(path)).ToList();
        if (includeFluentMigrator)
            references.Add(MetadataReference.CreateFromFile(typeof(IInsertExpressionRoot).Assembly.Location));
        return CSharpCompilation.Create("Fixture", [CSharpSyntaxTree.ParseText(source)], references,
            new CSharpCompilationOptions(OutputKind.DynamicallyLinkedLibrary));
    }

    private static string Run(Compilation compilation)
    {
        GeneratorDriver driver = CSharpGeneratorDriver.Create(new MigrationAdapterGenerator().AsSourceGenerator());
        driver = driver.RunGenerators(compilation, TestContext.Current.CancellationToken);
        var result = driver.GetRunResult();
        Assert.Empty(result.Diagnostics.Where(diagnostic => diagnostic.Severity == DiagnosticSeverity.Error));
        return result.Results.Single().GeneratedSources.Single().SourceText.ToString();
    }
}
