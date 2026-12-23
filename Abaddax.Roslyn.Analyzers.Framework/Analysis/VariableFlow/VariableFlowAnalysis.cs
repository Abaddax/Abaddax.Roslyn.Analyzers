using Abaddax.Roslyn.Analyzers.Framework.Analysis.VariableFlow.Extensions;
using Abaddax.Roslyn.Analyzers.Framework.Analysis.VariableFlow.Helper;
using Abaddax.Roslyn.Analyzers.Framework.Analysis.VariableFlow.Models;
using Abaddax.Roslyn.Analyzers.Framework.Extensions;
using Abaddax.Roslyn.Analyzers.Framework.Helper;
using Abaddax.Roslyn.Analyzers.Framework.Models;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;
using Microsoft.CodeAnalysis.FlowAnalysis;
using Microsoft.CodeAnalysis.Operations;
using System.Collections.Immutable;
using System.Diagnostics;

namespace Abaddax.Roslyn.Analyzers.Framework.Analysis.VariableFlow
{
    public static class VariableFlowAnalysis
    {
        public static VariableFlowState? RunAnalysis(
            SyntaxNode methodBody,
            SemanticModel semanticModel,
            IReadOnlyDictionary<IParameterSymbol, ParameterValue>? knownArguments,
            CancellationToken cancellationToken,
            AnalysisCache? analysisCache = null)
        {
            var methodSymbol = methodBody.GetContainingMethodSymbol(semanticModel, cancellationToken);
            if (methodSymbol == null)
                return null;
            var methodOperation = semanticModel.GetOperation(methodBody, cancellationToken);
            if (methodOperation == null)
                return null;
            var cfg = methodOperation.GetControlFlowGraph(cancellationToken);
            if (cfg == null)
                return null;
            if (methodSymbol.MethodKind is MethodKind.LocalFunction or MethodKind.LambdaMethod or MethodKind.DelegateInvoke)
            {
                cfg = cfg.GetLocalFunctionCfg(methodSymbol, cancellationToken);
                if (cfg == null)
                    return null;
            }
            return RunAnalysis(methodSymbol, cfg, semanticModel, knownArguments, cancellationToken,
                analysisCache: analysisCache);
        }
        public static VariableFlowState? RunAnalysis(
            IMethodSymbol methodSymbol,
            ControlFlowGraph cfg,
            SemanticModel semanticModel,
            IReadOnlyDictionary<IParameterSymbol, ParameterValue>? knownArguments,
            CancellationToken cancellationToken,
            AnalysisCache? analysisCache = null)
        {
            try
            {
                // Find already computed results in cache
                if (analysisCache != null &&
                    analysisCache.TryGetCachedVariableFlowResult(methodSymbol, knownArguments, out var cachedResult))
                {
                    return cachedResult;
                }

                // Prefill "empty" state with the static and "this" instance
                var emptyState = ProgramState.Empty;
                emptyState = emptyState.Allocate(AccessPathRoot.Static(methodSymbol.ContainingType), methodSymbol.ContainingType, null);
                if (!methodSymbol.IsStatic)
                    emptyState = emptyState.Allocate(AccessPathRoot.This, methodSymbol.ContainingType, null);

                // Inject known arguments
                if (knownArguments != null)
                    emptyState = InjectKnownArguments(emptyState, knownArguments);

                var result = RunAnalysisInternal(
                    new VariableFlowAnalysisContext()
                    {
                        CFG = cfg,
                        SemanticModel = semanticModel,
                        CallStack = new HashSet<IMethodSymbol>([methodSymbol], SymbolEqualityComparer.Default),
                        MaxCallStackDepth = 10,
                        EmptyState = emptyState
                    },
                    cancellationToken);
                analysisCache?.CacheVariableFlowResult(methodSymbol, knownArguments, result);
                return result;
            }
            catch (Exception ex)
            {
                Debug.WriteLine(ex);
#if DEBUG
                throw;
#else
                analysisCache?.CacheVariableFlowResult(methodSymbol, knownArguments, null);
                return null;
#endif
            }
        }

        #region Internal
        /// <summary>
        /// Internal resolver for <see cref="RunAnalysis(IMethodSymbol, ControlFlowGraph, SemanticModel, IReadOnlyDictionary{IParameterSymbol, ParameterValue}?, CancellationToken)"/>
        /// </summary>
        private static VariableFlowState? RunAnalysisInternal(
            VariableFlowAnalysisContext analysisContext,
            CancellationToken cancellationToken)
        {
            // Track In-States and Out-States for every basic block
            var blockInStates = new Dictionary<BasicBlock, ProgramState>();
            var blockOutStates = new Dictionary<BasicBlock, ProgramState>();
            var exitStates = new Dictionary<BasicBlock, ProgramState>();

            var states = new Dictionary<IOperation, ProgramState>(OperationEqualityComparer.Default);

            // Running only once is not enough, because not all predecessor blocks can always be executed before
            // (In some complex branching scenarios)
            // Keep running until the analysis reaches a stable state
            int iteration = 0;
            bool hasChanges = true;
            while (hasChanges)
            {
                if (iteration++ > 10)
                    throw new Exception("Failed to reach stable state");
                hasChanges = false;
                exitStates.Clear();

                foreach (var block in analysisContext.CFG.TraverseCfg(
                    branchValueResolver: branchValue =>
                    {
                        var value = ProgramStateExtensions.GetPossibleLastValues(states, analysisContext.CFG, branchValue)
                            .ExactlyOneOrDefault();
                        return value;
                    },
                    cancellationToken: cancellationToken))
                {
                    // Compute IN state by MERGING Out-states of all incoming predecessor blocks
                    ProgramState? currentState = null;
                    foreach (var predecessor in block.GetPredecessors(analysisContext.CFG))
                    {
                        if (!blockOutStates.TryGetValue(predecessor, out var predecessorOutState))
                            continue;
                        currentState = currentState == null
                            ? predecessorOutState
                            : ProgramState.Merge(currentState, predecessorOutState);
                    }
                    currentState ??= analysisContext.EmptyState;
                    blockInStates[block] = currentState;

                    // Execute transfer functions for every operation inside this basic block
                    VariableFlowTransferState transferState = VariableFlowTransferState.Empty;
                    foreach (var operation in block.GetOperations())
                    {
                        currentState = TransferOperation(analysisContext, currentState, operation, cancellationToken, out var nestedTransferState);
                        states[operation] = currentState;
                        transferState = VariableFlowTransferState.Merge(transferState, nestedTransferState);
                    }
                    // Merge transfer state into states
                    foreach (var nestedOperationState in transferState.NestedOperationStates)
                    {
                        var nestedState = nestedOperationState.Value;
                        if (states.TryGetValue(nestedOperationState.Key, out var currentNestedState))
                        {
                            nestedState = ProgramState.Merge(currentNestedState, nestedState);
                        }
                        states[nestedOperationState.Key] = nestedState;
                    }

                    // Check if Out-state changed. If yes, add successors back to the worklist.
                    if (!blockOutStates.TryGetValue(block, out var oldOutState))
                        oldOutState = analysisContext.EmptyState;

                    if (!oldOutState.IsEquivalentTo(currentState))
                    {
                        blockOutStates[block] = currentState;
                        hasChanges = true;
                    }

                    // Store exit blocks
                    if (block.Kind == BasicBlockKind.Exit)
                    {
                        if (exitStates.TryGetValue(block, out var currentExitState))
                            currentState = ProgramState.Merge(currentExitState, currentState);
                        exitStates[block] = currentState;
                    }
                }
            }

            return new VariableFlowState(analysisContext.CFG, states, exitStates.Values);
        }

        private static ProgramState TransferOperation(
            VariableFlowAnalysisContext analysisContext,
            ProgramState state,
            IOperation operation,
            CancellationToken cancellationToken,
            out VariableFlowTransferState transferState)
        {
            cancellationToken.ThrowIfCancellationRequested();
            transferState = VariableFlowTransferState.Empty;
            return operation switch
            {
                // Unwrap statement
                IExpressionStatementOperation statement => TransferOperation(analysisContext, state, statement.Operation, cancellationToken, out transferState),
                // Discard Assignment (e.g. _ = x = 1;)
                IAssignmentOperation discardAssign when
                    discardAssign.Target is IDiscardOperation
                    => TransferOperation(analysisContext, state, discardAssign.Value, cancellationToken, out transferState),
                // Deconstruct Assignments (e.g. (x, y) = (1, 2);)
                IDeconstructionAssignmentOperation deconstruct => HandleDeconstructAssignment(analysisContext, state, deconstruct, cancellationToken, out transferState),
                // Compound Assignments (e.g. x += 1;)
                ICompoundAssignmentOperation compound => HandleCompoundAssignment(analysisContext, state, compound, cancellationToken, out transferState),
                // Coalesce Assignment (e.g. x ??= 1;)
                // Not represented as an ICoalesceAssignmentOperation in the CFG -> workaround
                IAssignmentOperation coalesce when
                    coalesce.Syntax.IsKind(SyntaxKind.CoalesceAssignmentExpression)
                    => HandleCoalesceAssignment(analysisContext, state, coalesce, cancellationToken, out transferState),
                // Variable Declaration or Assignment (e.g., x = new Foo(); or y = x;)
                ISimpleAssignmentOperation assign => HandleSimpleAssignment(analysisContext, state, assign, cancellationToken, out transferState),
                // Invocation (e.g. x.Func(); x.Func(out var y);)
                IInvocationOperation invocation => HandleInvocation(analysisContext, state, invocation, cancellationToken, out transferState),
                // FlowCaptures (automatic CFG temporary values)
                IFlowCaptureOperation flowCapture => HandleFlowCapture(analysisContext, state, flowCapture, cancellationToken, out transferState),
                // Postfix/Prefix increment/decrement (e.g x++;)
                IIncrementOrDecrementOperation incrementOrDecrement => HandleIncrementOrDecrement(analysisContext, state, incrementOrDecrement, cancellationToken, out transferState),
                // Binary operation in branch (e.g. x > y++)
                IBinaryOperation binary => HandleBinary(analysisContext, state, binary, cancellationToken, out transferState),
                // Is pattern in declaration (e.g. x is var y)
                IIsPatternOperation isPattern when
                    isPattern.Pattern is IDeclarationPatternOperation declaration
                    => HandleIsPatternDeclaration(analysisContext, state, isPattern, declaration, cancellationToken, out transferState),
                // TODO: Add handlers for other operation types if needed
                _ => state
            };
        }

        private static ProgramState GetAbstractValue(
            VariableFlowAnalysisContext analysisContext,
            ProgramState state,
            IOperation value,
            ITypeSymbol? targetType,
            CancellationToken cancellationToken,
            out IAbstractValue abstractValue,
            out VariableFlowTransferState transferState)
        {
            transferState = VariableFlowTransferState.Empty;
            // Source (Right-hand side, e.g., 'new Foo()', 'y', or 'y.Prop')
            switch (value.IgnoreCasts())
            {
                // Assignment to new value
                case IObjectCreationOperation: //x = new MyClass();
                case IArrayCreationOperation: //x = new int[10];
                case IDelegateCreationOperation: //x = Func;
                case ILiteralOperation: //x = 1;
                case IDefaultValueOperation: //x = default;
                case ICollectionExpressionOperation: //x = [1,2,3];
                case IOperation { Syntax: StackAllocArrayCreationExpressionSyntax }: //x = stackalloc new int[10];
                case IBinaryOperation: //x = a + b;
                case IUnaryOperation: //x = -x;
                case IOperation arrayOperation when
                    arrayOperation.FindChilds<IArrayElementReferenceOperation>().Any() || //x = arr[0]; x = arr[0].X;
                    arrayOperation.FindChilds<IImplicitIndexerReferenceOperation>().Any(): //x = char[0]; 
                case ICaughtExceptionOperation: // catch(Exception ex)
                case IIsPatternOperation: //x = x is {Prop: 10}
                case IIsTypeOperation: //x = obj is bool;
                case ITypeOfOperation: //x = typeof(int);
                case ISizeOfOperation: //x = sizeof(int);
                {
                    var creation = value.IgnoreCasts();
                    var creationType = value.Type; //Type with casts!
                    if (creationType == null)
                    {
                        // Deduce type from target for '= null'
                        if (creation.Syntax is LiteralExpressionSyntax literal && literal.Token.IsKind(SyntaxKind.NullKeyword))
                            creationType = targetType;
                        if (creationType == null)
                            throw new Exception("Unknown type of the creation operation");
                    }
                    abstractValue = ProgramStateExtensions.AllocateDefaultValueForType(ref state, creationType, creation);
                    return state;
                }
                case ITupleOperation { Type: INamedTypeSymbol { IsValueType: true } tupleType } tuple:
                {
                    var currentTransferState = transferState;
                    // Evaluate source values
                    var sourceTupleValues = tuple.Elements.Select((tupleElement, index) =>
                    {
                        var tupleElementType = tupleType.TupleElements[index];
                        state = GetAbstractValue(analysisContext, state, tupleElement, tupleElement.Type, cancellationToken,
                            out var tupleElementValue,
                            out var nestedTransferState);
                        currentTransferState = VariableFlowTransferState.Merge(currentTransferState, nestedTransferState);
                        return (tupleElement, tupleElementType, tupleElementValue);
                    });
                    abstractValue = new ValueTypeValue(sourceTupleValues.ToImmutableDictionary(
                            x => new AccessSymbol(x.tupleElementType, x.tupleElement),
                            y => y.tupleElementValue));
                    transferState = VariableFlowTransferState.Merge(transferState, currentTransferState);
                    return state;
                }
                // Multiple inline chained assignments: x = y = 1;
                case IAssignmentOperation nestedAssignment:
                {
                    state = TransferOperation(analysisContext, state, nestedAssignment, cancellationToken, out var nestedTransferState);
                    transferState = VariableFlowTransferState.Merge(transferState, nestedTransferState);
                    value = nestedAssignment.Target;
                    goto default; //Proceed with assignment
                }
                // Assignment to the result of an invocation: x = Func(out var y)
                case IInvocationOperation invocation:
                {
                    state = HandleInvocation(analysisContext, state, invocation, cancellationToken, out var nestedTransferState);
                    transferState = VariableFlowTransferState.Merge(transferState, nestedTransferState);
                    goto default; //Proceed with assignment
                }
                // Postfix or Prefix increment/decrement: x++
                case IIncrementOrDecrementOperation incrementOrDecrement:
                {
                    state = HandleIncrementOrDecrement(analysisContext, state, incrementOrDecrement, cancellationToken, out var nestedTransferState);
                    transferState = VariableFlowTransferState.Merge(transferState, nestedTransferState);
                    value = incrementOrDecrement.Target;
                    goto default;
                }
                case IAnonymousObjectCreationOperation anonymous: // x = new { Prop = 1 };
                {
                    if (anonymous.Type == null)
                        throw new Exception("Unknown anonymous type");
                    abstractValue = ProgramStateExtensions.AllocateDefaultValueForType(ref state, anonymous.Type, anonymous);
                    var currentTransferState = transferState;
                    // Evaluate property values
                    foreach (var initializer in anonymous.Initializers)
                    {
                        if (initializer is not ISimpleAssignmentOperation assignment ||
                           assignment.Target is not IPropertyReferenceOperation anonymousProperty)
                        {
                            throw new Exception("Unexpected anonymous property assignment");
                        }
                        state = GetAbstractValue(analysisContext, state, assignment.Value, anonymousProperty.Type, cancellationToken,
                            out var anonymousPropertyValue,
                            out var nestedTransferState);
                        currentTransferState = VariableFlowTransferState.Merge(currentTransferState, nestedTransferState);
                        abstractValue = ProgramStateExtensions.WriteNested(ref state, abstractValue, new AccessSymbol(anonymousProperty.Property, anonymousProperty), anonymousPropertyValue);
                    }
                    return state;
                }
                // Path-To-Path assignment: y = x or y = x.Prop;
                default:
                {
                    var sourcePath = BuildAccessPath(value);
                    abstractValue = ProgramStateExtensions.EvaluatePath(ref state, sourcePath);
                    return state;
                }
            }
        }

        private static ProgramState HandleSimpleAssignment(
            VariableFlowAnalysisContext analysisContext,
            ProgramState state,
            ISimpleAssignmentOperation assign,
            CancellationToken cancellationToken,
            out VariableFlowTransferState transferState)
        {
            transferState = VariableFlowTransferState.Empty;

            // Ignore unsupported assignments
            if (IsUnsupportedAssignmentTarget(assign))
            {
                return TransferOperation(analysisContext, state, assign.Value, cancellationToken, out transferState);
            }

            // Target (Left-hand side, e.g., 'x' or 'x.Prop')
            var targetPath = BuildAccessPath(assign.Target);

            // Get right side value
            state = GetAbstractValue(analysisContext, state, assign.Value, assign.Target.Type, cancellationToken,
                out var sourceValue,
                out var nestedTransferState);
            transferState = VariableFlowTransferState.Merge(transferState, nestedTransferState);
            transferState = transferState.WithPathWritten(targetPath);
            return state.Write(targetPath, sourceValue);
        }
        private static ProgramState HandleDeconstructAssignment(
            VariableFlowAnalysisContext analysisContext,
            ProgramState state,
            IDeconstructionAssignmentOperation deconstruct,
            CancellationToken cancellationToken,
            out VariableFlowTransferState transferState)
        {
            if (deconstruct.Syntax is not AssignmentExpressionSyntax assignmentExpression)
                throw new Exception("Unknown deconstruct assignment");
            var target = deconstruct.Target.IgnoreCasts();
            if (target is IDeclarationExpressionOperation declaration)
                target = declaration.Expression.IgnoreCasts();
            if (target is not ITupleOperation { Type: INamedTypeSymbol tupleTargetType } tupleTarget)
                throw new Exception("Unknown deconstruct assignment target");
            var deconstructInfo = analysisContext.SemanticModel.GetDeconstructionInfo(assignmentExpression);
            // Deconstruct via direct tuple access
            if (deconstructInfo.Method == null)
            {
                if (deconstruct.Value.IgnoreCasts() is not { Type: INamedTypeSymbol tupleSourceType } tupleSource)
                    throw new Exception("Unknown tuple assignment values");
                if (tupleTarget.Elements.Length != tupleSourceType.TupleElements.Length)
                    throw new Exception("Tuple length mismatch");

                // Pre-Evaluate all current source tuple values
                state = GetAbstractValue(analysisContext, state, tupleSource, tupleSourceType, cancellationToken,
                    out var abstractSourceTupleValue,
                    out transferState);
                if (abstractSourceTupleValue is not ValueTypeValue sourceTupleValue || sourceTupleValue.Fields.Count != tupleTarget.Elements.Length)
                    throw new Exception("Unexpected abstract tuple value");

                var targetPaths = new List<AccessPath>();
                // Assign each value
                for (int i = 0; i < tupleTarget.Elements.Length; i++)
                {
                    // Write values to the target tuple
                    var targetPath = BuildAccessPath(tupleTarget.Elements[i]);
                    var sourceValue = sourceTupleValue.Fields[new AccessSymbol(tupleSourceType.TupleElements[i])];
                    targetPaths.Add(targetPath);
                    state = state.Write(targetPath, sourceValue);
                }
                transferState = transferState.WithPathsWritten(targetPaths);
                return state;
            }
            // Deconstruct via "Deconstruct"-Method
            else
            {
                var targetPaths = new List<AccessPath>();
                //Write default each value
                for (int i = 0; i < tupleTarget.Elements.Length; i++)
                {
                    // Write values to the target tuple
                    var targetPath = BuildAccessPath(tupleTarget.Elements[i]);
                    targetPaths.Add(targetPath);
                    state = state.AllocateOrWriteDefault(targetPath, tupleTargetType.TupleElements[i].Type, null);
                }
                transferState = VariableFlowTransferState.Empty.WithPathsWritten(targetPaths);
                return state;
            }
        }
        private static ProgramState HandleCompoundAssignment(
            VariableFlowAnalysisContext analysisContext,
            ProgramState state,
            ICompoundAssignmentOperation compound,
            CancellationToken cancellationToken,
            out VariableFlowTransferState transferState)
        {
            // Ignore unsupported assignments
            if (IsUnsupportedAssignmentTarget(compound))
            {
                return TransferOperation(analysisContext, state, compound.Value, cancellationToken, out transferState);
            }

            // Target (Left-hand side, e.g., 'x' or 'x.Prop')
            var targetPath = BuildAccessPath(compound.Target);

            // Can not deduce value since, compound assignments are also overloadable since C# 14 -> invalidate
            state = TransferOperation(analysisContext, state, compound.Value, cancellationToken, out transferState);
            transferState = transferState.WithPathWritten(targetPath);
            return state.InvalidateNested(targetPath, keepUntilFirstRevType: false);
        }
        private static ProgramState HandleCoalesceAssignment(
            VariableFlowAnalysisContext analysisContext,
            ProgramState state,
            IAssignmentOperation coalesce,
            CancellationToken cancellationToken,
            out VariableFlowTransferState transferState)
        {
            transferState = VariableFlowTransferState.Empty;

            if (coalesce.Target is not IFlowCaptureReferenceOperation flowCaptureRef)
                throw new Exception("Unsupported coalesce assignment");

            // Target (Left-hand side, unwrap flow captures until we get the actual local value)
            IOperation? current = flowCaptureRef;
            AccessPath targetPath;
            IAbstractValue targetValue;
            do
            {
                cancellationToken.ThrowIfCancellationRequested();
                var flowCapturePath = BuildAccessPath(current);
                var flowCaptureValue = ProgramStateExtensions.EvaluatePath(ref state, flowCapturePath);
                var flowCaptureValueOperation = ProgramStateExtensions.GetPossibleValues(state, flowCaptureValue)
                    .ExactlyOneOrDefault();
                if (flowCaptureValueOperation == null)
                    throw new Exception("Failed to resolve assignment target");
                if (OperationEqualityComparer.Default.Equals(current, flowCaptureValueOperation))
                    throw new Exception("Failed to unwrap");
                targetPath = BuildAccessPath(flowCaptureValueOperation);
                targetValue = ProgramStateExtensions.EvaluatePath(ref state, targetPath);
                current = ProgramStateExtensions.GetPossibleValues(state, targetValue)
                    .ExactlyOneOrDefault();
            }
            while (current is IFlowCaptureReferenceOperation);

            // Get right side value
            state = GetAbstractValue(analysisContext, state, coalesce.Value, coalesce.Value.Type, cancellationToken,
                out var sourceValue,
                out var nestedTransferState);
            transferState = VariableFlowTransferState.Merge(transferState, nestedTransferState);
            transferState = transferState.WithPathWritten(targetPath);

            // Merge current with right side value and write to target
            return state.Write(targetPath, sourceValue.Merge(targetValue));
        }
        private static ProgramState HandleInvocation(
            VariableFlowAnalysisContext analysisContext,
            ProgramState state,
            IInvocationOperation invocation,
            CancellationToken cancellationToken,
            out VariableFlowTransferState transferState)
        {
            var outParams = invocation.Arguments.Where(x => x.Parameter?.RefKind is RefKind.Out or RefKind.Ref)
                .ToArray();
            var argumentPathsWritten = new Dictionary<IArgumentOperation, IEnumerable<AccessPath>>();

            transferState = VariableFlowTransferState.Empty;
            // Check parameters for inline assignments
            foreach (var argument in invocation.Arguments.Except(outParams))
            {
                state = TransferOperation(analysisContext, state, argument.Value, cancellationToken, out var nestedTransferState);
                argumentPathsWritten.Add(argument, nestedTransferState.PathsWritten);
                // Save each state so we can later access the state at with the arguments got passed to the method
                transferState = transferState.WithNestedState(argument, state);
                transferState = VariableFlowTransferState.Merge(transferState, nestedTransferState);
            }

            // Traverse into local function, because the might have capture clause
            state = TraverseLocalFunction(analysisContext, state, invocation, transferState, cancellationToken);

            // Invalidated passed arguments
            foreach (var argument in invocation.Arguments.Except(outParams).Where(x => !x.IsConstLikeArgument()))
            {
                state = InvalidateAccessPath(state, argument, argumentPathsWritten[argument]);
            }

            // Assign out/ref params
            foreach (var outParam in outParams)
            {
                if (outParam.Parameter == null)
                    throw new Exception("Unknown out parameter");
                var sourcePath = AccessPath.FromRoot(outParam.Parameter, outParam.Value);
                var targetPath = BuildAccessPath(outParam.Value);
                state = state.Assign(targetPath, sourcePath);
            }

            // Invalidate nested fields
            if (invocation.Instance != null && !invocation.IsConstLikeMethod())
            {
                var instancePath = BuildAccessPath(invocation.Instance);
                state = state.InvalidateNested(instancePath);
            }

            return state;

            static ProgramState TraverseLocalFunction(VariableFlowAnalysisContext analysisContext, ProgramState state, IInvocationOperation invocation, VariableFlowTransferState transferState, CancellationToken cancellationToken)
            {
                if (invocation.TargetMethod.IsStatic)
                    return state;
                if (invocation.TargetMethod.MethodKind is not (MethodKind.LocalFunction or MethodKind.LambdaMethod or MethodKind.DelegateInvoke))
                    return state;
                // Get CFG for the target method
                var localCfg = analysisContext.CFG.GetLocalFunctionCfg(invocation.TargetMethod, cancellationToken);
                if (localCfg == null)
                    return state;

                // Add to callstack
                if (analysisContext.CallStack.Count > analysisContext.MaxCallStackDepth || !analysisContext.CallStack.Add(invocation.TargetMethod))
                    return state;
                try
                {
                    var flowAnalysis = RunAnalysisInternal(new VariableFlowAnalysisContext()
                    {
                        CFG = localCfg,
                        SemanticModel = analysisContext.SemanticModel,
                        CallStack = analysisContext.CallStack,
                        MaxCallStackDepth = analysisContext.MaxCallStackDepth,
                        EmptyState = GetLocalFunctionState(state, invocation, transferState)
                    }, cancellationToken);
                    if (flowAnalysis == null)
                        return state;

                    var combinedExitState = ProgramState.Empty;
                    foreach (var exitState in flowAnalysis.ExitStates)
                    {
                        combinedExitState = ProgramState.Merge(combinedExitState, exitState);
                    }
                    return combinedExitState;
                }
                finally
                {
                    analysisContext.CallStack.Remove(invocation.TargetMethod);
                }
            }
            static ProgramState GetLocalFunctionState(
                ProgramState state,
                IInvocationOperation invocation,
                VariableFlowTransferState transferState)
            {
                var knownArguments = new Dictionary<IParameterSymbol, ParameterValue>(SymbolEqualityComparer.Default);
                foreach (var arg in invocation.Arguments)
                {
                    if (arg.Parameter != null)
                    {
                        // Add the the caller arguments
                        if (!transferState.NestedOperationStates.TryGetValue(arg, out var nestedState))
                            continue;
                        var accessPath = TryBuildAccessPath(arg.Value, out _);
                        if (accessPath == null)
                            continue;
                        var abstractValue = ProgramStateExtensions.EvaluatePath(ref nestedState, accessPath.Value);
                        var value = ProgramStateExtensions.GetPossibleValues(state, abstractValue)
                            .ExactlyOneOrDefault();
                        if (value == null)
                            continue;
                        knownArguments[arg.Parameter] = new ParameterValue(value);
                        continue;
                    }
                }
                return InjectKnownArguments(state, knownArguments);
            }
            static ProgramState InvalidateAccessPath(ProgramState state, IArgumentOperation argument, IEnumerable<AccessPath> accessPaths)
            {
                bool any = false;
                foreach (var path in accessPaths)
                {
                    state = state.InvalidateNested(path, keepUntilFirstRevType: true);
                    any = true;
                }
                if (any)
                    return state;
                var accessPath = TryBuildAccessPath(argument.Value, out _);
                if (accessPath == null)
                    return state;
                state = state.InvalidateNested(accessPath.Value, keepUntilFirstRevType: true);
                return state;
            }
        }
        private static ProgramState HandleFlowCapture(
            VariableFlowAnalysisContext analysisContext,
            ProgramState state,
            IFlowCaptureOperation flowCapture,
            CancellationToken cancellationToken,
            out VariableFlowTransferState transferState)
        {
            transferState = VariableFlowTransferState.Empty;
            var flowCaptureRoot = new AccessPathRoot(new AccessSymbol(flowCapture.Id, flowCapture));
            if (flowCapture.Value.Type == null)
            {
                //Skip null captures
                if (flowCapture.Value.Syntax is LiteralExpressionSyntax literal && literal.Token.IsKind(SyntaxKind.NullKeyword))
                    return state;
                throw new Exception("Unknown type of the creation operation");
            }
            transferState = transferState.WithPathWritten(AccessPath.FromRoot(flowCaptureRoot));
            return state.Allocate(flowCaptureRoot, flowCapture.Value.Type, flowCapture.Value);
        }
        private static ProgramState HandleIncrementOrDecrement(
            VariableFlowAnalysisContext analysisContext,
            ProgramState state,
            IIncrementOrDecrementOperation incrementOrDecrement,
            CancellationToken cancellationToken,
            out VariableFlowTransferState transferState)
        {
            transferState = VariableFlowTransferState.Empty;
            var targetPath = BuildAccessPath(incrementOrDecrement.Target);
            if (incrementOrDecrement.Type == null)
                throw new Exception("Unknown type of the increment or decrement operation");

            var value = ProgramStateExtensions.AllocateDefaultValueForType(ref state, incrementOrDecrement.Type, incrementOrDecrement);
            transferState = transferState.WithPathWritten(targetPath);
            return state.Write(targetPath, value);
        }
        private static ProgramState HandleBinary(
            VariableFlowAnalysisContext analysisContext,
            ProgramState state,
            IBinaryOperation binary,
            CancellationToken cancellationToken,
            out VariableFlowTransferState transferState)
        {
            // Left-side is evaluated first!
            var leftSideState = TransferOperation(analysisContext, state, binary.LeftOperand, cancellationToken,
                out var leftSideTransferState);
            var rightState = TransferOperation(analysisContext, leftSideState, binary.RightOperand, cancellationToken,
                out var rightSideTransferState);

            transferState = VariableFlowTransferState.Merge(leftSideTransferState, rightSideTransferState);
            return rightState;
        }
        private static ProgramState HandleIsPatternDeclaration(
            VariableFlowAnalysisContext analysisContext,
            ProgramState state,
            IIsPatternOperation isPattern,
            IDeclarationPatternOperation declaration,
            CancellationToken cancellationToken,
            out VariableFlowTransferState transferState)
        {
            // Copy/Alias declaration as the is-pattern value
            var sourcePath = BuildAccessPath(isPattern.Value);
            var targetPath = BuildAccessPath(declaration);

            transferState = VariableFlowTransferState.Empty.WithPathWritten(targetPath);

            var sourceVal = ProgramStateExtensions.EvaluatePath(ref state, sourcePath);
            // Check types
            // In case of type checking otherwise value merges of ref- and value-type might throw
            switch (sourceVal)
            {
                case ValueTypeValue:
                {
                    if (ProgramStateExtensions.IsValueType(declaration.NarrowedType))
                    {
                        var copiedVal = sourceVal.Copy();
                        return state.Write(targetPath, copiedVal);
                    }
                    else
                    {
                        return state.AllocateOrWriteDefault(targetPath, declaration.NarrowedType, declaration);
                    }
                }
                case ReferenceTypeValue:
                {
                    if (!ProgramStateExtensions.IsValueType(declaration.NarrowedType))
                    {
                        var copiedVal = sourceVal.Copy();
                        return state.Write(targetPath, copiedVal);
                    }
                    else
                    {
                        return state.AllocateOrWriteDefault(targetPath, declaration.NarrowedType, declaration);
                    }
                }
                default:
                {
                    return state.AllocateOrWriteDefault(targetPath, declaration.NarrowedType, declaration);
                }
            }
        }





        /// <summary>
        /// Converts a Roslyn IOperation (like x.Prop1.Prop2) into your AccessPath abstraction.
        /// </summary>
        internal static AccessPath BuildAccessPath(IOperation operation)
        {
            var accessPath = TryBuildAccessPath(operation, out var current);
            if (accessPath == null)
                throw new Exception($"Failed to resolve access path for '{current?.IgnoreCasts().GetType()}'");
            return accessPath.Value;
        }
        internal static AccessPath? TryBuildAccessPath(IOperation operation,
            out IOperation? current)
        {
            // Unroll member reference chains from Roslyn's syntax tree or operation tree
            List<AccessSymbol> members = new();
            current = operation;
            while (true)
            {
                switch (current?.IgnoreCasts())
                {
                    case IMemberReferenceOperation memberRef:
                    {
                        members.Insert(0, new AccessSymbol(memberRef.Member, current));
                        if (memberRef.Member.IsStatic)
                            return AccessPath.FromRoot(AccessPathRoot.Static(memberRef.Member.ContainingType)).AppendRange(members);
                        current = memberRef.Instance;
                        break;
                    }
                    case IInvocationOperation invocation:
                    {
                        members.Insert(0, new AccessSymbol(invocation.TargetMethod, current));
                        //Static method
                        if (invocation.Instance == null)
                            return AccessPath.FromRoot(AccessPathRoot.Static(invocation.TargetMethod.ContainingType)).AppendRange(members);
                        current = invocation.Instance;
                        break;
                    }
                    case IFlowCaptureReferenceOperation flowCapture:
                    {
                        return AccessPath.FromRoot(new AccessPathRoot(new AccessSymbol(flowCapture.Id, current))).AppendRange(members);
                    }
                    case IAwaitOperation awaitOperation:
                    {
                        current = awaitOperation.Operation;
                        //Fake 'x = await Task' as sync 'x = Task.Result'
                        if (current.Type?.GetGenericParameter(0) is not null)
                        {
                            var resultParam = current.Type.GetMembers().First(x => x.Name == "Result");
                            members.Insert(0, new AccessSymbol(resultParam, awaitOperation));
                        }
                        break;
                    }
                    case ILocalReferenceOperation localRef:
                    {
                        return AccessPath.FromRoot(localRef.Local).AppendRange(members);
                    }
                    case IInstanceReferenceOperation { ReferenceKind: InstanceReferenceKind.ContainingTypeInstance } instanceRef:
                    {
                        return AccessPath.FromRoot(AccessPathRoot.This).AppendRange(members);
                    }
                    case IParameterReferenceOperation paramRef:
                    {
                        return AccessPath.FromRoot(paramRef.Parameter).AppendRange(members);
                    }
                    case IDeclarationExpressionOperation decl:
                    {
                        current = decl.Expression;
                        break;
                    }
                    case IDeclarationPatternOperation { DeclaredSymbol: not null } decl:
                    {
                        return AccessPath.FromRoot(decl.DeclaredSymbol, decl).AppendRange(members);
                    }
                    // Caller argument passed to the current method -> unwrap to local parameter
                    case IArgumentOperation { Parameter: not null } argument:
                    {
                        return AccessPath.FromRoot(argument.Parameter, argument).AppendRange(members);
                    }
                    default:
                    {
                        return null;
                    }
                }
            }
        }

        private static bool IsUnsupportedAssignmentTarget(IAssignmentOperation assign)
        {
            // Ignore array index assignments as we can not track them
            if (assign.Target.FindChilds<IArrayElementReferenceOperation>().Any() ||
                assign.Target.FindChilds<IImplicitIndexerReferenceOperation>().Any())
            {
                return true;
            }
            return false;
        }

        private static ProgramState InjectKnownArguments(ProgramState state, IReadOnlyDictionary<IParameterSymbol, ParameterValue> knownArguments)
        {
            foreach (var knownArgument in knownArguments)
            {
                var path = AccessPath.FromRoot(new AccessPathRoot(new AccessSymbol(knownArgument.Key)));
                if (knownArgument.Value.Parameter.Type == null)
                    throw new Exception("Unknown outer parameter type");
                state = state.AllocateOrWriteDefault(path, knownArgument.Value.Parameter.Type, knownArgument.Value.Parameter);
            }
            return state;
        }
        #endregion
    }
}
