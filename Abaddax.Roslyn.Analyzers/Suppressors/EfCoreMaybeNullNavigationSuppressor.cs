using Abaddax.Roslyn.Analyzers.Extensions;
using Abaddax.Roslyn.Analyzers.Framework.Analysis.ExpressionOrigin;
using Abaddax.Roslyn.Analyzers.Framework.Analysis.ExpressionOrigin.Models;
using Abaddax.Roslyn.Analyzers.Framework.Extensions;
using Abaddax.Roslyn.Analyzers.Helper;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;
using Microsoft.CodeAnalysis.Diagnostics;
using Microsoft.CodeAnalysis.Operations;
using System.Collections.Immutable;

namespace Abaddax.Roslyn.Analyzers.Suppressors
{
    [DiagnosticAnalyzer(LanguageNames.CSharp)]
    public sealed class EfCoreMaybeNullNavigationSuppressor : DiagnosticSuppressor
    {
        private static readonly SuppressionDescriptor[] _Suppressions = new string[]
            {
                "CS8600", // Converting null literal or possible null value to non-nullable type.
                "CS8601", // Possible null reference assignment.
                "CS8602", // Dereference of a possibly null reference.
                "CS8603", // Possible null reference return.
                "CS8604", // Possible null reference argument.
                "CS8605", // Unboxing a possibly null value.
                "CS8607", // A possible null value may not be used for a type marked with [NotNull] or [DisallowNull]
                "CS8629", // Nullable value type may be null.
                "CS8714", // The type cannot be used as type parameter in the generic type or method. Nullability of type argument doesn't match 'notnull' constraint
            }.Select(x => new SuppressionDescriptor(
                id: AnalyzerIdentifiers.EfCoreDereferencePossibleNullReferenceSuppression,
                suppressedDiagnosticId: x,
                justification: "EF Core navigation property marked with [MaybeNull] is only null when not included."))
            .ToArray();

        public override ImmutableArray<SuppressionDescriptor> SupportedSuppressions { get; }
            = ImmutableArray.CreateRange(_Suppressions);

        public override void ReportSuppressions(SuppressionAnalysisContext context)
        {
            if (!context.Compilation.IsEfCoreAvailable())
                return;
            foreach (var diagnostic in context.ReportedDiagnostics)
            {
                if (!SupportedSuppressions.Any(x => x.SuppressedDiagnosticId == diagnostic.Id))
                    continue;

                ReportSuppression(diagnostic, context);
            }
        }
        private void ReportSuppression(Diagnostic diagnostic, SuppressionAnalysisContext context)
        {
            // Find the node that triggered the nullability warning
            var tree = diagnostic.Location.SourceTree;
            if (tree == null)
                return;

            var options = context.Options.GetGlobalOptions(tree);
            if (!options.IsEnabled(AnalyzerIdentifiers.EfCoreDereferencePossibleNullReferenceSuppression, defaultValue: false))
                return;

            var root = tree.GetRoot(context.CancellationToken);
            var node = root.FindNode(diagnostic.Location.SourceSpan);

            if (node is ArgumentSyntax argumentSyntax)
                node = argumentSyntax.Expression;
            if (node is not ExpressionSyntax)
                return;

            var semanticModel = context.GetSemanticModel(tree);

            // Unwrap variable assignments
            if (node is IdentifierNameSyntax identifier)
            {
                node = ExpressionOriginAnalysis.TraverseAssignments(identifier, semanticModel, context.CancellationToken);
            }
            // Unwrap awaits
            if (node is AwaitExpressionSyntax asyncAccess)
            {
                node = asyncAccess.Expression;
            }
            // Nested property access
            if (node is MemberAccessExpressionSyntax memberAccess)
            {
                // Check if the property has the [MaybeNull] attribute
                var symbol = semanticModel.GetSymbolInfo(memberAccess, context.CancellationToken).Symbol;
                if (symbol is IPropertySymbol propertySymbol &&
                    HasMaybeNullAttribute(propertySymbol))
                {
                    var origin = ExpressionOriginAnalysis.TryExpand(memberAccess, semanticModel, context.CancellationToken,
                        onTraverseCallback: TraverseCallback);
                    if (origin == null)
                        return;

                    // Trace the variable back to see if it was included
                    if (IsPropertyIncludedInQuery(origin, semanticModel, context.CancellationToken))
                    {
                        // Condition met! Suppress the warning.
                        var descriptor = SupportedSuppressions
                            .First(x => x.SuppressedDiagnosticId == diagnostic.Id);
                        context.ReportSuppression(
                            Suppression.Create(descriptor, diagnostic));
                    }
                }
            }
            // Direct variable access e.g. when query.Select(x => x.Prop).A
            if (node is InvocationExpressionSyntax invocation)
            {
                // Check if the select points to property with [MaybeNull] attribute
                if (IsMaybeNullPropertySelection(invocation, semanticModel, context.CancellationToken))
                {
                    var origin = ExpressionOriginAnalysis.TryExpand(invocation, semanticModel, context.CancellationToken,
                        onTraverseCallback: TraverseCallback);
                    if (origin == null)
                        return;

                    // Check if from EF query
                    _ = BuildPropertyChain(origin, semanticModel, context.CancellationToken, out var isCalledFromDbContext);
                    if (isCalledFromDbContext)
                    {
                        // Trace the variable back to see if it was included
                        if (IsPropertyIncludedInQuery(origin, semanticModel, context.CancellationToken))
                        {
                            // Condition met! Suppress the warning.
                            var descriptor = SupportedSuppressions
                                .First(x => x.SuppressedDiagnosticId == diagnostic.Id);
                            context.ReportSuppression(
                                Suppression.Create(descriptor, diagnostic));
                        }
                    }
                }
            }

            static bool TraverseCallback(IOperation operation)
            {
                // Return of a marked method
                if (operation is IInvocationOperation invocation)
                {
                    if (invocation.TargetMethod
                        .GetReturnTypeAttributes(AttributeHelper.IsEfCorePropertyIncludedAttribute)
                        .Any())
                    {
                        return false;
                    }
                }
                // Out parameter of a method
                if (operation.Parent is IArgumentOperation { Parameter: not null } argument &&
                    argument.Parameter.RefKind == RefKind.Out)
                {
                    if (argument.Parameter
                        .GetAttributes(AttributeHelper.IsEfCorePropertyIncludedAttribute)
                        .Any())
                    {
                        return false;
                    }
                }
                return true;
            }
        }

        /// <summary>
        /// Look for [MaybeNull] on property
        /// </summary>
        private static bool HasMaybeNullAttribute(IPropertySymbol propertySymbol)
        {
            if (propertySymbol
                .GetAttributes("MaybeNullAttribute", "System.Diagnostics.CodeAnalysis")
                .Any())
            {
                return true;
            }
            if (propertySymbol.GetMethod != null &&
                propertySymbol.GetMethod
                .GetReturnTypeAttributes("MaybeNullAttribute", "System.Diagnostics.CodeAnalysis")
                .Any())
            {
                return true;
            }
            return false;
        }
        /// <summary>
        /// Check if the <paramref name="origin"/> path is included in the query
        /// </summary>
        private static bool IsPropertyIncludedInQuery(
            ExpressionOrigin origin,
            SemanticModel semanticModel,
            CancellationToken cancellationToken)
        {
            var propertyChain = BuildPropertyChain(origin, semanticModel, cancellationToken,
                out var isCalledFromDbContext);
            if (!isCalledFromDbContext)
                return false;

            // Analyze the EF Core Linq chain
            return CheckQueryChainForInclude(origin, propertyChain, semanticModel, cancellationToken);
        }
        /// <summary>
        /// Build the property path referenced by <paramref name="origin"/>
        /// </summary>
        /// <returns>Property-Chain. Items are in reverse! So x.A.B -> [B,A]</returns>
        private static string[] BuildPropertyChain(
            ExpressionOrigin origin,
            SemanticModel semanticModel,
            CancellationToken cancellationToken,
            out bool isCalledFromDbContext)
        {
            isCalledFromDbContext = false;
            List<string> propertyChain = new();
            // Go back to the root (DbSet) of the expression blogs.Posts.Entries -> blogs
            while (origin is not SyntaxExpressionOrigin && !isCalledFromDbContext)
            {
                switch (origin)
                {
                    case MemberExpressionOrigin parentMemberAccess:
                    {
                        if (parentMemberAccess.Member is IPropertySymbol property)
                        {
                            if (property.Type.IsDbSet() &&
                                property.ContainingSymbol is INamedTypeSymbol containingClass &&
                                containingClass.IsDbContext())
                            {
                                isCalledFromDbContext = true;
                                break;
                            }
                            // Skip Task/ValueTask Result-Property, as they are not part of the query
                            if (!IsTaskResult(property))
                            {
                                propertyChain.Add(property.Name);
                            }
                        }
                        origin = parentMemberAccess.Receiver;
                        continue;

                        static bool IsTaskResult(IPropertySymbol property)
                        {
                            if (property.Name != "Result")
                                return false;
                            if (property.ContainingType.HasName("Task", "System.Threading.Tasks"))
                                return true;
                            if (property.ContainingType.HasName("ValueTask", "System.Threading.Tasks"))
                                return true;
                            return false;
                        }
                    }
                    case InvocationSyntaxExpressionOrigin invocation when
                        invocation.Invocation.Expression is MemberAccessExpressionSyntax methodAccess:
                    {
                        var symbol = semanticModel
                            .GetSymbolInfo(methodAccess, cancellationToken)
                            .Symbol;

                        if (symbol is IMethodSymbol method)
                        {
                            if (method.HasName("Select", "System.Linq", "Queryable") ||
                                method.HasName("Select", "System.Linq", "Enumerable") ||
                                method.HasName("SelectMany", "System.Linq", "Queryable") ||
                                method.HasName("SelectMany", "System.Linq", "Enumerable"))
                            {
                                // Check if the argument points to our property (e.g., b => b.Posts)
                                var argument = invocation.Invocation.ArgumentList.Arguments.FirstOrDefault();
                                if (argument?.Expression is SimpleLambdaExpressionSyntax lambda &&
                                    lambda.Body is ExpressionSyntax bodyExpression)
                                {
                                    if (bodyExpression.IgnoreCastsAndNullSuppressions() is MemberAccessExpressionSyntax lambdaMember)
                                    {
                                        var selectedMemberSymbol = semanticModel.GetSymbolInfo(lambdaMember, cancellationToken).Symbol;
                                        if (selectedMemberSymbol is IPropertySymbol selectedProperty)
                                        {
                                            propertyChain.Add(selectedProperty.Name);
                                        }
                                    }
                                }
                            }
                        }
                        origin = invocation.Receiver;
                        continue;
                    }
                    case ForwardingExpressionOrigin forwarding:
                    {
                        origin = forwarding.Receiver;
                        continue;
                    }
                    default:
                    {
                        break;
                    }
                }
            }

            if (isCalledFromDbContext)
                return propertyChain.ToArray();

            // Check for EfCorePropertyIncludedAttribute
            if (FindEfCorePropertyIncludedAttributeChains(origin, semanticModel, cancellationToken).Any())
            {
                // Act as if it was a db query
                isCalledFromDbContext = true;
                return propertyChain.ToArray();
            }
            return [];
        }
        /// <summary>
        /// Check if the <paramref name="origin"/> in included in the query via Include/ThenInclude
        /// </summary>
        private static bool CheckQueryChainForInclude(
            ExpressionOrigin origin,
            string[] propertyChain,
            SemanticModel semanticModel,
            CancellationToken cancellationToken)
        {
            if (propertyChain.Length == 0)
                return false;

            var includedPropertyChains = new List<string[]>();
            var currentPropertyChain = new List<string>();
            var selectPropertyChain = new List<string>();

            // Walk down the method invocation chain (e.g., context.Blogs.Include(...).Where(...))
            var current = origin;
            while (current is not SyntaxExpressionOrigin and not null)
            {
                switch (current)
                {
                    case InvocationSyntaxExpressionOrigin invocationOrigin:
                    {
                        var invocation = invocationOrigin.Invocation;
                        if (invocation.Expression is MemberAccessExpressionSyntax methodAccess)
                        {
                            var symbol = semanticModel
                                .GetSymbolInfo(methodAccess, cancellationToken)
                                .Symbol;

                            if (symbol is IMethodSymbol method)
                            {
                                if (method.HasName("Include", "Microsoft.EntityFrameworkCore", "EntityFrameworkQueryableExtensions"))
                                {
                                    var propertyName = GetIncludedProperty(invocation);
                                    if (!propertyName.IsNullOrWhiteSpace())
                                        currentPropertyChain.Insert(0, propertyName);

                                    //Start new include chain
                                    includedPropertyChains.Add(currentPropertyChain.ToArray());
                                    currentPropertyChain = selectPropertyChain.ToList();
                                }
                                else if (method.HasName("ThenInclude", "Microsoft.EntityFrameworkCore", "EntityFrameworkQueryableExtensions"))
                                {
                                    var propertyName = GetIncludedProperty(invocation);
                                    if (!propertyName.IsNullOrWhiteSpace())
                                        currentPropertyChain.Insert(0, propertyName);
                                }
                                else if (method.HasName("Select", "System.Linq", "Queryable") || method.HasName("SelectMany", "System.Linq", "Queryable"))
                                {
                                    var propertyName = GetSelectProperty(invocation);
                                    if (propertyName == null)
                                        return false; //Unsupported Select syntax -> abort
                                    if (!propertyName.IsNullOrWhiteSpace())
                                        selectPropertyChain.Insert(0, propertyName);
                                }
                                else if (method.GetReturnTypeAttributes(AttributeHelper.IsEfCorePropertyIncludedAttribute).Any())
                                {
                                    var included = method
                                        .GetReturnTypeAttributes(AttributeHelper.IsEfCorePropertyIncludedAttribute)
                                        .ParseConstructorArguments(AttributeHelper.ParseEfCorePropertyIncludedAttribute)
                                        .WhereNotNullOrWhiteSpace()
                                        .Select(x => x.Split(['.'], StringSplitOptions.RemoveEmptyEntries))
                                        .Where(x => x.Length > 0);
                                    includedPropertyChains.AddRange(included);
                                }
                            }

                            static string? GetIncludedProperty(InvocationExpressionSyntax invocation)
                            {
                                // Check if the argument points to our property (e.g., b => b.Posts)
                                var argument = invocation.ArgumentList.Arguments.FirstOrDefault();
                                if (argument?.Expression is SimpleLambdaExpressionSyntax lambda &&
                                    lambda.Body is ExpressionSyntax bodyExpression)
                                {
                                    if (bodyExpression.IgnoreCastsAndNullSuppressions() is MemberAccessExpressionSyntax lambdaMember)
                                    {
                                        return lambdaMember.Name.Identifier.Text;
                                    }
                                }
                                return null;
                            }
                            static string? GetSelectProperty(InvocationExpressionSyntax invocation)
                            {
                                // Check if the argument points to our property (e.g., b => b.Posts)
                                var argument = invocation.ArgumentList.Arguments.FirstOrDefault();
                                if (argument?.Expression is SimpleLambdaExpressionSyntax lambda &&
                                    lambda.Body is ExpressionSyntax bodyExpression)
                                {
                                    if (bodyExpression.IgnoreCastsAndNullSuppressions() is MemberAccessExpressionSyntax lambdaMember)
                                    {
                                        // Found one layer of the property path
                                        return lambdaMember.Name.Identifier.Text;
                                    }
                                }
                                return null;
                            }
                        }

                        // Move up the chain
                        current = invocationOrigin.Receiver;
                        break;
                    }
                    case MemberExpressionOrigin parentMemberAccess:
                    {
                        current = parentMemberAccess.Receiver;
                        break;
                    }
                    case ForwardingExpressionOrigin forwarding:
                    {
                        current = forwarding.Receiver;
                        continue;
                    }
                    default:
                    {
                        current = null;
                        break;
                    }
                }
            }

            // Append current
            if (currentPropertyChain.Count > 0)
                includedPropertyChains.Add(currentPropertyChain.ToArray());

            // Check for attribute in initial variable assignment (factory)
            foreach (var includeChain in FindEfCorePropertyIncludedAttributeChains(current, semanticModel, cancellationToken))
            {
                var chain = includeChain.Split(['.'], StringSplitOptions.RemoveEmptyEntries);
                if (chain.Length == 0)
                    continue;
                includedPropertyChains.Add(chain);
            }

            // Check if property-chain is included
            foreach (var chain in includedPropertyChains)
            {
                // Check if one of the attributes guarantees the current needed property includes
                if (chain.Take(propertyChain.Length).SequenceEqual(propertyChain.AsEnumerable().Reverse(), StringComparer.Ordinal))
                    return true;
            }
            return false;
        }
        private static bool IsMaybeNullPropertySelection(
            ExpressionSyntax expression,
            SemanticModel semanticModel,
            CancellationToken cancellationToken)
        {
            // Walk down the method invocation chain (e.g., context.Blogs.Include(...).Where(...))
            var current = expression;
            while (current is InvocationExpressionSyntax invocation)
            {
                if (invocation.Expression is MemberAccessExpressionSyntax methodAccess)
                {
                    var symbol = semanticModel
                        .GetSymbolInfo(methodAccess, cancellationToken)
                        .Symbol;

                    if (symbol is IMethodSymbol method)
                    {
                        if (method.HasName("Select", "System.Linq", "Queryable") ||
                            method.HasName("Select", "System.Linq", "Enumerable"))
                        {
                            // Check if the argument points to our property (e.g., b => b.Posts)
                            var argument = invocation.ArgumentList.Arguments.FirstOrDefault();
                            if (argument?.Expression is SimpleLambdaExpressionSyntax lambda &&
                                lambda.Body is ExpressionSyntax bodyExpression)
                            {
                                if (bodyExpression.IgnoreCastsAndNullSuppressions() is MemberAccessExpressionSyntax lambdaMember)
                                {
                                    var memberSymbol = semanticModel.GetSymbolInfo(lambdaMember, cancellationToken).Symbol;
                                    if (memberSymbol is IPropertySymbol propertySymbol && HasMaybeNullAttribute(propertySymbol))
                                        return true;
                                }
                            }
                            return false;
                        }
                    }

                    // Move up the chain
                    current = methodAccess.Expression;
                }
                else
                {
                    break;
                }
            }
            return false;
        }
        private static IEnumerable<string> FindEfCorePropertyIncludedAttributeChains(
            ExpressionOrigin? origin,
            SemanticModel semanticModel,
            CancellationToken cancellationToken)
        {
            IEnumerable<AttributeData> efCoreAttributes = Array.Empty<AttributeData>();
            // Out parameter of a method
            if (origin is SyntaxExpressionOrigin { Syntax.Parent: ArgumentSyntax argument })
            {
                var invocation = argument.FirstAncestorOrSelf<InvocationExpressionSyntax>();
                if (invocation == null)
                    return [];
                if (semanticModel.GetSymbolInfo(invocation!, cancellationToken).Symbol is not IMethodSymbol methodSymbol)
                    return [];
                var argumentIndex = invocation!.ArgumentList.Arguments.IndexOf(argument);
                if (argumentIndex < 0)
                    return [];
                var parameter = methodSymbol.Parameters[argumentIndex];
                if (parameter.RefKind != RefKind.Out)
                    return [];
                efCoreAttributes = parameter.GetAttributes(AttributeHelper.IsEfCorePropertyIncludedAttribute);
            }
            // Return of a marked method
            else if (origin is SyntaxExpressionOrigin { Syntax.Parent: InvocationExpressionSyntax invocation })
            {
                if (semanticModel.GetSymbolInfo(invocation!, cancellationToken).Symbol is not IMethodSymbol methodSymbol)
                    return [];
                efCoreAttributes = methodSymbol.GetReturnTypeAttributes(AttributeHelper.IsEfCorePropertyIncludedAttribute);
            }
            return efCoreAttributes
                .ParseConstructorArguments(AttributeHelper.ParseEfCorePropertyIncludedAttribute)
                .WhereNotNullOrWhiteSpace();
        }
    }
}
