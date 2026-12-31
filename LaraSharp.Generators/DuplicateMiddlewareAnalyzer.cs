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
        "LARAVEL002",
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
        context.RegisterSyntaxNodeAction(AnalyzeInvocation, SyntaxKind.InvocationExpression);
    }

    private static void AnalyzeInvocation(SyntaxNodeAnalysisContext context)
    {
        var invocation = (InvocationExpressionSyntax)context.Node;

        if (GetAddedMiddleware(context, invocation) is not { } middleware ||
            invocation.Expression is not MemberAccessExpressionSyntax member)
        {
            return;
        }

        var receiver = member.Expression;

        while (receiver is InvocationExpressionSyntax
               {
                   Expression: MemberAccessExpressionSyntax previousMember
               } previous)
        {
            var previousMiddleware = GetAddedMiddleware(context, previous);

            if (previousMiddleware is null)
            {
                break;
            }

            if (SymbolEqualityComparer.Default.Equals(middleware, previousMiddleware))
            {
                context.ReportDiagnostic(Diagnostic.Create(DuplicateMiddleware, member.Name.GetLocation(),
                    middleware.ToDisplayString()));

                return;
            }

            receiver = previousMember.Expression;
        }

        AnalyzePreviousStatements(context, invocation, member, middleware, receiver);
    }

    private static void AnalyzePreviousStatements(SyntaxNodeAnalysisContext context, InvocationExpressionSyntax invocation,
        MemberAccessExpressionSyntax member, ITypeSymbol middleware, ExpressionSyntax receiver)
    {
        if (receiver is not IdentifierNameSyntax identifier ||
            context.SemanticModel.GetSymbolInfo(identifier, context.CancellationToken).Symbol is not ILocalSymbol local ||
            invocation.FirstAncestorOrSelf<StatementSyntax>() is not ExpressionStatementSyntax
            {
                Parent: BlockSyntax block
            } statement)
        {
            return;
        }

        var index = block.Statements.IndexOf(statement);

        for (var i = index - 1; i >= 0; i--)
        {
            if (block.Statements[i] is not ExpressionStatementSyntax { Expression: InvocationExpressionSyntax earlier })
            {
                break;
            }

            var types = new List<ITypeSymbol>();

            ExpressionSyntax root = earlier;

            while (root is InvocationExpressionSyntax call && call.Expression is MemberAccessExpressionSyntax access &&
                   GetAddedMiddleware(context, call) is { } earlierMiddleware)
            {
                types.Add(earlierMiddleware);
                root = access.Expression;
            }

            if (root is not IdentifierNameSyntax name ||
                !SymbolEqualityComparer.Default.Equals(local, context.SemanticModel.GetSymbolInfo(name, context.CancellationToken).Symbol))
            {
                break;
            }

            if (!types.Any(type => SymbolEqualityComparer.Default.Equals(type, middleware)))
            {
                continue;
            }

            context.ReportDiagnostic(Diagnostic.Create(DuplicateMiddleware, member.Name.GetLocation(),
                middleware.ToDisplayString()));

            return;
        }
    }

    private static ITypeSymbol? GetAddedMiddleware(SyntaxNodeAnalysisContext context, InvocationExpressionSyntax invocation)
    {
        if (context.SemanticModel.GetSymbolInfo(invocation, context.CancellationToken).Symbol is not IMethodSymbol method ||
            method.ContainingType.ToDisplayString() != "LaraSharp.Routing.PendingRouteGroup" &&
            method.ContainingType.ToDisplayString() != "LaraSharp.Routing.Router" &&
            method.ContainingType.ToDisplayString() != "LaraSharp.Routing.MiddlewareExtensions")
        {
            return null;
        }

        return method.Name switch
        {
            "WithMiddleware" when method.TypeArguments.Length == 1 => method.TypeArguments[0],
            _ => null
        };
    }
}