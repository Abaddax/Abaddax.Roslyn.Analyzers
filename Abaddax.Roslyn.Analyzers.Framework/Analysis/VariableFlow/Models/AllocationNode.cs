using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.FlowAnalysis;

namespace Abaddax.Roslyn.Analyzers.Framework.Analysis.VariableFlow.Models
{
    file sealed class AllocationNodeEqualityComparer : IEqualityComparer<AllocationNode>
    {
        public bool Equals(AllocationNode? x, AllocationNode? y)
        {
            if (x is null && y is null)
                return true;
            if (x is null || y is null)
                return false;
            if (!SymbolEqualityComparer.Default.Equals(x.Type, y.Type))
                return false;
            if (!x.Location.Equals(y.Location))
                return false;
            return (x.CaptureId, y.CaptureId) switch
            {
                (null, null) => true,
                (not null, not null) => x.CaptureId.Value.Equals(y.CaptureId.Value),
                _ => false
            };
        }
        public int GetHashCode(AllocationNode? obj)
        {
            if (obj == null)
                return 0;
            //Generate hash using ValueTuple
            return (
                    SymbolEqualityComparer.Default.GetHashCode(obj.Type),
                    obj.Location.GetHashCode(),
                    obj.CaptureId?.GetHashCode() ?? 0
                ).GetHashCode();
        }
    }

    /// <summary>
    /// A unique heap allocation.
    /// </summary>
    internal sealed class AllocationNode
    {
        public static readonly IEqualityComparer<AllocationNode> EqualityComparer = new AllocationNodeEqualityComparer();

        public ITypeSymbol Type { get; }
        public Location Location { get; }
        public CaptureId? CaptureId { get; }
        public AllocationNode(ITypeSymbol type, Location location, CaptureId? captureId)
        {
            Type = type ?? throw new ArgumentNullException(nameof(type));
            Location = location ?? throw new ArgumentNullException(nameof(location));
            CaptureId = captureId;
        }
        public override string ToString() => $"Alloc_{Location}[{Type.ToDisplayString()}]";
    }
}
