using System.Linq.Expressions;

namespace Abaddax.Roslyn.Analyzers.Attributes
{
    /// <summary>
    /// Suppresses nullability warnings on a <see cref="Expression"/>&lt;<see cref="System.Delegate"/>&gt; parameter
    /// </summary>
    [AttributeUsage(AttributeTargets.Parameter, AllowMultiple = false)]
    public sealed class SuppressNullabilityExpressionAttribute : Attribute;
}
