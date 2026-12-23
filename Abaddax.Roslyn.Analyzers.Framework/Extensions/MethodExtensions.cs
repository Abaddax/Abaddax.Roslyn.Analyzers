using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.Diagnostics;

namespace Abaddax.Roslyn.Analyzers.Framework.Extensions
{
    public static class MethodExtensions
    {
        public static bool IsEntryPoint(this IMethodSymbol method, SyntaxNodeAnalysisContext context)
        {
            // Entry point is always static
            if (!method.IsStatic)
                return false;
            var entryPoint = context.Compilation.GetEntryPoint(context.CancellationToken);
            if (SymbolEqualityComparer.Default.Equals(entryPoint, method))
                return true;
            return false;
        }

        /// <summary>
        /// Checks if the <paramref name="method"/> return a <see cref="Task"/>, <see cref="ValueTask"/> or <see href="https://learn.microsoft.com/en-us/dotnet/api/system.collections.generic.iasyncenumerable-1">IAsyncEnumerable</see>
        /// </summary>
        public static bool IsAsyncCompatibleReturnType(this IMethodSymbol method)
        {
            var type = method.ReturnType;
            if (type.HasName("Task", "System.Threading.Tasks"))
                return true;
            if (type.HasName("ValueTask", "System.Threading.Tasks"))
                return true;
            if (type.HasName("IAsyncEnumerable", "System.Collections.Generic"))
                return true;
            return false;
        }

        /// <summary>
        /// Checks if the declaration <paramref name="method"/> is async compatible via return type
        /// </summary>
        /// <remarks>Unlike <see cref="IsAsyncMethod(IMethodSymbol)"/> this method skips overridden methods, as the signature is given by the base class</remarks>
        public static bool IsTaskedMethodDeclaration(this IMethodSymbol method)
        {
            // Check return type: Task or ValueTask
            if (!method.IsAsyncCompatibleReturnType())
            {
                return false;
            }

            // Do not warn about overloads
            if (method.IsImplicitlyDeclared ||
                method.IsOverride)
            {
                return false;
            }

            // Do not warn about interface implementations
            if (method.IsInterfaceImplementation())
            {
                return false;
            }

            return true;
        }
        /// <summary>
        /// Checks if the <paramref name="method"/> is async compatible via the return type
        /// </summary>
        public static bool IsAsyncMethod(this IMethodSymbol method)
        {
            if (method.IsAsync)
                return true;

            // Check return type: Task or ValueTask
            if (!method.IsAsyncCompatibleReturnType())
            {
                return false;
            }

            return true;
        }

        public static bool IsInsideController(this IMethodSymbol method)
        {
            var current = method.ContainingType;
            while (current != null)
            {
                if (current.HasName("ControllerBase", "Microsoft.AspNetCore.Mvc"))
                    return true;
                current = current.BaseType;
            }
            return false;
        }
        public static bool IsTestingMethod(this IMethodSymbol method)
        {
            return method.GetAttributes(attr =>
                   // MSTest
                   attr.HasName("TestMethodAttribute", "Microsoft.VisualStudio.TestTools.UnitTesting") ||
                   // NUnit
                   attr.HasName("TestAttribute", "NUnit.Framework") ||
                   // XUnit
                   attr.HasName("FactAttribute", "Xunit"))
                .Any();
        }

        public static bool IsInterfaceImplementation(this IMethodSymbol method)
        {
            var containingType = method.ContainingType;
            foreach (var interfaceType in containingType.AllInterfaces)
            {
                foreach (var candidate in interfaceType.GetMembers()
                    .OfType<IMethodSymbol>())
                {
                    var implementation = containingType.FindImplementationForInterfaceMember(candidate);
                    if (implementation == null)
                        continue;
                    if (SymbolEqualityComparer.Default.Equals(implementation, method))
                        return true;
                }
            }
            return false;
        }

        public static IEnumerable<IMethodSymbol> ListPotentialAlternatives(ITypeSymbol receiverType, string targetName, SemanticModel semanticModel, int position)
        {
            // Check type and bases
            var current = receiverType;
            while (current != null)
            {
                foreach (var candidate in current.GetMembers()
                    .OfType<IMethodSymbol>()
                    .Where(x => x.Name == targetName))
                {
                    yield return candidate;
                }
                current = current.BaseType;
            }

            // Check interfaces
            foreach (var interfaceType in receiverType.AllInterfaces)
            {
                foreach (var candidate in interfaceType.GetMembers()
                    .OfType<IMethodSymbol>()
                    .Where(x => x.Name == targetName))
                {
                    yield return candidate;
                }
            }

            // Check extensions
            var extensionMethods = MethodExtensions.ListExtensionMethodsFor(receiverType, semanticModel, position);
            foreach (var candidate in extensionMethods
                .Where(x => x.Name == targetName))
            {
                yield return candidate;
            }
        }
        public static IMethodSymbol[] ListExtensionMethodsFor(ITypeSymbol type, SemanticModel semanticModel, int position)
        {
            return semanticModel.LookupSymbols(position)
              .Where(x => x.IsStatic)
              .OfType<INamedTypeSymbol>()
              .SelectMany(x => x.GetMembers())
              .OfType<IMethodSymbol>()
              .Where(x => x.IsExtensionMethod)
              .Where(x => x.ReduceExtensionMethod(type) != null)
              .ToArray();
        }
    }
}
