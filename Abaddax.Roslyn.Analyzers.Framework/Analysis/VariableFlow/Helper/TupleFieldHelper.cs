using Microsoft.CodeAnalysis;

namespace Abaddax.Roslyn.Analyzers.Framework.Analysis.VariableFlow.Helper
{
    internal static class TupleFieldHelper
    {
        public static IFieldSymbol StripTupleNaming(IFieldSymbol field)
        {
            var tupleType = field.ContainingType;
            if (tupleType?.IsTupleType != true)
                return field;

            // For Roslyn (int A, int).Item1 is not the same as (int, int).Item1
            // So we need to construct the tuple type again from the current type
            // to strip away the tuple naming
            // (using only field.CorrespondingTupleField does not help in this case)

            field = field.CorrespondingTupleField ?? field;

            // Already all unnamed, nothing to strip
            if (tupleType.TupleElements.All(x => !x.IsExplicitlyNamedTupleElement))
                return field;

            int tupleFieldIndex = -1;
            for (int i = 0; i < tupleType.TupleElements.Length; i++)
            {
                var tupleElement = tupleType.TupleElements[i].CorrespondingTupleField ?? tupleType.TupleElements[i];
                if (SymbolEqualityComparer.Default.Equals(field, tupleElement))
                {
                    tupleFieldIndex = i;
                    break;
                }
            }
            if (tupleFieldIndex == -1)
                return field;

            var genericTupleType = tupleType.OriginalDefinition;
            if (!genericTupleType.IsGenericType)
                return field;
            tupleType = genericTupleType.Construct(tupleType.TypeArguments.ToArray());

            var actualField = tupleType.TupleElements[tupleFieldIndex];
            return actualField;
        }
    }
}
