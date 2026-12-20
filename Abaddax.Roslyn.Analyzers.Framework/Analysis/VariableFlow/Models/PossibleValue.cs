using Abaddax.Roslyn.Analyzers.Framework.Helper;
using Microsoft.CodeAnalysis;

namespace Abaddax.Roslyn.Analyzers.Framework.Analysis.VariableFlow.Models
{
    file sealed class PossibleValueEqualityComparer : IEqualityComparer<PossibleValue>
    {
        public bool Equals(PossibleValue x, PossibleValue y)
        {
            return OperationEqualityComparer.Default.Equals(x.Operation, y.Operation);
        }
        public int GetHashCode(PossibleValue obj)
        {
            return OperationEqualityComparer.Default.GetHashCode(obj.Operation);
        }
    }
    /// <summary>
    /// Possible value of a variable
    /// </summary>
    internal readonly struct PossibleValue
    {
        public static readonly IEqualityComparer<PossibleValue> EqualityComparer = new PossibleValueEqualityComparer();

        /// <summary>
        /// Invalid possible value, meaning we know there is a value, but the value is not conclusive
        /// </summary>
        public static readonly PossibleValue Invalid = new PossibleValue(null, true);

        public bool IsInvalid => Operation == null;

        public IOperation? Operation { get; }

        private PossibleValue(IOperation? operation, bool isInvalid)
        {
            if (!isInvalid && operation == null)
                throw new ArgumentNullException(nameof(operation));
            Operation = operation;
        }

        public PossibleValue(IOperation operation)
            : this(operation, false) { }

        public static PossibleValue FromOperation(IOperation operation)
        {
            return new PossibleValue(operation);
        }
        public static PossibleValue FromOperationOrInvalid(IOperation? operation)
        {
            if (operation == null)
                return Invalid;
            return new PossibleValue(operation);
        }

        public override string ToString()
        {
            return Operation?.Syntax.ToFullString() ?? "<invalid>";
        }
    }
}
