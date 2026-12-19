using System.Collections.Immutable;

namespace Abaddax.Roslyn.Analyzers.Framework.Analysis.VariableFlow.Models
{
    /// <summary>
    /// An object instance on the heap, maintaining its field mappings.
    /// </summary>
    internal sealed class HeapNode
    {
        public PossibleValue PossibleValue { get; }
        public ImmutableDictionary<AccessSymbol, IAbstractValue> Fields { get; }

        private HeapNode(PossibleValue possibleValue, ImmutableDictionary<AccessSymbol, IAbstractValue> fields)
        {
            PossibleValue = possibleValue;
            Fields = fields?.WithComparers(AccessSymbol.EqualityComparer) ?? throw new ArgumentNullException(nameof(fields));
        }

        public static HeapNode Create(PossibleValue possibleValue)
        {
            return new HeapNode(
                possibleValue,
                ImmutableDictionary<AccessSymbol, IAbstractValue>.Empty.WithComparers(AccessSymbol.EqualityComparer));
        }
        public HeapNode WithFields(ImmutableDictionary<AccessSymbol, IAbstractValue> fields)
        {
            return new HeapNode(
                PossibleValue,
                fields.WithComparers(AccessSymbol.EqualityComparer));
        }

        public IAbstractValue? TryGetField(AccessSymbol field)
        {
            if (Fields.TryGetValue(field, out var pointsTo))
                return pointsTo;
            return null;
        }
        public HeapNode SetField(AccessSymbol field, IAbstractValue targetSet)
        {
            return new HeapNode(PossibleValue, Fields.SetItem(field, targetSet));
        }
    }

}
