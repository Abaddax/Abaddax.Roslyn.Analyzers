using Abaddax.Roslyn.Analyzers.Extensions;
using Abaddax.Roslyn.Analyzers.Framework.Extensions;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;
using Microsoft.CodeAnalysis.Diagnostics;
using System.Collections.Immutable;
using System.Reflection;

namespace Abaddax.Roslyn.Analyzers.Analyzers
{
    [DiagnosticAnalyzer(LanguageNames.CSharp)]
    public sealed class EfCorePreferAsyncCallAnalyzer : DiagnosticAnalyzer
    {
        private static readonly DiagnosticDescriptor _Rule = new DiagnosticDescriptor(
            id: AnalyzerIdentifiers.EfCorePreferAsyncCallAnalyzer,
            title: "Use async EF Core methods inside async function",
            messageFormat: "Consider using '{0}Async' instead of '{0}' for EF Core queries inside async function",
            category: "AsyncUsage",
            defaultSeverity: DiagnosticSeverity.Warning,
            isEnabledByDefault: true,
            helpLinkUri: AnalyzerIdentifiers.GetAnalyzerHelpUri(AnalyzerIdentifiers.EfCorePreferAsyncCallAnalyzer));

        private static readonly IReadOnlyCollection<string> _EfSyncMethods = new HashSet<string>(StringComparer.Ordinal)
        {
            "All",
            "Any",
            "Average",
            "Contains",
            "Count",
            "First",
            "FirstOrDefault",
            "ForEach",
            "LongCount",
            "Max",
            "Min",
            "Single",
            "SingleOrDefault",
            "Sum",
            "ToArray",
            "ToDictionary",
            "ToList"
        };

        public override ImmutableArray<DiagnosticDescriptor> SupportedDiagnostics { get; }
            = ImmutableArray.Create(_Rule);

        public override void Initialize(AnalysisContext context)
        {
            context.EnableConcurrentExecution();
            context.ConfigureGeneratedCodeAnalysis(GeneratedCodeAnalysisFlags.None);

            context.RegisterCompilationStartAction(context =>
            {
                if (!context.Compilation.IsEfCoreAvailable())
                    return;
                context.RegisterSyntaxNodeAction(AnalyzeInvocation, SyntaxKind.InvocationExpression);
            });
        }

        private static void AnalyzeInvocation(SyntaxNodeAnalysisContext context)
        {
            var invocation = (InvocationExpressionSyntax)context.Node;

            // Only consider simple member access: foo.Bar(...)
            if (invocation.Expression is not MemberAccessExpressionSyntax memberAccess)
                return;

            var callerSymbol = invocation.GetContainingMethodSymbol(context.SemanticModel, context.CancellationToken);
            if (callerSymbol == null)
                return;

            // Skip inside sync methods
            if (!callerSymbol.IsTaskedMethodDeclaration())
                return;

            var symbol = context.SemanticModel.GetSymbolInfo(invocation, context.CancellationToken).Symbol;
            if (symbol is not IMethodSymbol method)
                return;

            // Skip methods that already end with Async
            if (method.Name.EndsWith("Async", StringComparison.Ordinal))
                return;
            if (method.IsAsyncMethod())
                return;
            // Skip non EF methods
            if (!_EfSyncMethods.Contains(method.Name, StringComparer.Ordinal))
                return;

            var receiver = memberAccess.Expression;
            var receiverType = context.SemanticModel.GetTypeInfo(receiver, context.CancellationToken).Type;
            if (receiverType == null)
                return;

            if (!ImplementsIQueryable(receiverType))
                return;

            var diagnostic = Diagnostic.Create(_Rule, invocation.GetLocation(), method.Name);
            context.ReportDiagnostic(diagnostic);
        }
        private static bool ImplementsIQueryable(ITypeSymbol type)
        {
            if (type.HasName("IQueryable", "System.Linq"))
                return true;
            foreach (var interfaceType in type.AllInterfaces)
            {
                if (ImplementsIQueryable(interfaceType))
                    return true;
            }
            return false;
        }
    }
}
