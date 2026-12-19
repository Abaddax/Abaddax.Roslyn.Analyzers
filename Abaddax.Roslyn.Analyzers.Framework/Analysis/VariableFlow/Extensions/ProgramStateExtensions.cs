using Abaddax.Roslyn.Analyzers.Framework.Analysis.VariableFlow.Models;
using Abaddax.Roslyn.Analyzers.Framework.Extensions;
using Abaddax.Roslyn.Analyzers.Framework.Helper;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.FlowAnalysis;
using Microsoft.CodeAnalysis.Operations;

namespace Abaddax.Roslyn.Analyzers.Framework.Analysis.VariableFlow.Extensions
{
    internal static class ProgramStateExtensions
    {
        /// <summary>
        /// Allocates a new variable on the stack (value types) or heap (reference types)
        /// </summary>
        /// <example>
        /// Operation: x = new Type();
        /// </example>
        public static ProgramState Allocate(this ProgramState state, AccessPathRoot variableSymbol, ITypeSymbol objectType, IOperation? allocationOperation)
        {
            var value = AllocateDefaultValueForType(ref state, objectType, allocationOperation);
            return state.WithEnvironment(variableSymbol, value);
        }

        /// <summary>
        /// Assigns the value of <paramref name="sourcePath"/> to <paramref name="targetPath"/>
        /// </summary>
        /// <remarks>
        /// Automatically handles reference aliasing vs value-type cloning
        /// </remarks>
        /// <example>
        /// y = x; x.Prop = y.Prop;:
        /// </example>
        public static ProgramState Assign(this ProgramState state, AccessPath targetPath, AccessPath sourcePath)
        {
            var sourceVal = EvaluatePath(ref state, sourcePath);
            var copiedVal = sourceVal.Copy();
            return state.Write(targetPath, copiedVal);
        }

        /// <summary>
        /// Writes a <paramref name="value"/> to the given <paramref name="path"/>
        /// </summary>
        /// <remarks>
        /// Automatically routing between stack/heap variables and nested fields
        /// </remarks>
        public static ProgramState Write(this ProgramState state, AccessPath path, IAbstractValue value)
        {
            if (path.Members.IsEmpty)
            {
                //Root-level assignment
                return state.WithEnvironment(path.Root, value);
            }

            var parentPathMembers = path.Members.RemoveAt(path.Members.Length - 1);
            var targetMember = path.Members.Last();

            var parentPath = AccessPath.FromRoot(path.Root).AppendRange(parentPathMembers);
            var parentVal = EvaluatePath(ref state, parentPath);

            var updatedParentVal = WriteNested(ref state, parentVal, targetMember, value);

            //Recursively write the update back up to its parent path until we reach the root
            return state.Write(parentPath, updatedParentVal);
        }

        /// <summary>
        /// Writes a <paramref name="memberValue"/> to the given <paramref name="parentValue"/> at <paramref name="targetMember"/>
        /// </summary>
        /// <remarks>
        /// Automatically routing between stack/heap variables and nested fields
        /// </remarks>
        public static IAbstractValue WriteNested(ref ProgramState state, IAbstractValue parentValue, AccessSymbol targetMember, IAbstractValue memberValue)
        {
            return parentValue switch
            {
                ReferenceTypeValue refVal => WriteToHeap(ref state, refVal, targetMember, memberValue),
                ValueTypeValue valVal => WriteToStack(valVal, targetMember, memberValue),
                _ => parentValue
            };

            static IAbstractValue WriteToHeap(ref ProgramState state, ReferenceTypeValue refVal, AccessSymbol targetMember, IAbstractValue valueToAssign)
            {
                // Reference Type -> Update Heap across all target allocation sites
                foreach (var site in refVal.Nodes)
                {
                    if (state.HeapStore.TryGetValue(site, out var heapNode))
                    {
                        var updatedHeapNode = heapNode.SetField(targetMember, valueToAssign);
                        state = state.WithHeap(site, updatedHeapNode);
                    }
                }
                // Reference itself did not change, only the references heap allocations
                return refVal;
            }
            static IAbstractValue WriteToStack(ValueTypeValue valVal, AccessSymbol targetMember, IAbstractValue valueToAssign)
            {
                var updatedFields = valVal.Fields.SetItem(targetMember, valueToAssign);
                var updatedVal = new ValueTypeValue(updatedFields);
                return updatedVal;
            }
        }

        /// <summary>
        /// Invalidated all possible value for every nested field of the <paramref name="path"/>
        /// </summary>
        public static ProgramState InvalidateNested(this ProgramState state, AccessPath path, bool keepUntilFirstRevType = false)
        {
            var value = EvaluatePath(ref state, path);
            var updatedValue = InvalidateRecursive(value, ref state, keepUntilFirstRevType);
            return state.Write(path, updatedValue);

            static IAbstractValue InvalidateRecursive(IAbstractValue value, ref ProgramState state, bool keepUntilFirstRevType)
            {
                switch (value)
                {
                    case ValueTypeValue valVal:
                    {
                        if (valVal.Fields.IsEmpty)
                        {
                            if (keepUntilFirstRevType)
                                return valVal; // Nothing to invalidate
                            return ValueTypeValue.Invalid;
                        }
                        var updatedFields = valVal.Fields;
                        foreach (var field in valVal.Fields)
                        {
                            var updatedVal = InvalidateRecursive(field.Value, ref state, keepUntilFirstRevType);
                            if (!keepUntilFirstRevType)
                                updatedFields = updatedFields.SetItem(field.Key, updatedVal);
                        }
                        return new ValueTypeValue(updatedFields);
                    }
                    case ReferenceTypeValue refVal:
                    {
                        foreach (var allocationNode in refVal.Nodes)
                        {
                            if (!state.HeapStore.TryGetValue(allocationNode, out var heapNode))
                                continue;
                            if (!keepUntilFirstRevType)
                                heapNode = HeapNode.Create(PossibleValue.Invalid).WithFields(heapNode.Fields);
                            var updatedFields = heapNode.Fields;
                            foreach (var field in heapNode.Fields)
                            {
                                var updatedVal = InvalidateRecursive(field.Value, ref state, false);
                                updatedFields = updatedFields.SetItem(field.Key, updatedVal);
                            }
                            heapNode = heapNode.WithFields(updatedFields);
                            state = state.WithHeap(allocationNode, heapNode);
                        }
                        return refVal;
                    }
                    default:
                        return value;
                }
            }
        }

        /// <summary>
        /// Removed the give <paramref name="path"/> from the state
        /// </summary>
        public static ProgramState Delete(this ProgramState state, AccessPath path)
        {
            if (path.Members.IsEmpty)
                return new ProgramState(state.Environment.Remove(path.Root), state.HeapStore);

            var accessSymbol = path.Members.Last();
            var parentPath = AccessPath.FromRoot(path.Root).AppendRange(path.Members.Take(path.Members.Length - 1));
            var parent = EvaluatePath(ref state, parentPath);
            switch (parent)
            {
                case ValueTypeValue valVal:
                {
                    if (!valVal.Fields.ContainsKey(accessSymbol))
                        return state;
                    var updatedFields = valVal.Fields.Remove(accessSymbol);
                    var updatedVal = new ValueTypeValue(updatedFields);
                    return state.Write(parentPath, updatedVal);
                }
                case ReferenceTypeValue refVal:
                {
                    foreach (var allocationNode in refVal.Nodes)
                    {
                        if (!state.HeapStore.TryGetValue(allocationNode, out var heapNode))
                            continue;
                        if (!heapNode.Fields.ContainsKey(accessSymbol))
                            continue;
                        var updatedFields = heapNode.Fields.Remove(accessSymbol);
                        heapNode = heapNode.WithFields(updatedFields);
                        state = state.WithHeap(allocationNode, heapNode);
                    }
                    return state;
                }
                default:
                    return state;
            }
        }


        /// <summary>
        /// Allocates or writes the default value for <paramref name="objectType"/> to the <paramref name="path"/>
        /// </summary>
        public static ProgramState AllocateOrWriteDefault(this ProgramState state, AccessPath path, ITypeSymbol objectType, IOperation? allocationOperation)
        {
            if (path.Members.IsEmpty && path.Root.Access?.Symbol is ILocalSymbol localSym)
                return state.Allocate(path.Root, localSym.Type, allocationOperation);
            var value = AllocateDefaultValueForType(ref state, objectType, allocationOperation);
            return state.Write(path, value);
        }
        /// <summary>
        /// Allocates value and returns the default value for <paramref name="objectType"/>
        /// </summary>
        public static IAbstractValue AllocateDefaultValueForType(ref ProgramState state, ITypeSymbol objectType, IOperation? allocationOperation)
        {
            if (IsValueType(objectType))
            {
                // Nested struct write -> x.Prop = new MyStruct();
                return new ValueTypeValue(PossibleValue.FromOperationOrInvalid(allocationOperation));
            }
            else
            {
                // Nested class write -> x.Prop = new MyClass();
                state = state.AllocateReferenceType(objectType, allocationOperation,
                    out var refVal);
                return refVal;
            }
        }
        private static ProgramState AllocateReferenceType(this ProgramState state, ITypeSymbol objectType, IOperation? allocationOperation,
            out ReferenceTypeValue refVal)
        {
            var site = new AllocationNode(objectType,
                allocationOperation?.Syntax.GetLocation() ?? Location.None,
                allocationOperation switch
                {
                    IFlowCaptureOperation flowCapture => flowCapture.Id,
                    IFlowCaptureReferenceOperation flowCaptureRef => flowCaptureRef.Id,
                    _ => null
                });
            var heapNode = HeapNode.Create(PossibleValue.FromOperationOrInvalid(allocationOperation));
            refVal = new ReferenceTypeValue([site]);
            return state.WithHeap(site, heapNode);
        }
        public static bool IsValueType(ITypeSymbol type)
        {
            if (type.IsValueType)
                return true;
            //Span is basically a wrapper around a point and therefore we need to copy by ref instead of by val
            if (type.HasName("Span", "System"))
                return true;
            return false;
        }

        /// <summary>
        /// Evaluates a nested AccessPath (e.g., x.Prop1.Prop2) to retrieve its AbstractValue.
        /// Handles multiple parents/allocation sites automatically via set unioning.
        /// </summary>
        /// <remarks>
        /// Automatically adds missing parents from <paramref name="path"/>
        /// </remarks>
        public static IAbstractValue EvaluatePath(ref ProgramState state, AccessPath path)
        {
            if (!state.Environment.TryGetValue(path.Root, out var currentVal))
            {
                if (path.Root.IsStatic)
                {
                    //Allocate missing static-type
                    state = state.Allocate(path.Root, (ITypeSymbol)path.Root.Access.Value.Symbol!, path.Root.Access.Value.AccessOperation);
                    currentVal = state.Environment[path.Root];
                }
                else if (path.Root.Access?.AccessOperation?.Type is ITypeSymbol type)
                {
                    // Allocate missing root
                    state = state.Allocate(path.Root, type, path.Root.Access.Value.AccessOperation);
                    currentVal = state.Environment[path.Root];
                }
                else if (path.Root.Access?.Symbol is IParameterSymbol parameter)
                {
                    // Allocate missing parameter root
                    state = state.Allocate(path.Root, parameter.Type, null);
                    currentVal = state.Environment[path.Root];
                }
                else if (path.Root.Access?.Symbol is ILocalSymbol local)
                {
                    // Allocate missing local root
                    state = state.Allocate(path.Root, local.Type, null);
                    currentVal = state.Environment[path.Root];
                }
                else
                {
                    return ReferenceTypeValue.Empty;
                }
            }

            var currentPath = AccessPath.FromRoot(path.Root);
            foreach (var member in path.Members)
            {
                currentPath = currentPath.Append(member);
                currentVal = currentVal switch
                {
                    ReferenceTypeValue refVal => ResolveOrAddHeapMember(ref state, refVal, currentPath, member),
                    ValueTypeValue structVal => ResolveOrAddStackMember(ref state, structVal, currentPath, member),
                    _ => ReferenceTypeValue.Empty
                };
            }

            return currentVal;

            static IAbstractValue ResolveOrAddHeapMember(ref ProgramState state, ReferenceTypeValue refVal, AccessPath currentPath, AccessSymbol member)
            {
                IAbstractValue accumulated = ReferenceTypeValue.Empty;
                foreach (var site in refVal.Nodes)
                {
                    if (state.HeapStore.TryGetValue(site, out var heapNode) &&
                        heapNode.TryGetField(member) is IAbstractValue fieldVal)
                    {
                        //For invocations allocate a new reference and do not share existing references!!
                        if (member is { Symbol: IMethodSymbol })
                        {
                            if (member.AccessOperation == null)
                                goto ALLOCATE_NEW;
                            var knowAllocation = GetPossibleValues(state, fieldVal).ExactlyOneOrDefault();
                            if (!OperationEqualityComparer.Default.Equals(knowAllocation, member.AccessOperation))
                                goto ALLOCATE_NEW;
                            //We already allocated the exact same invocation operation
                            //Is this and only this case we can reuse the existing reference, because it comes from the excact same incovation
                        }
                        accumulated = accumulated.Merge(fieldVal);
                        continue;
                    }
                ALLOCATE_NEW:
                    var defaultValue = GetDefaultValueForMember(ref state, member);
                    state = state.Write(currentPath, defaultValue);
                    accumulated = accumulated.Merge(defaultValue);
                }
                return accumulated;
            }
            static IAbstractValue ResolveOrAddStackMember(ref ProgramState state, ValueTypeValue structVal, AccessPath currentPath, AccessSymbol member)
            {
                if (structVal.Fields.TryGetValue(member, out var val))
                    return val;
                var defaultValue = GetDefaultValueForMember(ref state, member);
                state = state.Write(currentPath, defaultValue);
                return defaultValue;
            }
            static IAbstractValue GetDefaultValueForMember(ref ProgramState state, AccessSymbol member)
            {
                // Prefer type of actual operation in case of casts
                var memberType = member.AccessOperation switch
                {
                    IConversionOperation cast => cast.Type,
                    _ => member.Symbol switch
                    {
                        IFieldSymbol field => field.Type,
                        IPropertySymbol property => property.Type,
                        IMethodSymbol method => method.ReturnType,
                        _ => null
                    }
                };
                if (memberType == null)
                    return ReferenceTypeValue.Empty;
                return AllocateDefaultValueForType(ref state, memberType, member.AccessOperation);
            }
        }

        /// <summary>
        /// Finds the corresponding <see cref="ProgramState"/> for the given <paramref name="operation"/>
        /// </summary>
        public static ProgramState? TryGetState(IReadOnlyDictionary<IOperation, ProgramState> states, ControlFlowGraph cfg, IOperation operation)
        {
            var cfgOperation = cfg.FindMatchingOperation(operation);
            if (cfgOperation == null)
                return null;
            while (cfgOperation != null)
            {
                if (states.TryGetValue(cfgOperation, out var methodState))
                    return methodState;
                cfgOperation = cfgOperation.Parent;
            }
            return null;
        }
        /// <summary>
        /// Gets the known possible values at the state of the given <paramref name="variableReference"/> inside the method
        /// </summary>
        public static IEnumerable<IOperation?> GetPossibleLastValues(IReadOnlyDictionary<IOperation, ProgramState> states, ControlFlowGraph cfg, IOperation variableReference)
        {
            var operation = cfg.FindMatchingOperation(variableReference);
            if (operation == null)
                yield break;
            var state = TryGetState(states, cfg, operation);
            if (state == null)
                yield break;
            var accessPath = VariableFlowAnalysis.TryBuildAccessPath(operation, out _);
            if (accessPath == null)
                yield break;
            var value = EvaluatePath(ref state, accessPath.Value);
            if (value == null)
                yield break;
            foreach (var possibleValue in GetPossibleValues(state, value))
            {
                // Do not return itself
                if (!OperationEqualityComparer.Default.Equals(possibleValue, operation))
                    yield return possibleValue;
            }
        }
        /// <summary>
        /// Gets the known possible values of the given <paramref name="variableReference"/> at the exit of the method
        /// </summary>
        public static IEnumerable<IOperation?> GetPossibleExitValues(IEnumerable<ProgramState> exitStates, IOperation variableReference)
        {
            var accessPath = VariableFlowAnalysis.TryBuildAccessPath(variableReference, out _);
            if (accessPath == null)
                yield break;
            foreach (var exitState in exitStates)
            {
                var state = exitState;
                var value = EvaluatePath(ref state, accessPath.Value);
                if (value == null)
                    continue;
                foreach (var possibleValue in GetPossibleValues(state, value))
                {
                    // Do not return itself
                    if (!OperationEqualityComparer.Default.Equals(possibleValue, variableReference))
                        yield return possibleValue;
                }
            }
        }
        /// <summary>
        /// Returns the stored possible values of the given <paramref name="value"/>
        /// </summary>
        public static IEnumerable<IOperation?> GetPossibleValues(ProgramState state, IAbstractValue value)
        {
            switch (value)
            {
                case ValueTypeValue valVal:
                {
                    foreach (var possibleValue in valVal.PossibleValues)
                    {
                        yield return possibleValue.Operation;
                    }
                    yield break;
                }
                case ReferenceTypeValue refVal:
                {
                    foreach (var node in refVal.Nodes)
                    {
                        if (!state.HeapStore.TryGetValue(node, out var heapNode))
                            yield return null;
                        else
                            yield return heapNode.PossibleValue.Operation;
                    }
                    yield break;
                }
                default:
                    yield break;
            }
        }

    }
}
