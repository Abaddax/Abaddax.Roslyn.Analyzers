using Abaddax.Roslyn.Analyzers.Framework.Analysis.VariableFlow.Models;
using Abaddax.Roslyn.Analyzers.Framework.Helper;
using Microsoft.CodeAnalysis;
using System.Collections.Immutable;

namespace Abaddax.Roslyn.Analyzers.Framework.Models
{
    public sealed class AnalysisCache
    {
        private readonly Dictionary<VariableFlowAnalysisInput, VariableFlowState?> _variableFlowCache = new(VariableFlowAnalysisInput.EqualityComparer);

        public AnalysisCache() { }

        internal void CacheVariableFlowResult(
            IMethodSymbol method,
            IReadOnlyDictionary<IParameterSymbol, ParameterValue>? knownArguments,
            VariableFlowState? result)
        {
            var input = new VariableFlowAnalysisInput(method, knownArguments);
            _variableFlowCache[input] = result;
        }

        internal bool TryGetCachedVariableFlowResult(
            IMethodSymbol method,
            IReadOnlyDictionary<IParameterSymbol, ParameterValue>? knownArguments,
            out VariableFlowState? result)
        {
            var input = new VariableFlowAnalysisInput(method, knownArguments);
            return _variableFlowCache.TryGetValue(input, out result);
        }

        #region Helper
        private sealed class VariableFlowAnalysisInputEqualityComparer : IEqualityComparer<VariableFlowAnalysisInput>
        {
            public bool Equals(VariableFlowAnalysisInput x, VariableFlowAnalysisInput y)
            {
                if (!SymbolEqualityComparer.Default.Equals(x.Method, y.Method))
                    return false;
                if (x.KnownArguments.Count != y.KnownArguments.Count)
                    return false;
                foreach (var argumentX in x.KnownArguments)
                {
                    if (!y.KnownArguments.TryGetValue(argumentX.Key, out var argumentY))
                        return false;
                    if (!OperationEqualityComparer.SyntaxEquality.Equals(argumentX.Value.Parameter, argumentY.Parameter))
                        return false;
                }
                return true;
            }
            public int GetHashCode(VariableFlowAnalysisInput obj)
            {
                //Generate hash using ValueTuple
                return (
                        SymbolEqualityComparer.Default.GetHashCode(obj.Method),
                        obj.KnownArguments.Count
                    ).GetHashCode();
            }
        }
        private sealed class VariableFlowAnalysisInput
        {
            public static readonly IEqualityComparer<VariableFlowAnalysisInput> EqualityComparer = new VariableFlowAnalysisInputEqualityComparer();
            public IMethodSymbol Method { get; }
            public ImmutableDictionary<IParameterSymbol, ParameterValue> KnownArguments { get; }

            public VariableFlowAnalysisInput(IMethodSymbol method, IReadOnlyDictionary<IParameterSymbol, ParameterValue>? knownArguments)
            {
                Method = method ?? throw new ArgumentNullException(nameof(method));
                KnownArguments = knownArguments?.ToImmutableDictionary(SymbolEqualityComparer.Default) ?? ImmutableDictionary<IParameterSymbol, ParameterValue>.Empty;
            }
        }
        #endregion
    }
}
