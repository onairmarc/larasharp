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
        var runs = new Dictionary<BlockSyntax, (int End, ILocalSymbol Local, HashSet<ITypeSymbol> Types)>();
        var seen = new HashSet<ITypeSymbol>(SymbolEqualityComparer.Default);

        foreach (var node in root.DescendantNodes())
        {
            context.CancellationToken.ThrowIfCancellationRequested();
            if (node is not InvocationExpressionSyntax invocation || !IsCandidate(invocation) ||
                invocation.Expression is MemberAccessExpressionSyntax { Expression: InvocationExpressionSyntax inner } &&
                IsCandidate(inner))
            {
                continue;
            }

            var statement = invocation.FirstAncestorOrSelf<StatementSyntax>() as ExpressionStatementSyntax;
            var receiver = ((MemberAccessExpressionSyntax)invocation.Expression).Expression;
            ILocalSymbol? local = null;
            HashSet<ITypeSymbol>? previousTypes = null;
            if (statement?.Parent is BlockSyntax block && receiver is IdentifierNameSyntax identifier)
            {
                local = context.SemanticModel.GetSymbolInfo(identifier, context.CancellationToken).Symbol as ILocalSymbol;
                if (runs.TryGetValue(block, out var run) && run.End == statement.FullSpan.Start &&
                    SymbolEqualityComparer.Default.Equals(local, run.Local))
                {
                    previousTypes = run.Types;
                }
            }

            seen.Clear();
            while (true)
            {
                if (GetAddedMiddleware(invocation) is { } middleware)
                {
                    if (!seen.Add(middleware) || previousTypes?.Contains(middleware) == true)
                    {
                        var member = (MemberAccessExpressionSyntax)invocation.Expression;
                        context.ReportDiagnostic(Diagnostic.Create(DuplicateMiddleware, member.Name.GetLocation(),
                            middleware.ToDisplayString()));
                    }
                }
                else
                {
                    local = null;
                    previousTypes = null;
                    seen.Clear();
                }

                if (invocation.Parent is not MemberAccessExpressionSyntax { Parent: InvocationExpressionSyntax next } ||
                    !IsCandidate(next))
                {
                    break;
                }

                invocation = next;
            }

            // Nested calls can read the previous registrations, but only a complete statement extends the run.
            if (local is not null && invocation.Parent is ExpressionStatementSyntax { Parent: BlockSyntax parent } current)
            {
                previousTypes ??= new HashSet<ITypeSymbol>(SymbolEqualityComparer.Default);
                previousTypes.UnionWith(seen);
                runs[parent] = (current.FullSpan.End, local, previousTypes);
            }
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

    private static bool IsCandidate(InvocationExpressionSyntax invocation)
        => invocation.Expression is MemberAccessExpressionSyntax
            { Name: GenericNameSyntax { Identifier.ValueText: "WithMiddleware", Arity: 1 } };
}
