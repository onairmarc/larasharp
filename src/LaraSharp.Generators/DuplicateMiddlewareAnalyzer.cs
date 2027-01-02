using System.Collections.Immutable;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;
using Microsoft.CodeAnalysis.Diagnostics;

namespace LaraSharp.Generators;

[DiagnosticAnalyzer(LanguageNames.CSharp)]
public sealed class DuplicateMiddlewareAnalyzer : DiagnosticAnalyzer
{
    private static readonly DiagnosticDescriptor DuplicateMiddleware = new(
        "LS002",
        "Duplicate middleware",
        "Middleware '{0}' is already registered on this target",
        "LaraSharp",
        DiagnosticSeverity.Warning,
        true);

    public override ImmutableArray<DiagnosticDescriptor> SupportedDiagnostics
        => ImmutableArray.Create(DuplicateMiddleware);

    public override void Initialize(AnalysisContext context)
    {
        context.ConfigureGeneratedCodeAnalysis(GeneratedCodeAnalysisFlags.None);
        context.EnableConcurrentExecution();
        context.RegisterCompilationStartAction(start =>
        {
            var group = start.Compilation.GetTypeByMetadataName("LaraSharp.Routing.PendingRouteGroup");
            var router = start.Compilation.GetTypeByMetadataName("LaraSharp.Routing.Router");
            var extensions = start.Compilation.GetTypeByMetadataName("LaraSharp.Routing.MiddlewareExtensions");

            if (group is not null || router is not null || extensions is not null)
            {
                start.RegisterSemanticModelAction(model => Analyze(model, group, router, extensions));
            }
        });
    }

    private static void Analyze(SemanticModelAnalysisContext context, INamedTypeSymbol? group,
        INamedTypeSymbol? router, INamedTypeSymbol? extensions)
    {
        var root = context.SemanticModel.SyntaxTree.GetRoot(context.CancellationToken);
        var runsByBlock = new Dictionary<BlockSyntax, (int End, ILocalSymbol Local, HashSet<ITypeSymbol> Types)>();
        var chainTypes = new HashSet<ITypeSymbol>(SymbolEqualityComparer.Default);

        foreach (var node in root.DescendantNodes())
        {
            context.CancellationToken.ThrowIfCancellationRequested();
            if (node is not InvocationExpressionSyntax invocation || GetCandidateMember(invocation) is not { } member)
            {
                continue;
            }

            if (member.Expression is not InvocationExpressionSyntax inner || GetCandidateMember(inner) is null)
            {
                AnalyzeChain(invocation, member);
            }
        }

        void AnalyzeChain(InvocationExpressionSyntax invocation, MemberAccessExpressionSyntax member)
        {
            var (local, previousTypes) = GetLocalRegistrations(invocation, member.Expression);
            chainTypes.Clear();
            while (true)
            {
                var middleware = GetAddedMiddleware(invocation);
                if (middleware is null)
                {
                    (local, previousTypes) = (null, null);
                    chainTypes.Clear();
                }
                else if (!chainTypes.Add(middleware) || previousTypes?.Contains(middleware) == true)
                {
                    context.ReportDiagnostic(Diagnostic.Create(DuplicateMiddleware, member.Name.GetLocation(),
                        middleware.ToDisplayString()));
                }

                if (invocation.Parent is not MemberAccessExpressionSyntax { Parent: InvocationExpressionSyntax next } ||
                    GetCandidateMember(next) is not { } nextMember)
                {
                    break;
                }

                invocation = next;
                member = nextMember;
            }

            // Nested calls can read the previous registrations, but only a complete statement extends the run.
            if (local is not null && invocation.Parent is ExpressionStatementSyntax { Parent: BlockSyntax parent } current)
            {
                previousTypes ??= new HashSet<ITypeSymbol>(SymbolEqualityComparer.Default);
                previousTypes.UnionWith(chainTypes);
                runsByBlock[parent] = (current.FullSpan.End, local, previousTypes);
            }
        }

        (ILocalSymbol? Local, HashSet<ITypeSymbol>? PreviousTypes) GetLocalRegistrations(
            InvocationExpressionSyntax invocation, ExpressionSyntax receiver)
        {
            if (receiver is not IdentifierNameSyntax identifier ||
                invocation.FirstAncestorOrSelf<StatementSyntax>() is not ExpressionStatementSyntax { Parent: BlockSyntax block } statement ||
                context.SemanticModel.GetSymbolInfo(identifier, context.CancellationToken).Symbol is not ILocalSymbol local)
            {
                return (null, null);
            }

            if (runsByBlock.TryGetValue(block, out var run) && run.End == statement.FullSpan.Start &&
                SymbolEqualityComparer.Default.Equals(local, run.Local))
            {
                return (local, run.Types);
            }

            return (local, null);
        }

        ITypeSymbol? GetAddedMiddleware(InvocationExpressionSyntax call)
        {
            if (context.SemanticModel.GetSymbolInfo(call, context.CancellationToken).Symbol is not IMethodSymbol
                { Name: "WithMiddleware", TypeArguments.Length: 1 } method)
            {
                return null;
            }

            return SymbolEqualityComparer.Default.Equals(method.ContainingType, group) ||
                   SymbolEqualityComparer.Default.Equals(method.ContainingType, router) ||
                   SymbolEqualityComparer.Default.Equals(method.ContainingType, extensions)
                ? method.TypeArguments[0]
                : null;
        }
    }

    private static MemberAccessExpressionSyntax? GetCandidateMember(InvocationExpressionSyntax invocation)
        => invocation.Expression is MemberAccessExpressionSyntax
            { Name: GenericNameSyntax { Identifier.ValueText: "WithMiddleware", Arity: 1 } } member
            ? member
            : null;
}
