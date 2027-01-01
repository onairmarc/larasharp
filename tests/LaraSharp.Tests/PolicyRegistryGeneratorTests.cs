using LaraSharp.Generators;
using LaraSharp.Tests.TestSupport;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Xunit;

namespace LaraSharp.Tests;

public class PolicyRegistryGeneratorTests
{
    private const string Fixture = """
                                   #nullable enable
                                   using System.Collections.Generic;
                                   using System.Threading.Tasks;
                                   using LaraSharp.Auth;
                                   using LaraSharp.Auth.Access;
                                   using LaraSharp.Database.Models;
                                   namespace Example;
                                   public sealed class Post : Model;

                                   """;

    [Fact]
    public void Generator_ConcretePolicies_EmitsSortedAssemblyAttributesOnce()
    {
        const string source = Fixture + """
                                        public abstract class Base<T> : Policy<User, T>
                                        {
                                            public bool ViewAsync(User? user, T item) => true;
                                        }
                                        public partial class PostPolicy : Base<Post>
                                        {
                                            public AuthorizationResponse CreateAsync(User user) => AuthorizationResponse.Allow();
                                            public Task<bool> EditAsync(User user, Post post) => Task.FromResult(true);
                                            public ValueTask<AuthorizationResponse> DeleteAsync(User user, Post post) => default;
                                            public Task<AuthorizationResponse> CopyAsync(User user) => throw new System.Exception();
                                            public ValueTask<bool> ListAsync(User user) => default;
                                            public Task<bool?> BeforeAsync(User user, string ability) => Task.FromResult<bool?>(null);
                                            public static void StaticAsync() {}
                                            private void PrivateAsync() {}
                                            public void Helper() {}
                                        }
                                        public partial class PostPolicy : Base<Post>;
                                        public sealed class DynamicPolicy : Policy<User, dynamic>
                                        {
                                            public bool ViewAsync(User user, dynamic model) => true;
                                        }
                                        internal class Outer
                                        {
                                            internal sealed class Comment : Model;
                                            internal sealed class CommentPolicy : Policy<IPrincipalIdentity, Comment>
                                            {
                                                public bool ViewAsync(IPrincipalIdentity principal, Comment comment) => true;
                                            }
                                        }
                                        public class Unrelated { public void InvalidAsync() {} }
                                        """;
        var compilation = ServiceRegistryCompilation.Generate(source, false).Compilation;
        GeneratorDriver driver = CSharpGeneratorDriver.Create(new PolicyRegistryGenerator().AsSourceGenerator());
        driver.RunGeneratorsAndUpdateCompilation(compilation, out var output, out var diagnostics, TestContext.Current.CancellationToken);

        Assert.Empty(diagnostics);
        Assert.Empty(output.GetDiagnostics(TestContext.Current.CancellationToken).Where(diagnostic => diagnostic.Severity == DiagnosticSeverity.Error));
        var mappings = output.Assembly.GetAttributes()
            .Where(attribute => attribute.AttributeClass?.ToDisplayString() == "LaraSharp.Auth.Access.GeneratedPolicyAttribute")
            .Select(attribute => (
                Assert.IsAssignableFrom<ITypeSymbol>(attribute.ConstructorArguments[0].Value).ToDisplayString(),
                Assert.IsAssignableFrom<ITypeSymbol>(attribute.ConstructorArguments[1].Value).ToDisplayString()));
        Assert.Equal([
            ("Example.Outer.Comment", "Example.Outer.CommentPolicy"), ("Example.Post", "Example.PostPolicy"),
            ("object", "Example.DynamicPolicy")
        ], mappings);
    }

    [Theory]
    [InlineData("public class First : Policy<User, Post>; public class Second : Policy<User, Post>;", "LARAVEL031")]
    [InlineData("public class First : Policy<User, dynamic>; public class Second : Policy<User, object>;", "LARAVEL031")]
    [InlineData("public class First : Policy<User, List<dynamic>>; public class Second : Policy<User, List<object>>;", "LARAVEL031")]
    [InlineData("public class First : Policy<User, dynamic[]>; public class Second : Policy<User, object[]>;", "LARAVEL031")]
    [InlineData("public class Open<T> : Policy<User, Post>;", "LARAVEL030")]
    [InlineData("public class Outer { private class Hidden : Policy<User, Post>; }", "LARAVEL030")]
    public void Generator_UnsupportedRegistration_ReportsErrorAndOmitsMapping(string declarations, string id)
    {
        var compilation = ServiceRegistryCompilation.Generate(Fixture + declarations, false).Compilation;
        GeneratorDriver driver = CSharpGeneratorDriver.Create(new PolicyRegistryGenerator().AsSourceGenerator());
        var result = driver.RunGenerators(compilation, TestContext.Current.CancellationToken).GetRunResult();

        var error = Assert.Single(result.Diagnostics);
        Assert.Equal(id, error.Id);
        Assert.Equal(DiagnosticSeverity.Error, error.Severity);
        Assert.Empty(result.GeneratedTrees);
    }

    [Fact]
    public void Generator_MultipleConflicts_ReportsEachErrorAndKeepsUnrelatedMapping()
    {
        const string source = Fixture + """
                                        public class First : Policy<User, Post>;
                                        public class Second : Policy<User, Post> { public bool ViewAsync() => true; }
                                        public class Third : Policy<User, Post>;
                                        public class Other : Policy<User, string>;
                                        """;
        var compilation = ServiceRegistryCompilation.Generate(source, false).Compilation;
        GeneratorDriver driver = CSharpGeneratorDriver.Create(new PolicyRegistryGenerator().AsSourceGenerator());
        driver.RunGeneratorsAndUpdateCompilation(compilation, out var output, out var diagnostics, TestContext.Current.CancellationToken);

        Assert.Equal(["LARAVEL031", "LARAVEL031", "LARAVEL032"], diagnostics.Select(error => error.Id).Order(StringComparer.Ordinal));
        Assert.All(diagnostics.Where(error => error.Id == "LARAVEL031"), error => Assert.Contains("Example.First", error.GetMessage()));
        var mapping = Assert.Single(output.Assembly.GetAttributes(),
            attribute => attribute.AttributeClass?.ToDisplayString() == "LaraSharp.Auth.Access.GeneratedPolicyAttribute");
        Assert.Equal("Example.Other", Assert.IsAssignableFrom<ITypeSymbol>(mapping.ConstructorArguments[1].Value).ToDisplayString());
    }

    [Theory]
    [InlineData("dynamic", "object")]
    [InlineData("object", "dynamic")]
    [InlineData("List<dynamic>", "List<object>")]
    [InlineData("dynamic[]", "object[]")]
    public void Generator_EquivalentModelParameter_RegistersPolicy(string model, string parameter)
    {
        var source = Fixture + $$"""
                                 public sealed class ExamplePolicy : Policy<User, {{model}}>
                                 {
                                     public bool ViewAsync(User user, {{parameter}} resource) => true;
                                 }
                                 """;
        var compilation = ServiceRegistryCompilation.Generate(source, false).Compilation;
        GeneratorDriver driver = CSharpGeneratorDriver.Create(new PolicyRegistryGenerator().AsSourceGenerator());
        driver.RunGeneratorsAndUpdateCompilation(compilation, out var output, out var diagnostics, TestContext.Current.CancellationToken);

        Assert.Empty(diagnostics);
        Assert.DoesNotContain(output.GetDiagnostics(TestContext.Current.CancellationToken), diagnostic => diagnostic.Severity == DiagnosticSeverity.Error);
        Assert.Single(output.Assembly.GetAttributes(), attribute => attribute.AttributeClass?.Name == "GeneratedPolicyAttribute");
    }

    [Theory]
    [InlineData("bool ViewAsync()")]
    [InlineData("bool ViewAsync(IPrincipalIdentity principal, Post post)")]
    [InlineData("bool ViewAsync(Post post, User user)")]
    [InlineData("bool ViewAsync(User user, Model model)")]
    [InlineData("bool ViewAsync(User user, Post post, int extra)")]
    [InlineData("bool ViewAsync(ref User user)")]
    [InlineData("bool ViewAsync<T>(User user)")]
    [InlineData("Task ViewAsync(User user)")]
    [InlineData("ValueTask<int> ViewAsync(User user)")]
    [InlineData("Task<Task<bool>> ViewAsync(User user)")]
    [InlineData("bool? ViewAsync(User user)")]
    public void Generator_InvalidInheritedAction_ReportsErrorAtMethod(string signature)
    {
        var source = Fixture + $$"""
                                 public abstract class Base : Policy<User, Post>
                                 {
                                     public {{signature}} => throw new System.Exception();
                                 }
                                 public sealed class PostPolicy : Base;
                                 """;
        var compilation = ServiceRegistryCompilation.Generate(source, false).Compilation;
        GeneratorDriver driver = CSharpGeneratorDriver.Create(new PolicyRegistryGenerator().AsSourceGenerator());
        var result = driver.RunGenerators(compilation, TestContext.Current.CancellationToken).GetRunResult();

        var error = Assert.Single(result.Diagnostics);
        Assert.Equal("LARAVEL032", error.Id);
        Assert.Equal(DiagnosticSeverity.Error, error.Severity);
        Assert.Equal("ViewAsync", source.Substring(error.Location.SourceSpan.Start, error.Location.SourceSpan.Length));
        Assert.Empty(result.GeneratedTrees);
    }
}
