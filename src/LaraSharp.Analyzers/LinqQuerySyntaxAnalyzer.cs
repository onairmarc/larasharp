using System.Collections.Immutable;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;
using Microsoft.CodeAnalysis.Diagnostics;

namespace LaraSharp.Analyzers;

[DiagnosticAnalyzer(LanguageNames.CSharp)]
public sealed class LinqQuerySyntaxAnalyzer : DiagnosticAnalyzer
{
    private static readonly DiagnosticDescriptor PreferMethodSyntax = new(
        "LARAVEL003",
        "Use LINQ method syntax",
        "Use LINQ method syntax instead of query syntax",
        "Style",
        DiagnosticSeverity.Error,
        true);

    public override ImmutableArray<DiagnosticDescriptor> SupportedDiagnostics
        => ImmutableArray.Create(PreferMethodSyntax);

    public override void Initialize(AnalysisContext context)
    {
        context.ConfigureGeneratedCodeAnalysis(GeneratedCodeAnalysisFlags.None);
        context.EnableConcurrentExecution();
        context.RegisterSyntaxNodeAction(AnalyzeQuery, SyntaxKind.QueryExpression);
    }

    private static void AnalyzeQuery(SyntaxNodeAnalysisContext context)
    {
        var query = (QueryExpressionSyntax)context.Node;
        context.ReportDiagnostic(Diagnostic.Create(PreferMethodSyntax, query.FromClause.FromKeyword.GetLocation()));
    }
}
