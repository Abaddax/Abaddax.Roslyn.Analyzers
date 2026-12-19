using Abaddax.Roslyn.Analyzers.Framework.Analysis.VariableFlow;
using Abaddax.Roslyn.Analyzers.Framework.Analysis.VariableFlow.Models;
using Abaddax.Roslyn.Analyzers.Framework.Extensions;
using Abaddax.Roslyn.Analyzers.Framework.Tests.Common;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.Operations;
using NUnit.Framework;
using System.Diagnostics.CodeAnalysis;

namespace Abaddax.Roslyn.Analyzers.Framework.Tests.Analysis
{
    public sealed class VariableFlowAnalysisTest : HelperTestBase
    {
        private IOperation Process([StringSyntax(StringSyntaxHelper.CSharpTest)] string source,
            out SemanticModel semanticModel,
            out SyntaxNode methodDecl)
        {
            return ProcessMultiple(source,
                out semanticModel,
                out methodDecl)[0];
        }
        private IOperation[] ProcessMultiple([StringSyntax(StringSyntaxHelper.CSharpTest)] string source,
            out SemanticModel semanticModel,
            out SyntaxNode methodDecl)
        {
            var syntaxNodes = ParseMultiple(source, out semanticModel);

            var operations = new List<IOperation>();
            foreach (var syntaxNode in syntaxNodes)
            {
                var operation = semanticModel.GetOperation(syntaxNode);
                Assert.That(operation, Is.Not.Null);
                operations.Add(operation);
            }

            var methodDeclaration = (SyntaxNode?)syntaxNodes[0].GetContainingLambdaDefinitionBlock() ?? syntaxNodes[0].GetContainingMethodDeclarationBlock();
            Assert.That(methodDeclaration, Is.Not.Null);
            methodDecl = methodDeclaration;

            return operations.ToArray();
        }

        [Test]
        [Category(nameof(VariableFlowAnalysis.RunAnalysis))]
        [Category("Simple")]
        public void ShouldProcessSimpleValueTypeAssignment()
        {
            var operation = Process("""
                using System;

                public class Test
                {
                    void Func()
                    {
                        var x = 1;
                        [|x|].ToString();
                    }
                }
                """,
                out var semanticModel,
                out var methodBody);

            var flowAnalysis = VariableFlowAnalysis.RunAnalysis(
                methodBody,
                semanticModel,
                null,
                default);
            Assert.That(flowAnalysis, Is.Not.Null);

            var state = flowAnalysis.TryGetState(operation);
            Assert.That(state, Is.Not.Null);

            var path = VariableFlowAnalysis.BuildAccessPath(operation);
            Assert.That(path.ToString(), Is.EqualTo("x").IgnoreWhiteSpace);
            var value = state.Environment[path.Root] as ValueTypeValue;
            Assert.That(value, Is.Not.Null);
            Assert.That(value.Fields, Is.Empty);
            Assert.That(
                value.PossibleValues.Select(x => x.Operation?.Syntax.ToFullString()),
                Is.EquivalentTo(["1"]).IgnoreWhiteSpace);
        }
        [Test]
        [Category(nameof(VariableFlowAnalysis.RunAnalysis))]
        [Category("Simple")]
        public void ShouldProcessSimpleReferenceTypeAssignment()
        {
            var operation = Process("""
                using System;

                public class Test
                {
                    void Func()
                    {
                        var x = new Test();
                        [|x|].ToString();
                    }
                }
                """,
                out var semanticModel,
                out var methodBody);

            var flowAnalysis = VariableFlowAnalysis.RunAnalysis(
                methodBody,
                semanticModel,
                null,
                default);
            Assert.That(flowAnalysis, Is.Not.Null);

            var state = flowAnalysis.TryGetState(operation);
            Assert.That(state, Is.Not.Null);

            var path = VariableFlowAnalysis.BuildAccessPath(operation);
            Assert.That(path.ToString(), Is.EqualTo("x").IgnoreWhiteSpace);
            var value = state.Environment[path.Root] as ReferenceTypeValue;
            Assert.That(value, Is.Not.Null);
            Assert.That(value.Nodes.IsEmpty, Is.False);
            Assert.That(
                value.Nodes.Select(x => state.HeapStore[x].PossibleValue.Operation?.Syntax.ToFullString()),
                Is.EquivalentTo(["new Test()"]).IgnoreWhiteSpace);
        }
        [Test]
        [Category(nameof(VariableFlowAnalysis.RunAnalysis))]
        [Category("Simple")]
        public void ShouldProcessSimpleValueTypeReassignment()
        {
            var operation = Process("""
                using System;

                public class Test
                {
                    void Func()
                    {
                        var x = 1;
                        x = 2;
                        [|x|].ToString();
                    }
                }
                """,
                out var semanticModel,
                out var methodBody);

            var flowAnalysis = VariableFlowAnalysis.RunAnalysis(
                methodBody,
                semanticModel,
                null,
                default);
            Assert.That(flowAnalysis, Is.Not.Null);

            var state = flowAnalysis.TryGetState(operation);
            Assert.That(state, Is.Not.Null);

            var path = VariableFlowAnalysis.BuildAccessPath(operation);
            Assert.That(path.ToString(), Is.EqualTo("x").IgnoreWhiteSpace);
            var value = state.Environment[path.Root] as ValueTypeValue;
            Assert.That(value, Is.Not.Null);
            Assert.That(value.Fields, Is.Empty);
            Assert.That(
                value.PossibleValues.Select(x => x.Operation?.Syntax.ToFullString()),
                Is.EquivalentTo(["2"]).IgnoreWhiteSpace);
        }
        [Test]
        [Category(nameof(VariableFlowAnalysis.RunAnalysis))]
        [Category("Simple")]
        public void ShouldProcessSimpleReferenceTypeReassignment()
        {
            var operation = Process("""
                using System;
                public class Derived : Test;
                public class Test
                {
                    void Func()
                    {
                        var x = new Test();
                        x = new Derived();
                        [|x|].ToString();
                    }
                }
                """,
                out var semanticModel,
                out var methodBody);

            var flowAnalysis = VariableFlowAnalysis.RunAnalysis(
                methodBody,
                semanticModel,
                null,
                default);
            Assert.That(flowAnalysis, Is.Not.Null);

            var state = flowAnalysis.TryGetState(operation);
            Assert.That(state, Is.Not.Null);

            var path = VariableFlowAnalysis.BuildAccessPath(operation);
            Assert.That(path.ToString(), Is.EqualTo("x").IgnoreWhiteSpace);
            var value = state.Environment[path.Root] as ReferenceTypeValue;
            Assert.That(value, Is.Not.Null);
            Assert.That(value.Nodes.IsEmpty, Is.False);
            Assert.That(
                value.Nodes.Select(x => state.HeapStore[x].PossibleValue.Operation?.Syntax.ToFullString()),
                Is.EquivalentTo(["new Derived()"]).IgnoreWhiteSpace);
        }
        [Test]
        [Category(nameof(VariableFlowAnalysis.RunAnalysis))]
        [Category("Simple")]
        public void ShouldProcessSimpleValueTypeCopy()
        {
            var operation = Process("""
                using System;

                public class Test
                {
                    void Func()
                    {
                        var x = 1;
                        var y = x;
                        [|y|].ToString();
                    }
                }
                """,
                out var semanticModel,
                out var methodBody);

            var flowAnalysis = VariableFlowAnalysis.RunAnalysis(
                methodBody,
                semanticModel,
                null,
                default);
            Assert.That(flowAnalysis, Is.Not.Null);

            var state = flowAnalysis.TryGetState(operation);
            Assert.That(state, Is.Not.Null);

            var path = VariableFlowAnalysis.BuildAccessPath(operation);
            Assert.That(path.ToString(), Is.EqualTo("y").IgnoreWhiteSpace);
            var value = state.Environment[path.Root] as ValueTypeValue;
            Assert.That(value, Is.Not.Null);
            Assert.That(value.Fields, Is.Empty);
            Assert.That(
                value.PossibleValues.Select(x => x.Operation?.Syntax.ToFullString()),
                Is.EquivalentTo(["1"]).IgnoreWhiteSpace);
        }
        [Test]
        [Category(nameof(VariableFlowAnalysis.RunAnalysis))]
        [Category("Simple")]
        public void ShouldProcessSimpleReferenceTypeCopy()
        {
            var operation = Process("""
                using System;
                public class Test
                {
                    void Func()
                    {
                        var x = new Test();
                        var y = x;
                        [|y|].ToString();
                    }
                }
                """,
                out var semanticModel,
                out var methodBody);

            var flowAnalysis = VariableFlowAnalysis.RunAnalysis(
                methodBody,
                semanticModel,
                null,
                default);
            Assert.That(flowAnalysis, Is.Not.Null);

            var state = flowAnalysis.TryGetState(operation);
            Assert.That(state, Is.Not.Null);

            var path = VariableFlowAnalysis.BuildAccessPath(operation);
            Assert.That(path.ToString(), Is.EqualTo("y").IgnoreWhiteSpace);
            var value = state.Environment[path.Root] as ReferenceTypeValue;
            Assert.That(value, Is.Not.Null);
            Assert.That(value.Nodes.IsEmpty, Is.False);
            Assert.That(
                value.Nodes.Select(x => state.HeapStore[x].PossibleValue.Operation?.Syntax.ToFullString()),
                Is.EquivalentTo(["new Test()"]).IgnoreWhiteSpace);
        }
        [Test]
        [Category(nameof(VariableFlowAnalysis.RunAnalysis))]
        [Category("Simple")]
        public void ShouldProcessSimpleNullableValueTypeNullAssignment()
        {
            var operation = Process("""
                using System;

                public class Test
                {
                    void Func()
                    {
                        int? x = null;
                        [|x|].ToString();
                    }
                }
                """,
                out var semanticModel,
                out var methodBody);

            var flowAnalysis = VariableFlowAnalysis.RunAnalysis(
                methodBody,
                semanticModel,
                null,
                default);
            Assert.That(flowAnalysis, Is.Not.Null);

            var state = flowAnalysis.TryGetState(operation);
            Assert.That(state, Is.Not.Null);

            var path = VariableFlowAnalysis.BuildAccessPath(operation);
            Assert.That(path.ToString(), Is.EqualTo("x").IgnoreWhiteSpace);
            var value = state.Environment[path.Root] as ValueTypeValue;
            Assert.That(value, Is.Not.Null);
            Assert.That(value.Fields, Is.Empty);
            Assert.That(
                value.PossibleValues.Select(x => x.Operation?.Syntax.ToFullString()),
                Is.EquivalentTo(["null"]).IgnoreWhiteSpace);
        }
        [Test]
        [Category(nameof(VariableFlowAnalysis.RunAnalysis))]
        [Category("Simple")]
        public void ShouldProcessSimpleReferenceTypeNullAssignment()
        {
            var operation = Process("""
                using System;

                public class Test
                {
                    void Func()
                    {
                        Test x = null;
                        [|x|].ToString();
                    }
                }
                """,
                out var semanticModel,
                out var methodBody);

            var flowAnalysis = VariableFlowAnalysis.RunAnalysis(
                methodBody,
                semanticModel,
                null,
                default);
            Assert.That(flowAnalysis, Is.Not.Null);

            var state = flowAnalysis.TryGetState(operation);
            Assert.That(state, Is.Not.Null);

            var path = VariableFlowAnalysis.BuildAccessPath(operation);
            Assert.That(path.ToString(), Is.EqualTo("x").IgnoreWhiteSpace);
            var value = state.Environment[path.Root] as ReferenceTypeValue;
            Assert.That(value, Is.Not.Null);
            Assert.That(value.Nodes.IsEmpty, Is.False);
            Assert.That(
                value.Nodes.Select(x => state.HeapStore[x].PossibleValue.Operation?.Syntax.ToFullString()),
                Is.EquivalentTo(["null"]).IgnoreWhiteSpace);
        }
        [Test]
        [Category(nameof(VariableFlowAnalysis.RunAnalysis))]
        [Category("Simple")]
        public void ShouldProcessSimpleValueTypeStaticAssignment()
        {
            var operation = Process("""
                using System;

                public static class Static
                {
                    public static int Value { get; }
                }
                public class Test
                {
                    void Func()
                    {
                        var x = Static.Value;
                        [|x|].ToString();
                    }
                }
                """,
                out var semanticModel,
                out var methodBody);

            var flowAnalysis = VariableFlowAnalysis.RunAnalysis(
                methodBody,
                semanticModel,
                null,
                default);
            Assert.That(flowAnalysis, Is.Not.Null);

            var state = flowAnalysis.TryGetState(operation);
            Assert.That(state, Is.Not.Null);

            var path = VariableFlowAnalysis.BuildAccessPath(operation);
            Assert.That(path.ToString(), Is.EqualTo("x").IgnoreWhiteSpace);
            var value = state.Environment[path.Root] as ValueTypeValue;
            Assert.That(value, Is.Not.Null);
            Assert.That(value.Fields, Is.Empty);
            Assert.That(
                value.PossibleValues.Select(x => x.Operation?.Syntax.ToFullString()),
                Is.EquivalentTo(["Static.Value"]).IgnoreWhiteSpace);
        }
        [Test]
        [Category(nameof(VariableFlowAnalysis.RunAnalysis))]
        [Category("Simple")]
        public void ShouldProcessSimpleReferenceTypeStaticAssignment()
        {
            var operation = Process("""
                using System;

                public static class Static
                {
                    public static Test Value { get; }
                }
                public class Test
                {
                    void Func()
                    {
                        Test x = Static.Value;
                        [|x|].ToString();
                    }
                }
                """,
                out var semanticModel,
                out var methodBody);

            var flowAnalysis = VariableFlowAnalysis.RunAnalysis(
                methodBody,
                semanticModel,
                null,
                default);
            Assert.That(flowAnalysis, Is.Not.Null);

            var state = flowAnalysis.TryGetState(operation);
            Assert.That(state, Is.Not.Null);

            var path = VariableFlowAnalysis.BuildAccessPath(operation);
            Assert.That(path.ToString(), Is.EqualTo("x").IgnoreWhiteSpace);
            var value = state.Environment[path.Root] as ReferenceTypeValue;
            Assert.That(value, Is.Not.Null);
            Assert.That(value.Nodes.IsEmpty, Is.False);
            Assert.That(
                value.Nodes.Select(x => state.HeapStore[x].PossibleValue.Operation?.Syntax.ToFullString()),
                Is.EquivalentTo(["Static.Value"]).IgnoreWhiteSpace);
        }


        [Test]
        [Category(nameof(VariableFlowAnalysis.RunAnalysis))]
        [Category("Nested")]
        public void ShouldProcessNestedValueTypeAssignment()
        {
            var operation = Process("""
                using System;

                public struct Test
                {
                    public int X { get; set; }
                    void Func()
                    {
                        var x = new Test()
                        {
                            X = 1
                        };
                        [|x.X|].ToString();
                    }
                }
                """,
                out var semanticModel,
                out var methodBody);

            var flowAnalysis = VariableFlowAnalysis.RunAnalysis(
                methodBody,
                semanticModel,
                null,
                default);
            Assert.That(flowAnalysis, Is.Not.Null);

            var state = flowAnalysis.TryGetState(operation);
            Assert.That(state, Is.Not.Null);

            var path = VariableFlowAnalysis.BuildAccessPath(operation);
            Assert.That(path.ToString(), Is.EqualTo("x.X").IgnoreWhiteSpace);
            var value = state.Environment[path.Root] as ValueTypeValue;
            Assert.That(value, Is.Not.Null);
            Assert.That(value.Fields, Has.Count.EqualTo(1));
            Assert.That(value.PossibleValues, Is.Empty);

            var fieldValue = value.Fields[path.Members[0]] as ValueTypeValue;
            Assert.That(fieldValue, Is.Not.Null);
            Assert.That(fieldValue.Fields, Is.Empty);
            Assert.That(
                fieldValue.PossibleValues.Select(x => x.Operation?.Syntax.ToFullString()),
                Is.EquivalentTo(["1"]).IgnoreWhiteSpace);
        }
        [Test]
        [Category(nameof(VariableFlowAnalysis.RunAnalysis))]
        [Category("Nested")]
        public void ShouldProcessNestedReferenceTypeAssignment()
        {
            var operation = Process("""
                using System;
                public class Derived : Test;
                public class Test
                {
                    public Test X { get; set; }
                    void Func()
                    {
                        var x = new Test()
                        {
                            X = new Derived()
                        };
                        [|x.X|].ToString();
                    }
                }
                """,
                out var semanticModel,
                out var methodBody);

            var flowAnalysis = VariableFlowAnalysis.RunAnalysis(
                methodBody,
                semanticModel,
                null,
                default);
            Assert.That(flowAnalysis, Is.Not.Null);

            var state = flowAnalysis.TryGetState(operation);
            Assert.That(state, Is.Not.Null);

            var path = VariableFlowAnalysis.BuildAccessPath(operation);
            Assert.That(path.ToString(), Is.EqualTo("x.X").IgnoreWhiteSpace);
            var value = state.Environment[path.Root] as ReferenceTypeValue;
            Assert.That(value, Is.Not.Null);
            Assert.That(value.Nodes.IsEmpty, Is.False);
            Assert.That(value.Nodes, Has.Count.EqualTo(1));

            var node = value.Nodes.First();
            var heapNode = state.HeapStore[node];
            Assert.That(
                heapNode.PossibleValue.Operation?.Syntax.ToFullString(),
                Is.EqualTo("new Test(){ X = new Derived() }").IgnoreWhiteSpace);
            Assert.That(heapNode.Fields, Has.Count.EqualTo(1));

            var fieldValue = heapNode.Fields[path.Members[0]] as ReferenceTypeValue;
            Assert.That(fieldValue, Is.Not.Null);
            Assert.That(fieldValue.Nodes.IsEmpty, Is.False);
            Assert.That(
                fieldValue.Nodes.Select(x => state.HeapStore[x].PossibleValue.Operation?.Syntax.ToFullString()),
                Is.EquivalentTo(["new Derived()"]).IgnoreWhiteSpace);
        }
        [Test]
        [Category(nameof(VariableFlowAnalysis.RunAnalysis))]
        [Category("Nested")]
        public void ShouldProcessNestedAnonymousTypeAssignment()
        {
            var operation = Process("""
                using System;
                public class Derived : Test;
                public class Test
                {
                    public Test X { get; set; }
                    void Func()
                    {
                        var x = new
                        {
                            X = new Derived()
                        };
                        [|x.X|].ToString();
                    }
                }
                """,
                out var semanticModel,
                out var methodBody);

            var flowAnalysis = VariableFlowAnalysis.RunAnalysis(
                methodBody,
                semanticModel,
                null,
                default);
            Assert.That(flowAnalysis, Is.Not.Null);

            var state = flowAnalysis.TryGetState(operation);
            Assert.That(state, Is.Not.Null);

            var path = VariableFlowAnalysis.BuildAccessPath(operation);
            Assert.That(path.ToString(), Is.EqualTo("x.X").IgnoreWhiteSpace);
            var value = state.Environment[path.Root] as ReferenceTypeValue;
            Assert.That(value, Is.Not.Null);
            Assert.That(value.Nodes.IsEmpty, Is.False);
            Assert.That(value.Nodes, Has.Count.EqualTo(1));

            var node = value.Nodes.First();
            var heapNode = state.HeapStore[node];
            Assert.That(
                heapNode.PossibleValue.Operation?.Syntax.ToFullString(),
                Is.EqualTo("new { X = new Derived() }").IgnoreWhiteSpace);
            Assert.That(heapNode.Fields, Has.Count.EqualTo(1));

            var fieldValue = heapNode.Fields[path.Members[0]] as ReferenceTypeValue;
            Assert.That(fieldValue, Is.Not.Null);
            Assert.That(fieldValue.Nodes.IsEmpty, Is.False);
            Assert.That(
                fieldValue.Nodes.Select(x => state.HeapStore[x].PossibleValue.Operation?.Syntax.ToFullString()),
                Is.EquivalentTo(["new Derived()"]).IgnoreWhiteSpace);
        }
        [Test]
        [Category(nameof(VariableFlowAnalysis.RunAnalysis))]
        [Category("Nested")]
        public void ShouldProcessNestedValueTypeReassignment()
        {
            var operation = Process("""
                using System;

                public struct Test
                {
                    public int X { get; set; }
                    void Func()
                    {
                        var x = new Test()
                        {
                            X = 1
                        };
                        x.X = 2;
                        [|x.X|].ToString();
                    }
                }
                """,
                out var semanticModel,
                out var methodBody);

            var flowAnalysis = VariableFlowAnalysis.RunAnalysis(
                methodBody,
                semanticModel,
                null,
                default);
            Assert.That(flowAnalysis, Is.Not.Null);

            var state = flowAnalysis.TryGetState(operation);
            Assert.That(state, Is.Not.Null);

            var path = VariableFlowAnalysis.BuildAccessPath(operation);
            Assert.That(path.ToString(), Is.EqualTo("x.X").IgnoreWhiteSpace);
            var value = state.Environment[path.Root] as ValueTypeValue;
            Assert.That(value, Is.Not.Null);
            Assert.That(value.Fields, Has.Count.EqualTo(1));
            Assert.That(value.PossibleValues, Is.Empty);

            var fieldValue = value.Fields[path.Members[0]] as ValueTypeValue;
            Assert.That(fieldValue, Is.Not.Null);
            Assert.That(fieldValue.Fields, Is.Empty);
            Assert.That(
                fieldValue.PossibleValues.Select(x => x.Operation?.Syntax.ToFullString()),
                Is.EquivalentTo(["2"]).IgnoreWhiteSpace);
        }
        [Test]
        [Category(nameof(VariableFlowAnalysis.RunAnalysis))]
        [Category("Nested")]
        public void ShouldProcessNestedReferenceTypeReassignment()
        {
            var operation = Process("""
                using System;
                public class Derived : Test;
                public class Derived2 : Test;
                public class Test
                {
                    public Test X { get; set; }
                    void Func()
                    {
                        var x = new Test()
                        {
                            X = new Derived()
                        };
                        x.X = new Derived2();
                        [|x.X|].ToString();
                    }
                }
                """,
                out var semanticModel,
                out var methodBody);

            var flowAnalysis = VariableFlowAnalysis.RunAnalysis(
                methodBody,
                semanticModel,
                null,
                default);
            Assert.That(flowAnalysis, Is.Not.Null);

            var state = flowAnalysis.TryGetState(operation);
            Assert.That(state, Is.Not.Null);

            var path = VariableFlowAnalysis.BuildAccessPath(operation);
            Assert.That(path.ToString(), Is.EqualTo("x.X").IgnoreWhiteSpace);
            var value = state.Environment[path.Root] as ReferenceTypeValue;
            Assert.That(value, Is.Not.Null);
            Assert.That(value.Nodes.IsEmpty, Is.False);
            Assert.That(value.Nodes, Has.Count.EqualTo(1));

            var node = value.Nodes.First();
            var heapNode = state.HeapStore[node];
            Assert.That(
                heapNode.PossibleValue.Operation?.Syntax.ToFullString(),
                Is.EqualTo("new Test() { X = new Derived() }").IgnoreWhiteSpace);
            Assert.That(heapNode.Fields, Has.Count.EqualTo(1));

            var fieldValue = heapNode.Fields[path.Members[0]] as ReferenceTypeValue;
            Assert.That(fieldValue, Is.Not.Null);
            Assert.That(fieldValue.Nodes.IsEmpty, Is.False);
            Assert.That(
                fieldValue.Nodes.Select(x => state.HeapStore[x].PossibleValue.Operation?.Syntax.ToFullString()),
                Is.EquivalentTo(["new Derived2()"]).IgnoreWhiteSpace);
        }
        [Test]
        [Category(nameof(VariableFlowAnalysis.RunAnalysis))]
        [Category("Nested")]
        public void ShouldProcessNestedValueTypeCopy()
        {
            var operation = Process("""
                using System;

                public struct Test
                {
                    public int X { get; set; }
                    void Func()
                    {
                        var x = new Test()
                        {
                            X = 1
                        };
                        x.X = 2;
                        var y = new Test();
                        y.X = x.X;
                        x.X = 3;
                        [|y.X|].ToString();
                    }
                }
                """,
                out var semanticModel,
                out var methodBody);

            var flowAnalysis = VariableFlowAnalysis.RunAnalysis(
                methodBody,
                semanticModel,
                null,
                default);
            Assert.That(flowAnalysis, Is.Not.Null);

            var state = flowAnalysis.TryGetState(operation);
            Assert.That(state, Is.Not.Null);

            var path = VariableFlowAnalysis.BuildAccessPath(operation);
            Assert.That(path.ToString(), Is.EqualTo("y.X").IgnoreWhiteSpace);
            var value = state.Environment[path.Root] as ValueTypeValue;
            Assert.That(value, Is.Not.Null);
            Assert.That(value.Fields, Has.Count.EqualTo(1));
            Assert.That(value.PossibleValues, Is.Empty);

            var fieldValue = value.Fields[path.Members[0]] as ValueTypeValue;
            Assert.That(fieldValue, Is.Not.Null);
            Assert.That(fieldValue.Fields, Is.Empty);
            Assert.That(
                fieldValue.PossibleValues.Select(x => x.Operation?.Syntax.ToFullString()),
                Is.EquivalentTo(["2"]).IgnoreWhiteSpace);
        }
        [Test]
        [Category(nameof(VariableFlowAnalysis.RunAnalysis))]
        [Category("Nested")]
        public void ShouldProcessNestedReferenceTypeCopy()
        {
            var operation = Process("""
                using System;
                public class Derived : Test;
                public class Derived2 : Test;
                public class Test
                {
                    public Test X { get; set; }
                    void Func()
                    {
                        var x = new Test()
                        {
                            X = new Derived()
                        };
                        x.X = new Derived2();
                        var y = new Test();
                        y.X = x.X;
                        x.X = new Derived();
                        [|y.X|].ToString();
                    }
                }
                """,
                out var semanticModel,
                out var methodBody);

            var flowAnalysis = VariableFlowAnalysis.RunAnalysis(
                methodBody,
                semanticModel,
                null,
                default);
            Assert.That(flowAnalysis, Is.Not.Null);

            var state = flowAnalysis.TryGetState(operation);
            Assert.That(state, Is.Not.Null);

            var path = VariableFlowAnalysis.BuildAccessPath(operation);
            Assert.That(path.ToString(), Is.EqualTo("y.X").IgnoreWhiteSpace);
            var value = state.Environment[path.Root] as ReferenceTypeValue;
            Assert.That(value, Is.Not.Null);
            Assert.That(value.Nodes.IsEmpty, Is.False);
            Assert.That(value.Nodes, Has.Count.EqualTo(1));

            var node = value.Nodes.First();
            var heapNode = state.HeapStore[node];
            Assert.That(
                heapNode.PossibleValue.Operation?.Syntax.ToFullString(),
                Is.EqualTo("new Test()").IgnoreWhiteSpace);
            Assert.That(heapNode.Fields, Has.Count.EqualTo(1));

            var fieldValue = heapNode.Fields[path.Members[0]] as ReferenceTypeValue;
            Assert.That(fieldValue, Is.Not.Null);
            Assert.That(fieldValue.Nodes.IsEmpty, Is.False);
            Assert.That(
                fieldValue.Nodes.Select(x => state.HeapStore[x].PossibleValue.Operation?.Syntax.ToFullString()),
                Is.EquivalentTo(["new Derived2()"]).IgnoreWhiteSpace);
        }


        [Test]
        [Category(nameof(VariableFlowAnalysis.RunAnalysis))]
        [Category("Condition")]
        public void ShouldProcessBranchedValueTypeAssignment()
        {
            var operation = Process("""
                using System;

                public class Test
                {
                    void Func(bool condition)
                    {
                        int x = 0;
                        if (condition)
                            x = 1;
                        else
                            x = 2;
                        [|x|].ToString();
                    }
                }
                """,
                out var semanticModel,
                out var methodBody);

            var flowAnalysis = VariableFlowAnalysis.RunAnalysis(
                methodBody,
                semanticModel,
                null,
                default);
            Assert.That(flowAnalysis, Is.Not.Null);

            var state = flowAnalysis.TryGetState(operation);
            Assert.That(state, Is.Not.Null);

            var path = VariableFlowAnalysis.BuildAccessPath(operation);
            Assert.That(path.ToString(), Is.EqualTo("x").IgnoreWhiteSpace);
            var value = state.Environment[path.Root] as ValueTypeValue;
            Assert.That(value, Is.Not.Null);
            Assert.That(value.Fields, Is.Empty);
            Assert.That(
                value.PossibleValues.Select(x => x.Operation?.Syntax.ToFullString()),
                Is.EquivalentTo(["1", "2"]).IgnoreWhiteSpace);
        }
        [Test]
        [Category(nameof(VariableFlowAnalysis.RunAnalysis))]
        [Category("Condition")]
        public void ShouldProcessBranchedReferenceTypeAssignment()
        {
            var operation = Process("""
                using System;
                public class Derived : Test;
                public class Derived2 : Test;
                public class Test
                {
                    void Func(bool condition)
                    {
                        Test x = new Test();
                        if (condition)
                            x = new Derived();
                        else
                            x = new Derived2();
                        [|x|].ToString();
                    }
                }
                """,
                out var semanticModel,
                out var methodBody);

            var flowAnalysis = VariableFlowAnalysis.RunAnalysis(
                methodBody,
                semanticModel,
                null,
                default);
            Assert.That(flowAnalysis, Is.Not.Null);

            var state = flowAnalysis.TryGetState(operation);
            Assert.That(state, Is.Not.Null);

            var path = VariableFlowAnalysis.BuildAccessPath(operation);
            Assert.That(path.ToString(), Is.EqualTo("x").IgnoreWhiteSpace);
            var value = state.Environment[path.Root] as ReferenceTypeValue;
            Assert.That(value, Is.Not.Null);
            Assert.That(value.Nodes.IsEmpty, Is.False);
            Assert.That(
                value.Nodes.Select(x => state.HeapStore[x].PossibleValue.Operation?.Syntax.ToFullString()),
                Is.EquivalentTo(["new Derived()", "new Derived2()"]).IgnoreWhiteSpace);
        }
        [Test]
        [Category(nameof(VariableFlowAnalysis.RunAnalysis))]
        [Category("Condition")]
        public void ShouldProcessTernaryValueTypeAssignment()
        {
            var operation = Process("""
                using System;

                public class Test
                {
                    void Func(bool condition)
                    {
                        int x = condition
                            ? 1
                            : 2;
                        [|x|].ToString();
                    }
                }
                """,
                out var semanticModel,
                out var methodBody);

            var flowAnalysis = VariableFlowAnalysis.RunAnalysis(
                methodBody,
                semanticModel,
                null,
                default);
            Assert.That(flowAnalysis, Is.Not.Null);

            var state = flowAnalysis.TryGetState(operation);
            Assert.That(state, Is.Not.Null);

            var path = VariableFlowAnalysis.BuildAccessPath(operation);
            Assert.That(path.ToString(), Is.EqualTo("x").IgnoreWhiteSpace);
            var value = state.Environment[path.Root] as ValueTypeValue;
            Assert.That(value, Is.Not.Null);
            Assert.That(value.Fields, Is.Empty);
            Assert.That(
                value.PossibleValues.Select(x => x.Operation?.Syntax.ToFullString()),
                Is.EquivalentTo(["1", "2"]).IgnoreWhiteSpace);
        }
        [Test]
        [Category(nameof(VariableFlowAnalysis.RunAnalysis))]
        [Category("Condition")]
        public void ShouldProcessTernaryReferenceTypeAssignment()
        {
            var operation = Process("""
                using System;
                public class Derived : Test;
                public class Derived2 : Test;
                public class Test
                {
                    void Func(bool condition)
                    {
                        Test x = condition
                            ? new Derived()
                            : new Derived2();
                        [|x|].ToString();
                    }
                }
                """,
                out var semanticModel,
                out var methodBody);

            var flowAnalysis = VariableFlowAnalysis.RunAnalysis(
                methodBody,
                semanticModel,
                null,
                default);
            Assert.That(flowAnalysis, Is.Not.Null);

            var state = flowAnalysis.TryGetState(operation);
            Assert.That(state, Is.Not.Null);

            var path = VariableFlowAnalysis.BuildAccessPath(operation);
            Assert.That(path.ToString(), Is.EqualTo("x").IgnoreWhiteSpace);
            var value = state.Environment[path.Root] as ReferenceTypeValue;
            Assert.That(value, Is.Not.Null);
            Assert.That(value.Nodes.IsEmpty, Is.False);
            Assert.That(value.Nodes, Has.Count.EqualTo(2));
            Assert.That(
                value.Nodes.Select(x => state.HeapStore[x].PossibleValue.Operation?.Syntax.ToFullString()),
                Is.EquivalentTo(["new Derived()", "new Derived2()"]).IgnoreWhiteSpace);
        }
        [Test]
        [Category(nameof(VariableFlowAnalysis.RunAnalysis))]
        [Category("Condition")]
        public void ShouldProcessSwitchCaseValueTypeAssignment()
        {
            var operation = Process("""
                using System;

                public class Test
                {
                    void Func(bool condition)
                    {
                        int x;
                        switch(condition)
                        {
                            case true:
                            {
                                x = 1;
                                break;
                            }
                            case false:
                            {
                                x = 2;
                                break;
                            }
                        }
                        [|x|].ToString();
                    }
                }
                """,
                out var semanticModel,
                out var methodBody);

            var flowAnalysis = VariableFlowAnalysis.RunAnalysis(
                methodBody,
                semanticModel,
                null,
                default);
            Assert.That(flowAnalysis, Is.Not.Null);

            var state = flowAnalysis.TryGetState(operation);
            Assert.That(state, Is.Not.Null);

            var path = VariableFlowAnalysis.BuildAccessPath(operation);
            Assert.That(path.ToString(), Is.EqualTo("x").IgnoreWhiteSpace);
            var value = state.Environment[path.Root] as ValueTypeValue;
            Assert.That(value, Is.Not.Null);
            Assert.That(value.Fields, Is.Empty);
            Assert.That(
                value.PossibleValues.Select(x => x.Operation?.Syntax.ToFullString()),
                Is.EquivalentTo(["1", "2"]).IgnoreWhiteSpace);
        }
        [Test]
        [Category(nameof(VariableFlowAnalysis.RunAnalysis))]
        [Category("Condition")]
        public void ShouldProcessSwitchCaseReferenceTypeAssignment()
        {
            var operation = Process("""
                using System;
                public class Derived : Test;
                public class Derived2 : Test;
                public class Test
                {
                    void Func(bool condition)
                    {
                        Test x;
                        switch(condition)
                        {
                            case true:
                            {
                                x = new Derived();
                                break;
                            }
                            case false:
                            {
                                x = new Derived2();
                                break;
                            }
                        }
                        [|x|].ToString();
                    }
                }
                """,
                out var semanticModel,
                out var methodBody);

            var flowAnalysis = VariableFlowAnalysis.RunAnalysis(
                methodBody,
                semanticModel,
                null,
                default);
            Assert.That(flowAnalysis, Is.Not.Null);

            var state = flowAnalysis.TryGetState(operation);
            Assert.That(state, Is.Not.Null);

            var path = VariableFlowAnalysis.BuildAccessPath(operation);
            Assert.That(path.ToString(), Is.EqualTo("x").IgnoreWhiteSpace);
            var value = state.Environment[path.Root] as ReferenceTypeValue;
            Assert.That(value, Is.Not.Null);
            Assert.That(value.Nodes.IsEmpty, Is.False);
            Assert.That(value.Nodes, Has.Count.EqualTo(2));
            Assert.That(
                value.Nodes.Select(x => state.HeapStore[x].PossibleValue.Operation?.Syntax.ToFullString()),
                Is.EquivalentTo(["new Derived()", "new Derived2()"]).IgnoreWhiteSpace);
        }
        [Test]
        [Category(nameof(VariableFlowAnalysis.RunAnalysis))]
        [Category("Condition")]
        public void ShouldProcessSwitchExpressionValueTypeAssignment()
        {
            var operation = Process("""
                using System;

                public class Test
                {
                    void Func(bool condition)
                    {
                        int x = condition switch
                        {
                            true => 1,
                            false => 2
                        };
                        [|x|].ToString();
                    }
                }
                """,
                out var semanticModel,
                out var methodBody);

            var flowAnalysis = VariableFlowAnalysis.RunAnalysis(
                methodBody,
                semanticModel,
                null,
                default);
            Assert.That(flowAnalysis, Is.Not.Null);

            var state = flowAnalysis.TryGetState(operation);
            Assert.That(state, Is.Not.Null);

            var path = VariableFlowAnalysis.BuildAccessPath(operation);
            Assert.That(path.ToString(), Is.EqualTo("x").IgnoreWhiteSpace);
            var value = state.Environment[path.Root] as ValueTypeValue;
            Assert.That(value, Is.Not.Null);
            Assert.That(value.Fields, Is.Empty);
            Assert.That(
                value.PossibleValues.Select(x => x.Operation?.Syntax.ToFullString()),
                Is.EquivalentTo(["1", "2"]).IgnoreWhiteSpace);
        }
        [Test]
        [Category(nameof(VariableFlowAnalysis.RunAnalysis))]
        [Category("Condition")]
        public void ShouldProcessSwitchExpressionReferenceTypeAssignment()
        {
            var operation = Process("""
                using System;
                public class Derived : Test;
                public class Derived2 : Test;
                public class Test
                {
                    void Func(bool condition)
                    {
                        Test x = condition switch
                        {
                            true => new Derived(),
                            false => new Derived2()
                        };
                        [|x|].ToString();
                    }
                }
                """,
                out var semanticModel,
                out var methodBody);

            var flowAnalysis = VariableFlowAnalysis.RunAnalysis(
                methodBody,
                semanticModel,
                null,
                default);
            Assert.That(flowAnalysis, Is.Not.Null);

            var state = flowAnalysis.TryGetState(operation);
            Assert.That(state, Is.Not.Null);

            var path = VariableFlowAnalysis.BuildAccessPath(operation);
            Assert.That(path.ToString(), Is.EqualTo("x").IgnoreWhiteSpace);
            var value = state.Environment[path.Root] as ReferenceTypeValue;
            Assert.That(value, Is.Not.Null);
            Assert.That(value.Nodes.IsEmpty, Is.False);
            Assert.That(value.Nodes, Has.Count.EqualTo(2));
            Assert.That(
                value.Nodes.Select(x => state.HeapStore[x].PossibleValue.Operation?.Syntax.ToFullString()),
                Is.EquivalentTo(["new Derived()", "new Derived2()"]).IgnoreWhiteSpace);
        }
        [Test]
        [Category(nameof(VariableFlowAnalysis.RunAnalysis))]
        [Category("Condition")]
        public void ShouldProcessSwitchCasePatternMatchingAssignment()
        {
            var operation = Process("""
                using System;

                public class Test
                {
                    void Func(int num)
                    {
                        int x;
                        switch(num)
                        {
                            case var n when n > 10:
                            {
                                x = n;
                                break;
                            }
                            default:
                            {
                                x = 0;
                                break;
                            }
                        }
                        [|x|].ToString();
                    }
                }
                """,
                out var semanticModel,
                out var methodBody);

            var flowAnalysis = VariableFlowAnalysis.RunAnalysis(
                methodBody,
                semanticModel,
                null,
                default);
            Assert.That(flowAnalysis, Is.Not.Null);

            var state = flowAnalysis.TryGetState(operation);
            Assert.That(state, Is.Not.Null);

            var path = VariableFlowAnalysis.BuildAccessPath(operation);
            Assert.That(path.ToString(), Is.EqualTo("x").IgnoreWhiteSpace);
            var value = state.Environment[path.Root] as ValueTypeValue;
            Assert.That(value, Is.Not.Null);
            Assert.That(value.Fields, Is.Empty);
            Assert.That(
                value.PossibleValues.Select(x => x.Operation?.Syntax.ToFullString()),
                Is.EquivalentTo(["num", "0"]).IgnoreWhiteSpace);
        }
        [Test]
        [Category(nameof(VariableFlowAnalysis.RunAnalysis))]
        [Category("Condition")]
        public void ShouldProcessFunctionForeachLoop()
        {
            var operation = Process("""
                using System;

                public class Test
                {
                    void Func()
                    {
                        var items = new int[10];
                        int x = 0;
                        foreach (var i in items)
                        {
                            x = i;
                        }
                        [|x|].ToString();
                    }
                }
                """,
                out var semanticModel,
                out var methodBody);

            var flowAnalysis = VariableFlowAnalysis.RunAnalysis(
                methodBody,
                semanticModel,
                null,
                default);
            Assert.That(flowAnalysis, Is.Not.Null);

            var state = flowAnalysis.TryGetState(operation);
            Assert.That(state, Is.Not.Null);

            var path = VariableFlowAnalysis.BuildAccessPath(operation);
            Assert.That(path.ToString(), Is.EqualTo("x").IgnoreWhiteSpace);
            var value = state.Environment[path.Root] as ValueTypeValue;
            Assert.That(value, Is.Not.Null);
            Assert.That(value.Fields, Is.Empty);
            Assert.That(
                value.PossibleValues.Select(x => x.Operation?.Syntax.ToFullString()),
                Is.EquivalentTo(["0", "var"]).IgnoreWhiteSpace);
        }
        [Test]
        [Category(nameof(VariableFlowAnalysis.RunAnalysis))]
        [Category("Condition")]
        public void ShouldProcessTryCatchFinally()
        {
            var operations = ProcessMultiple("""
                using System;

                public class Test
                {
                    void Func()
                    {
                        var x = 1;
                        var y = 1;
                        try
                        {
                            x = 2;
                            y = 2;
                        }
                        catch (Exception ex)
                        {
                            x = 3;
                            y = 3;
                        }
                        finally
                        {
                            y = 4;
                        }
                        [|x|].ToString();
                        [|y|].ToString();
                    }
                }
                """,
                out var semanticModel,
                out var methodBody);

            var flowAnalysis = VariableFlowAnalysis.RunAnalysis(
                methodBody,
                semanticModel,
                null,
                default);
            Assert.That(flowAnalysis, Is.Not.Null);

            var operation1 = operations[0];
            var operation2 = operations[1];

            var state1 = flowAnalysis.TryGetState(operation1);
            Assert.That(state1, Is.Not.Null);
            var path1 = VariableFlowAnalysis.BuildAccessPath(operation1);
            Assert.That(path1.ToString(), Is.EqualTo("x").IgnoreWhiteSpace);

            var state2 = flowAnalysis.TryGetState(operation2);
            Assert.That(state2, Is.Not.Null);
            var path2 = VariableFlowAnalysis.BuildAccessPath(operation2);
            Assert.That(path2.ToString(), Is.EqualTo("y").IgnoreWhiteSpace);

            var value1 = state1.Environment[path1.Root] as ValueTypeValue;
            Assert.That(value1, Is.Not.Null);
            Assert.That(value1.Fields, Is.Empty);
            Assert.That(
                value1.PossibleValues.Select(x => x.Operation?.Syntax.ToFullString()),
                Is.EquivalentTo(["2", "3"]).IgnoreWhiteSpace);

            var value2 = state2.Environment[path2.Root] as ValueTypeValue;
            Assert.That(value2, Is.Not.Null);
            Assert.That(value2.Fields, Is.Empty);
            Assert.That(
                value2.PossibleValues.Select(x => x.Operation?.Syntax.ToFullString()),
                Is.EquivalentTo(["4"]).IgnoreWhiteSpace);
        }
        [Test]
        [Category(nameof(VariableFlowAnalysis.RunAnalysis))]
        [Category("Condition")]
        public void ShouldProcessTryCatchFinallyWithExceptionReturn()
        {
            var operations = ProcessMultiple("""
                using System;

                public class Test
                {
                    void Func(bool b)
                    {
                        var x = 1;
                        var y = 1;
                        try
                        {
                            if (b)
                                x = 2;
                            else
                                x = 0;
                            y = 2;
                        }
                        catch (Exception ex) when (ex is ArgumentException)
                        {
                            x = 3;
                            y = 3;
                            goto END;
                        }
                        finally
                        {
                            y = 4;
                        }
                        [|x|].ToString();
                        [|y|].ToString();
                    END:
                        Console.WriteLine("End");
                        return;
                    }
                }
                """,
                out var semanticModel,
                out var methodBody);

            var flowAnalysis = VariableFlowAnalysis.RunAnalysis(
                methodBody,
                semanticModel,
                null,
                default);
            Assert.That(flowAnalysis, Is.Not.Null);

            var operation1 = operations[0];
            var operation2 = operations[1];

            var state1 = flowAnalysis.TryGetState(operation1);
            Assert.That(state1, Is.Not.Null);
            var path1 = VariableFlowAnalysis.BuildAccessPath(operation1);
            Assert.That(path1.ToString(), Is.EqualTo("x").IgnoreWhiteSpace);

            var state2 = flowAnalysis.TryGetState(operation2);
            Assert.That(state2, Is.Not.Null);
            var path2 = VariableFlowAnalysis.BuildAccessPath(operation2);
            Assert.That(path2.ToString(), Is.EqualTo("y").IgnoreWhiteSpace);

            var value1 = state1.Environment[path1.Root] as ValueTypeValue;
            Assert.That(value1, Is.Not.Null);
            Assert.That(value1.Fields, Is.Empty);
            Assert.That(
                value1.PossibleValues.Select(x => x.Operation?.Syntax.ToFullString()),
                Is.EquivalentTo(["0", "1", "2", "3"]).IgnoreWhiteSpace);

            var value2 = state2.Environment[path2.Root] as ValueTypeValue;
            Assert.That(value2, Is.Not.Null);
            Assert.That(value2.Fields, Is.Empty);
            Assert.That(
                value2.PossibleValues.Select(x => x.Operation?.Syntax.ToFullString()),
                Is.EquivalentTo(["4"]).IgnoreWhiteSpace);
        }
        [Test]
        [Category(nameof(VariableFlowAnalysis.RunAnalysis))]
        [Category("Condition")]
        public void ShouldProcessTryCatchFinallyWithMultipleCatch()
        {
            var operations = ProcessMultiple("""
                using System;

                public class Test
                {
                    void Func(bool b)
                    {
                        var x = 1;
                        var y = 1;
                        try
                        {
                            x = 2;
                            y = 2;
                        }
                        catch (ArgumentException ex) when (ex is Exception)
                        {
                            x = 3;
                            y = 3;
                        }
                        catch (Exception ex) when (ex is not null)
                        {
                            x = 4;
                            y = 4;
                        }
                        catch (Exception ex)
                        {
                            x = 5;
                            y = 5;
                        }
                        finally
                        {
                            y = 4;
                        }
                        [|x|].ToString();
                        [|y|].ToString();
                    }
                }
                """,
                out var semanticModel,
                out var methodBody);

            var flowAnalysis = VariableFlowAnalysis.RunAnalysis(
                methodBody,
                semanticModel,
                null,
                default);
            Assert.That(flowAnalysis, Is.Not.Null);

            var operation1 = operations[0];
            var operation2 = operations[1];

            var state1 = flowAnalysis.TryGetState(operation1);
            Assert.That(state1, Is.Not.Null);
            var path1 = VariableFlowAnalysis.BuildAccessPath(operation1);
            Assert.That(path1.ToString(), Is.EqualTo("x").IgnoreWhiteSpace);

            var state2 = flowAnalysis.TryGetState(operation2);
            Assert.That(state2, Is.Not.Null);
            var path2 = VariableFlowAnalysis.BuildAccessPath(operation2);
            Assert.That(path2.ToString(), Is.EqualTo("y").IgnoreWhiteSpace);

            var value1 = state1.Environment[path1.Root] as ValueTypeValue;
            Assert.That(value1, Is.Not.Null);
            Assert.That(value1.Fields, Is.Empty);
            Assert.That(
                value1.PossibleValues.Select(x => x.Operation?.Syntax.ToFullString()),
                Is.EquivalentTo(["2", "3", "4", "5"]).IgnoreWhiteSpace);

            var value2 = state2.Environment[path2.Root] as ValueTypeValue;
            Assert.That(value2, Is.Not.Null);
            Assert.That(value2.Fields, Is.Empty);
            Assert.That(
                value2.PossibleValues.Select(x => x.Operation?.Syntax.ToFullString()),
                Is.EquivalentTo(["4"]).IgnoreWhiteSpace);
        }
        [Test]
        [Category(nameof(VariableFlowAnalysis.RunAnalysis))]
        [Category("Condition")]
        public void ShouldProcessBranchWithLocalValueCondition()
        {
            var operation = Process("""
                using System;

                public class Test
                {
                    void Func()
                    {
                        bool condition = true; 
                        int x = 0;
                        if (condition)
                            x = 1;
                        else
                            x = 2;
                        [|x|].ToString();
                    }
                }
                """,
                out var semanticModel,
                out var methodBody);

            var flowAnalysis = VariableFlowAnalysis.RunAnalysis(
                methodBody,
                semanticModel,
                null,
                default);
            Assert.That(flowAnalysis, Is.Not.Null);

            var state = flowAnalysis.TryGetState(operation);
            Assert.That(state, Is.Not.Null);

            var path = VariableFlowAnalysis.BuildAccessPath(operation);
            Assert.That(path.ToString(), Is.EqualTo("x").IgnoreWhiteSpace);
            var value = state.Environment[path.Root] as ValueTypeValue;
            Assert.That(value, Is.Not.Null);
            Assert.That(value.Fields, Is.Empty);
            Assert.That(
                value.PossibleValues.Select(x => x.Operation?.Syntax.ToFullString()),
                Is.EquivalentTo(["1"]).IgnoreWhiteSpace);
        }
        [Test]
        [Category(nameof(VariableFlowAnalysis.RunAnalysis))]
        [Category("Condition")]
        public void ShouldProcessBranchValueAssignmentCondition()
        {
            var operations = ProcessMultiple("""
                using System;

                public class Test
                {
                    int X { get; set; }
                    void Func()
                    {
                        int x = 0;
                        int y = 0;
                        if ((x = y++) == 1)
                            y = 1;
                        else
                            x = 1;
                        [|x|].ToString();
                        [|y|].ToString();
                    }
                }
                """,
                out var semanticModel,
                out var methodBody);

            var flowAnalysis = VariableFlowAnalysis.RunAnalysis(
                methodBody,
                semanticModel,
                null,
                default);
            Assert.That(flowAnalysis, Is.Not.Null);

            var operation1 = operations[0];
            var operation2 = operations[1];

            var state1 = flowAnalysis.TryGetState(operation1);
            Assert.That(state1, Is.Not.Null);
            var path1 = VariableFlowAnalysis.BuildAccessPath(operation1);
            Assert.That(path1.ToString(), Is.EqualTo("x").IgnoreWhiteSpace);

            var state2 = flowAnalysis.TryGetState(operation2);
            Assert.That(state2, Is.Not.Null);
            var path2 = VariableFlowAnalysis.BuildAccessPath(operation2);
            Assert.That(path2.ToString(), Is.EqualTo("y").IgnoreWhiteSpace);

            var value1 = state1.Environment[path1.Root] as ValueTypeValue;
            Assert.That(value1, Is.Not.Null);
            Assert.That(value1.Fields, Is.Empty);
            Assert.That(
                value1.PossibleValues.Select(x => x.Operation?.Syntax.ToFullString()),
                Is.EquivalentTo(["y++", "1"]).IgnoreWhiteSpace);

            var value2 = state2.Environment[path2.Root] as ValueTypeValue;
            Assert.That(value2, Is.Not.Null);
            Assert.That(value2.Fields, Is.Empty);
            Assert.That(
                value2.PossibleValues.Select(x => x.Operation?.Syntax.ToFullString()),
                Is.EquivalentTo(["y++", "1"]).IgnoreWhiteSpace);
        }
        [Test]
        [Category(nameof(VariableFlowAnalysis.RunAnalysis))]
        [Category("Condition")]
        public void ShouldProcessBranchWithPatternMatchingCondition()
        {
            var operation = Process("""
                using System;

                public class Test
                {
                    int X { get; set; }
                    void Func()
                    {
                        int x = 0;
                        if (this is { X: var y } && x++ > y)
                            X = 1;
                        else
                            x = 1;
                        [|x|].ToString();
                    }
                }
                """,
                out var semanticModel,
                out var methodBody);

            var flowAnalysis = VariableFlowAnalysis.RunAnalysis(
                methodBody,
                semanticModel,
                null,
                default);
            Assert.That(flowAnalysis, Is.Not.Null);

            var state = flowAnalysis.TryGetState(operation);
            Assert.That(state, Is.Not.Null);

            var path = VariableFlowAnalysis.BuildAccessPath(operation);
            Assert.That(path.ToString(), Is.EqualTo("x").IgnoreWhiteSpace);
            var value = state.Environment[path.Root] as ValueTypeValue;
            Assert.That(value, Is.Not.Null);
            Assert.That(value.Fields, Is.Empty);
            Assert.That(
                value.PossibleValues.Select(x => x.Operation?.Syntax.ToFullString()),
                Is.EquivalentTo(["x++", "1"]).IgnoreWhiteSpace);
        }


        [Test]
        [Category(nameof(VariableFlowAnalysis.RunAnalysis))]
        [Category("Function")]
        public void ShouldProcessFunctionResultAssignment()
        {
            var operation = Process("""
                using System;

                public class Test
                {
                    int Create() => 1;
                    void Func()
                    {
                        var x = Create();
                        [|x|].ToString();
                    }
                }
                """,
                out var semanticModel,
                out var methodBody);

            var flowAnalysis = VariableFlowAnalysis.RunAnalysis(
                methodBody,
                semanticModel,
                null,
                default);
            Assert.That(flowAnalysis, Is.Not.Null);

            var state = flowAnalysis.TryGetState(operation);
            Assert.That(state, Is.Not.Null);

            var path = VariableFlowAnalysis.BuildAccessPath(operation);
            Assert.That(path.ToString(), Is.EqualTo("x").IgnoreWhiteSpace);
            var value = state.Environment[path.Root] as ValueTypeValue;
            Assert.That(value, Is.Not.Null);
            Assert.That(value.Fields, Is.Empty);
            Assert.That(
                value.PossibleValues.Select(x => x.Operation?.Syntax.ToFullString()),
                Is.EquivalentTo(["Create()"]).IgnoreWhiteSpace);
        }
        [Test]
        [Category(nameof(VariableFlowAnalysis.RunAnalysis))]
        [Category("Function")]
        public void ShouldProcessAsyncFunctionResultAssignment()
        {
            var operation = Process("""
                using System;
                using System.Threading.Tasks;

                public class Test
                {
                    Task<int> CreateAsync() => Task.FromResult(1);
                    async Task Func()
                    {
                        var x = await CreateAsync();
                        [|x|].ToString();
                    }
                }
                """,
                out var semanticModel,
                out var methodBody);

            var flowAnalysis = VariableFlowAnalysis.RunAnalysis(
                methodBody,
                semanticModel,
                null,
                default);
            Assert.That(flowAnalysis, Is.Not.Null);

            var state = flowAnalysis.TryGetState(operation);
            Assert.That(state, Is.Not.Null);

            var path = VariableFlowAnalysis.BuildAccessPath(operation);
            Assert.That(path.ToString(), Is.EqualTo("x").IgnoreWhiteSpace);
            var value = state.Environment[path.Root] as ValueTypeValue;
            Assert.That(value, Is.Not.Null);
            Assert.That(value.Fields, Is.Empty);
            Assert.That(
                value.PossibleValues.Select(x => x.Operation?.Syntax.ToFullString()),
                Is.EquivalentTo(["await CreateAsync()"]).IgnoreWhiteSpace);
        }
        [Test]
        [Category(nameof(VariableFlowAnalysis.RunAnalysis))]
        [Category("Function")]
        public void ShouldNotTreatMultipleFunctionResultsAsSameReference()
        {
            var operations = ProcessMultiple("""
                using System;

                public class Test
                {
                    Test Create() => new Test();
                    void Func()
                    {
                        var x = Create();
                        var y = Create();
                        [|x|].ToString();
                        [|y|].ToString();
                    }
                }
                """,
                out var semanticModel,
                out var methodBody);

            var flowAnalysis = VariableFlowAnalysis.RunAnalysis(
                methodBody,
                semanticModel,
                null,
                default);
            Assert.That(flowAnalysis, Is.Not.Null);

            var operation1 = operations[0];
            var operation2 = operations[1];

            var state1 = flowAnalysis.TryGetState(operation1);
            Assert.That(state1, Is.Not.Null);
            var path1 = VariableFlowAnalysis.BuildAccessPath(operation1);
            Assert.That(path1.ToString(), Is.EqualTo("x").IgnoreWhiteSpace);

            var state2 = flowAnalysis.TryGetState(operation2);
            Assert.That(state2, Is.Not.Null);
            var path2 = VariableFlowAnalysis.BuildAccessPath(operation2);
            Assert.That(path2.ToString(), Is.EqualTo("y").IgnoreWhiteSpace);

            var value1 = state1.Environment[path1.Root] as ReferenceTypeValue;
            Assert.That(value1, Is.Not.Null);

            var value2 = state1.Environment[path2.Root] as ReferenceTypeValue;
            Assert.That(value2, Is.Not.Null);

            Assert.That(value1.IsEquivalentTo(value2), Is.False);
        }
        [Test]
        [Category(nameof(VariableFlowAnalysis.RunAnalysis))]
        [Category("Function")]
        public void ShouldProcessFunctionResultToArgumentSameValueAssignment()
        {
            var operation = Process("""
                using System;

                public class Test
                {
                    void Func()
                    {
                        var y = 1;
                        y = Inc([|y|]);
                    }
                    int Inc(int a) => a +1;
                }
                """,
                out var semanticModel,
                out var methodBody);

            var flowAnalysis = VariableFlowAnalysis.RunAnalysis(
               methodBody,
               semanticModel,
               null,
               default);
            Assert.That(flowAnalysis, Is.Not.Null);

            var state = flowAnalysis.TryGetState(operation);
            Assert.That(state, Is.Not.Null);

            var t = operation.GetType();
            var x = flowAnalysis.GetPossibleLastValues(operation);

            var path = VariableFlowAnalysis.BuildAccessPath(((IArgumentOperation)operation).Value);
            Assert.That(path.ToString(), Is.EqualTo("y").IgnoreWhiteSpace);
            var value = state.Environment[path.Root] as ValueTypeValue;
            Assert.That(value, Is.Not.Null);
            Assert.That(value.Fields, Is.Empty);
            Assert.That(
                value.PossibleValues.Select(x => x.Operation?.Syntax.ToFullString()),
                Is.EquivalentTo(["1"]).IgnoreWhiteSpace);
        }
        [Test]
        [Category(nameof(VariableFlowAnalysis.RunAnalysis))]
        [Category("Function")]
        public void ShouldTreatSameTaskAwaitAsSameReference()
        {
            var operations = ProcessMultiple("""
                using System;
                using System.Threading.Tasks;

                public class Test
                {
                    Task<Test> CreateAsync() => Task.FromResult(new Test());
                    async Task Func()
                    {
                        var task = CreateAsync();
                        var x = await task;
                        var y = await task;
                        [|x|].ToString();
                        [|y|].ToString();
                    }
                }
                """,
                out var semanticModel,
                out var methodBody);

            var flowAnalysis = VariableFlowAnalysis.RunAnalysis(
                methodBody,
                semanticModel,
                null,
                default);
            Assert.That(flowAnalysis, Is.Not.Null);

            var operation1 = operations[0];
            var operation2 = operations[1];

            var state1 = flowAnalysis.TryGetState(operation1);
            Assert.That(state1, Is.Not.Null);
            var path1 = VariableFlowAnalysis.BuildAccessPath(operation1);
            Assert.That(path1.ToString(), Is.EqualTo("x").IgnoreWhiteSpace);

            var state2 = flowAnalysis.TryGetState(operation2);
            Assert.That(state2, Is.Not.Null);
            var path2 = VariableFlowAnalysis.BuildAccessPath(operation2);
            Assert.That(path2.ToString(), Is.EqualTo("y").IgnoreWhiteSpace);

            var value1 = state1.Environment[path1.Root] as ReferenceTypeValue;
            Assert.That(value1, Is.Not.Null);

            var value2 = state1.Environment[path2.Root] as ReferenceTypeValue;
            Assert.That(value2, Is.Not.Null);

            Assert.That(value1.IsEquivalentTo(value2), Is.True);
        }
        [Test]
        [Category(nameof(VariableFlowAnalysis.RunAnalysis))]
        [Category("Function")]
        public void ShouldProcessInlineFunctionArgumentValueTypeAssignment()
        {
            var operation = Process("""
                using System;

                public class Test
                {
                    int Func(int x) => x;
                    void Func()
                    {
                        var x = 1;
                        var y = Func(x = 2);
                        [|x|].ToString();
                    }
                }
                """,
                out var semanticModel,
                out var methodBody);

            var flowAnalysis = VariableFlowAnalysis.RunAnalysis(
                methodBody,
                semanticModel,
                null,
                default);
            Assert.That(flowAnalysis, Is.Not.Null);

            var state = flowAnalysis.TryGetState(operation);
            Assert.That(state, Is.Not.Null);

            var path = VariableFlowAnalysis.BuildAccessPath(operation);
            Assert.That(path.ToString(), Is.EqualTo("x").IgnoreWhiteSpace);
            var value = state.Environment[path.Root] as ValueTypeValue;
            Assert.That(value, Is.Not.Null);
            Assert.That(value.Fields, Is.Empty);
            Assert.That(
                value.PossibleValues.Select(x => x.Operation?.Syntax.ToFullString()),
                Is.EquivalentTo(["2"]).IgnoreWhiteSpace);
        }
        [Test]
        [Category(nameof(VariableFlowAnalysis.RunAnalysis))]
        [Category("Function")]
        public void ShouldProcessInlineFunctionArgumentReferenceTypeAssignment()
        {
            var operation = Process("""
                using System;
                public class Derived : Test;
                public class Test
                {
                    Test Func(Test x) => x;
                    void Func()
                    {
                        var x = new Test();
                        var y = Func(x = new Derived());
                        [|x|].ToString();
                    }
                }
                """,
                out var semanticModel,
                out var methodBody);

            var flowAnalysis = VariableFlowAnalysis.RunAnalysis(
                methodBody,
                semanticModel,
                null,
                default);
            Assert.That(flowAnalysis, Is.Not.Null);

            var state = flowAnalysis.TryGetState(operation);
            Assert.That(state, Is.Not.Null);

            var path = VariableFlowAnalysis.BuildAccessPath(operation);
            Assert.That(path.ToString(), Is.EqualTo("x").IgnoreWhiteSpace);
            var value = state.Environment[path.Root] as ReferenceTypeValue;
            Assert.That(value, Is.Not.Null);
            Assert.That(value.Nodes.IsEmpty, Is.False);
            Assert.That(
                value.Nodes.Select(x => state.HeapStore[x].PossibleValue.Operation?.Syntax.ToFullString()),
                Is.EquivalentTo(["new Derived()"]).IgnoreWhiteSpace);
        }
        [Test]
        [Category(nameof(VariableFlowAnalysis.RunAnalysis))]
        [Category("Function")]
        public void ShouldInvalidateNestedPassedReferenceTypeArgumentsAfterInvocation()
        {
            var operations = ProcessMultiple("""
                using System;
                public class Derived : Test;
                public class Test
                {
                    public int X {get; set; }
                    public int[] Y {get; set; }

                    static void Func(Test x) { }
                    void Func(bool condition)
                    {
                        var x = new Test()
                        {
                            X = 1,
                            Y = [2]
                        };
                        if (condition)
                        {
                            Func(x);
                        }
                        else
                        {
                            x.X = 2;
                            x.Y = [3];
                        }
                        [|x.X|].ToString();
                        [|x.Y|].ToString();
                    }
                }
                """,
                out var semanticModel,
                out var methodBody);

            var flowAnalysis = VariableFlowAnalysis.RunAnalysis(
                methodBody,
                semanticModel,
                null,
                default);
            Assert.That(flowAnalysis, Is.Not.Null);

            var operation1 = operations[0];
            var operation2 = operations[1];

            var state1 = flowAnalysis.TryGetState(operation1);
            Assert.That(state1, Is.Not.Null);
            var path1 = VariableFlowAnalysis.BuildAccessPath(operation1);
            Assert.That(path1.ToString(), Is.EqualTo("x.X").IgnoreWhiteSpace);

            var state2 = flowAnalysis.TryGetState(operation2);
            Assert.That(state2, Is.Not.Null);
            var path2 = VariableFlowAnalysis.BuildAccessPath(operation2);
            Assert.That(path2.ToString(), Is.EqualTo("x.Y").IgnoreWhiteSpace);

            Assert.That(path1.Root, Is.EqualTo(path2.Root).Using(AccessPathRoot.EqualityComparer));

            var value = state2.Environment[path2.Root] as ReferenceTypeValue;
            Assert.That(value, Is.Not.Null);
            Assert.That(value.Nodes.IsEmpty, Is.False);
            Assert.That(value.Nodes, Has.Count.EqualTo(1));

            var node = value.Nodes.First();
            var heapNode = state2.HeapStore[node];
            Assert.That(
                heapNode.PossibleValue.Operation?.Syntax.ToFullString(),
                Is.EqualTo("new Test() { X = 1, Y = [2] }").IgnoreWhiteSpace);
            Assert.That(heapNode.Fields, Has.Count.EqualTo(2));

            var fieldValue1 = heapNode.Fields[path1.Members[0]] as ValueTypeValue;
            Assert.That(fieldValue1, Is.Not.Null);
            Assert.That(fieldValue1.Fields, Is.Empty);
            Assert.That(
                fieldValue1.PossibleValues.Select(x => x.Operation?.Syntax.ToFullString()),
                Is.EquivalentTo([null, "2"]).IgnoreWhiteSpace);

            var fieldValue2 = heapNode.Fields[path2.Members[0]] as ReferenceTypeValue;
            Assert.That(fieldValue2, Is.Not.Null);
            Assert.That(fieldValue2.Nodes.IsEmpty, Is.False);
            Assert.That(
                fieldValue2.Nodes.Select(x => state2.HeapStore[x].PossibleValue.Operation?.Syntax.ToFullString()),
                Is.EquivalentTo([null, "[3]"]).IgnoreWhiteSpace);
        }


        [Test]
        [Category(nameof(VariableFlowAnalysis.RunAnalysis))]
        [Category("Delegate")]
        public void ShouldProcessDelegateResultAssignment()
        {
            var operation = Process("""
                using System;

                public class Test
                {
                    int Create() => 1;
                    void Func()
                    {
                        var func = Create;
                        var x = func.Invoke();
                        [|x|].ToString();
                    }
                }
                """,
                out var semanticModel,
                out var methodBody);

            var flowAnalysis = VariableFlowAnalysis.RunAnalysis(
                methodBody,
                semanticModel,
                null,
                default);
            Assert.That(flowAnalysis, Is.Not.Null);

            var state = flowAnalysis.TryGetState(operation);
            Assert.That(state, Is.Not.Null);

            var path = VariableFlowAnalysis.BuildAccessPath(operation);
            Assert.That(path.ToString(), Is.EqualTo("x").IgnoreWhiteSpace);
            var value = state.Environment[path.Root] as ValueTypeValue;
            Assert.That(value, Is.Not.Null);
            Assert.That(value.Fields, Is.Empty);
            Assert.That(
                value.PossibleValues.Select(x => x.Operation?.Syntax.ToFullString()),
                Is.EquivalentTo(["func.Invoke()"]).IgnoreWhiteSpace);
        }
        [Test]
        [Category(nameof(VariableFlowAnalysis.RunAnalysis))]
        [Category("Delegate")]
        public void ShouldProcessAnonymousDelegateResultAssignment()
        {
            var operation = Process("""
                using System;

                public class Test
                {
                    void Func()
                    {
                        var func = () => 1;
                        var x = func.Invoke();
                        [|x|].ToString();
                    }
                }
                """,
                out var semanticModel,
                out var methodBody);

            var flowAnalysis = VariableFlowAnalysis.RunAnalysis(
                methodBody,
                semanticModel,
                null,
                default);
            Assert.That(flowAnalysis, Is.Not.Null);

            var state = flowAnalysis.TryGetState(operation);
            Assert.That(state, Is.Not.Null);

            var path = VariableFlowAnalysis.BuildAccessPath(operation);
            Assert.That(path.ToString(), Is.EqualTo("x").IgnoreWhiteSpace);
            var value = state.Environment[path.Root] as ValueTypeValue;
            Assert.That(value, Is.Not.Null);
            Assert.That(value.Fields, Is.Empty);
            Assert.That(
                value.PossibleValues.Select(x => x.Operation?.Syntax.ToFullString()),
                Is.EquivalentTo(["func.Invoke()"]).IgnoreWhiteSpace);
        }
        [Test]
        [Category(nameof(VariableFlowAnalysis.RunAnalysis))]
        [Category("Delegate")]
        public void ShouldProcessLambdaBodyIfInsideLambda()
        {
            var operations = ProcessMultiple("""
                using System;

                public class Test
                {
                    void X(Action x)
                    {
                        return;
                    }
                    void Func()
                    {
                        var x = 0;
                        var y = 1;
                        X(() =>
                        {
                            var x = 1;
                            [|x|].ToString();
                            [|y|].ToString();
                        });
                        x = 2;
                    }
                }
                """,
                out var semanticModel,
                out var methodBody);

            var flowAnalysis = VariableFlowAnalysis.RunAnalysis(
                methodBody,
                semanticModel,
                null,
                default);
            Assert.That(flowAnalysis, Is.Not.Null);

            var operation1 = operations[0];
            var operation2 = operations[1];

            var state1 = flowAnalysis.TryGetState(operation1);
            Assert.That(state1, Is.Not.Null);
            var path1 = VariableFlowAnalysis.BuildAccessPath(operation1);
            Assert.That(path1.ToString(), Is.EqualTo("x").IgnoreWhiteSpace);

            var state2 = flowAnalysis.TryGetState(operation2);
            Assert.That(state2, Is.Not.Null);
            var path2 = VariableFlowAnalysis.BuildAccessPath(operation2);
            Assert.That(path2.ToString(), Is.EqualTo("y").IgnoreWhiteSpace);

            var value1 = state1.Environment[path1.Root] as ValueTypeValue;
            Assert.That(value1, Is.Not.Null);
            Assert.That(value1.Fields, Is.Empty);
            Assert.That(
                value1.PossibleValues.Select(x => x.Operation?.Syntax.ToFullString()),
                Is.EquivalentTo(["1"]).IgnoreWhiteSpace);

            var foundValue2 = state2.Environment.ContainsKey(path2.Root);
            Assert.That(foundValue2, Is.False);
        }


        [Test]
        [Category(nameof(VariableFlowAnalysis.RunAnalysis))]
        [Category("Assignment")]
        public void ShouldProcessMultipleInlineAssignment()
        {
            var operations = ProcessMultiple("""
                using System;

                public class Test
                {
                    int Func(int x) => x;
                    void Func()
                    {
                        var x = 1;
                        var y = 2;
                        x = y = 3;
                        [|x|].ToString();
                        [|y|].ToString();
                    }
                }
                """,
                out var semanticModel,
                out var methodBody);

            var flowAnalysis = VariableFlowAnalysis.RunAnalysis(
                methodBody,
                semanticModel,
                null,
                default);
            Assert.That(flowAnalysis, Is.Not.Null);

            var operation1 = operations[0];
            var operation2 = operations[1];

            var state1 = flowAnalysis.TryGetState(operation1);
            Assert.That(state1, Is.Not.Null);
            var path1 = VariableFlowAnalysis.BuildAccessPath(operation1);
            Assert.That(path1.ToString(), Is.EqualTo("x").IgnoreWhiteSpace);

            var state2 = flowAnalysis.TryGetState(operation2);
            Assert.That(state2, Is.Not.Null);
            var path2 = VariableFlowAnalysis.BuildAccessPath(operation2);
            Assert.That(path2.ToString(), Is.EqualTo("y").IgnoreWhiteSpace);

            var value1 = state1.Environment[path1.Root] as ValueTypeValue;
            Assert.That(value1, Is.Not.Null);
            Assert.That(value1.Fields, Is.Empty);
            Assert.That(
                value1.PossibleValues.Select(x => x.Operation?.Syntax.ToFullString()),
                Is.EquivalentTo(["3"]).IgnoreWhiteSpace);

            var value2 = state2.Environment[path2.Root] as ValueTypeValue;
            Assert.That(value2, Is.Not.Null);
            Assert.That(value2.Fields, Is.Empty);
            Assert.That(
                value2.PossibleValues.Select(x => x.Operation?.Syntax.ToFullString()),
                Is.EquivalentTo(["3"]).IgnoreWhiteSpace);
        }
        [Test]
        [Category(nameof(VariableFlowAnalysis.RunAnalysis))]
        [Category("Assignment")]
        public void ShouldProcessFunctionOutAssignment()
        {
            var operation = Process("""
                using System;

                public class Test
                {
                    void Func(out int x) => x = 1;
                    void Func()
                    {
                        Func(out var x);
                        [|x|].ToString();
                    }
                }
                """,
                out var semanticModel,
                out var methodBody);

            var flowAnalysis = VariableFlowAnalysis.RunAnalysis(
                methodBody,
                semanticModel,
                null,
                default);
            Assert.That(flowAnalysis, Is.Not.Null);

            var state = flowAnalysis.TryGetState(operation);
            Assert.That(state, Is.Not.Null);

            var path = VariableFlowAnalysis.BuildAccessPath(operation);
            Assert.That(path.ToString(), Is.EqualTo("x").IgnoreWhiteSpace);
            var value = state.Environment[path.Root] as ValueTypeValue;
            Assert.That(value, Is.Not.Null);
            Assert.That(value.Fields, Is.Empty);
            Assert.That(
                value.PossibleValues.Select(x => x.Operation?.Syntax.ToFullString()),
                Is.EquivalentTo(["var x"]).IgnoreWhiteSpace);
        }


        [Test]
        [Category(nameof(VariableFlowAnalysis.RunAnalysis))]
        [Category("Tuple")]
        public void ShouldProcessValueTupleAssignment()
        {
            var operations = ProcessMultiple("""
                using System;

                public class Test
                {
                    void Func()
                    {
                        (var x, var y) = (1, 2);
                        [|x|].ToString();
                        [|y|].ToString();
                    }
                }
                """,
                out var semanticModel,
                out var methodBody);

            var flowAnalysis = VariableFlowAnalysis.RunAnalysis(
                methodBody,
                semanticModel,
                null,
                default);
            Assert.That(flowAnalysis, Is.Not.Null);

            var operation1 = operations[0];
            var operation2 = operations[1];

            var state1 = flowAnalysis.TryGetState(operation1);
            Assert.That(state1, Is.Not.Null);
            var path1 = VariableFlowAnalysis.BuildAccessPath(operation1);
            Assert.That(path1.ToString(), Is.EqualTo("x").IgnoreWhiteSpace);

            var state2 = flowAnalysis.TryGetState(operation2);
            Assert.That(state2, Is.Not.Null);
            var path2 = VariableFlowAnalysis.BuildAccessPath(operation2);
            Assert.That(path2.ToString(), Is.EqualTo("y").IgnoreWhiteSpace);

            var value1 = state1.Environment[path1.Root] as ValueTypeValue;
            Assert.That(value1, Is.Not.Null);
            Assert.That(value1.Fields, Is.Empty);
            Assert.That(
                value1.PossibleValues.Select(x => x.Operation?.Syntax.ToFullString()),
                Is.EquivalentTo(["1"]).IgnoreWhiteSpace);

            var value2 = state2.Environment[path2.Root] as ValueTypeValue;
            Assert.That(value2, Is.Not.Null);
            Assert.That(value2.Fields, Is.Empty);
            Assert.That(
                value2.PossibleValues.Select(x => x.Operation?.Syntax.ToFullString()),
                Is.EquivalentTo(["2"]).IgnoreWhiteSpace);
        }
        [Test]
        [Category(nameof(VariableFlowAnalysis.RunAnalysis))]
        [Category("Tuple")]
        public void ShouldProcessValueTupleDeconstruct()
        {
            var operations = ProcessMultiple("""
                using System;

                public class Test
                {
                    void Func()
                    {
                        (int Test, int) tuple = (1, 2);
                        var (x, y) = tuple;
                        [|x|].ToString();
                        [|y|].ToString();
                    }
                }
                """,
                out var semanticModel,
                out var methodBody);

            var flowAnalysis = VariableFlowAnalysis.RunAnalysis(
                methodBody,
                semanticModel,
                null,
                default);
            Assert.That(flowAnalysis, Is.Not.Null);

            var operation1 = operations[0];
            var operation2 = operations[1];

            var state1 = flowAnalysis.TryGetState(operation1);
            Assert.That(state1, Is.Not.Null);
            var path1 = VariableFlowAnalysis.BuildAccessPath(operation1);
            Assert.That(path1.ToString(), Is.EqualTo("x").IgnoreWhiteSpace);

            var state2 = flowAnalysis.TryGetState(operation2);
            Assert.That(state2, Is.Not.Null);
            var path2 = VariableFlowAnalysis.BuildAccessPath(operation2);
            Assert.That(path2.ToString(), Is.EqualTo("y").IgnoreWhiteSpace);

            var value1 = state1.Environment[path1.Root] as ValueTypeValue;
            Assert.That(value1, Is.Not.Null);
            Assert.That(value1.Fields, Is.Empty);
            Assert.That(
                value1.PossibleValues.Select(x => x.Operation?.Syntax.ToFullString()),
                Is.EquivalentTo(["1"]).IgnoreWhiteSpace);

            var value2 = state2.Environment[path2.Root] as ValueTypeValue;
            Assert.That(value2, Is.Not.Null);
            Assert.That(value2.Fields, Is.Empty);
            Assert.That(
                value2.PossibleValues.Select(x => x.Operation?.Syntax.ToFullString()),
                Is.EquivalentTo(["2"]).IgnoreWhiteSpace);
        }
        [Test]
        [Category(nameof(VariableFlowAnalysis.RunAnalysis))]
        [Category("Tuple")]
        public void ShouldProcessValueTupleDeconstructMethod()
        {
            var operations = ProcessMultiple("""
                using System;

                public class Test
                {
                    void Func()
                    {
                        var tuple = (1, 2);
                        var (x, y) = this;
                        [|x|].ToString();
                        [|y|].ToString();
                    }
                    void Deconstruct(out int x, out int y)
                    {
                        x = 0;
                        y = 1;
                    }
                }
                """,
                out var semanticModel,
                out var methodBody);

            var flowAnalysis = VariableFlowAnalysis.RunAnalysis(
                methodBody,
                semanticModel,
                null,
                default);
            Assert.That(flowAnalysis, Is.Not.Null);

            var operation1 = operations[0];
            var operation2 = operations[1];

            var state1 = flowAnalysis.TryGetState(operation1);
            Assert.That(state1, Is.Not.Null);
            var path1 = VariableFlowAnalysis.BuildAccessPath(operation1);
            Assert.That(path1.ToString(), Is.EqualTo("x").IgnoreWhiteSpace);

            var state2 = flowAnalysis.TryGetState(operation2);
            Assert.That(state2, Is.Not.Null);
            var path2 = VariableFlowAnalysis.BuildAccessPath(operation2);
            Assert.That(path2.ToString(), Is.EqualTo("y").IgnoreWhiteSpace);

            var value1 = state1.Environment[path1.Root] as ValueTypeValue;
            Assert.That(value1, Is.Not.Null);
            Assert.That(value1.Fields, Is.Empty);
            Assert.That(
                value1.PossibleValues.Select(x => x.Operation?.Syntax.ToFullString()),
                Is.EquivalentTo([(string?)null]).IgnoreWhiteSpace);

            var value2 = state2.Environment[path2.Root] as ValueTypeValue;
            Assert.That(value2, Is.Not.Null);
            Assert.That(value2.Fields, Is.Empty);
            Assert.That(
                value2.PossibleValues.Select(x => x.Operation?.Syntax.ToFullString()),
                Is.EquivalentTo([(string?)null]).IgnoreWhiteSpace);
        }
        [Test]
        [Category(nameof(VariableFlowAnalysis.RunAnalysis))]
        [Category("Tuple")]
        public void ShouldProcessValueTupleSwap()
        {
            var operations = ProcessMultiple("""
                using System;

                public class Test
                {
                    void Func()
                    {
                        var x = 1;
                        var y = 2;
                        (x, y) = (y, x);
                        [|x|].ToString();
                        [|y|].ToString();
                    }
                }
                """,
                out var semanticModel,
                out var methodBody);

            var flowAnalysis = VariableFlowAnalysis.RunAnalysis(
                methodBody,
                semanticModel,
                null,
                default);
            Assert.That(flowAnalysis, Is.Not.Null);

            var operation1 = operations[0];
            var operation2 = operations[1];

            var state1 = flowAnalysis.TryGetState(operation1);
            Assert.That(state1, Is.Not.Null);
            var path1 = VariableFlowAnalysis.BuildAccessPath(operation1);
            Assert.That(path1.ToString(), Is.EqualTo("x").IgnoreWhiteSpace);

            var state2 = flowAnalysis.TryGetState(operation2);
            Assert.That(state2, Is.Not.Null);
            var path2 = VariableFlowAnalysis.BuildAccessPath(operation2);
            Assert.That(path2.ToString(), Is.EqualTo("y").IgnoreWhiteSpace);

            var value1 = state1.Environment[path1.Root] as ValueTypeValue;
            Assert.That(value1, Is.Not.Null);
            Assert.That(value1.Fields, Is.Empty);
            Assert.That(
                value1.PossibleValues.Select(x => x.Operation?.Syntax.ToFullString()),
                Is.EquivalentTo(["2"]).IgnoreWhiteSpace);

            var value2 = state2.Environment[path2.Root] as ValueTypeValue;
            Assert.That(value2, Is.Not.Null);
            Assert.That(value2.Fields, Is.Empty);
            Assert.That(
                value2.PossibleValues.Select(x => x.Operation?.Syntax.ToFullString()),
                Is.EquivalentTo(["1"]).IgnoreWhiteSpace);
        }
        [Test]
        [Category(nameof(VariableFlowAnalysis.RunAnalysis))]
        [Category("Tuple")]
        public void ShouldProcessValueTupleAccess()
        {
            var operations = ProcessMultiple("""
                using System;

                public class Test
                {
                    void Func()
                    {
                        var x = 1;
                        var y = 2;
                        var z = (Y: y, x);
                        [|z.Y|].ToString();
                        [|z.Item2|].ToString();
                    }
                }
                """,
                out var semanticModel,
                out var methodBody);

            var flowAnalysis = VariableFlowAnalysis.RunAnalysis(
                methodBody,
                semanticModel,
                null,
                default);
            Assert.That(flowAnalysis, Is.Not.Null);

            var operation1 = operations[0];
            var operation2 = operations[1];

            var state1 = flowAnalysis.TryGetState(operation1);
            Assert.That(state1, Is.Not.Null);
            var path1 = VariableFlowAnalysis.BuildAccessPath(operation1);
            Assert.That(path1.ToString(), Is.EqualTo("z.Item1").IgnoreWhiteSpace);

            var state2 = flowAnalysis.TryGetState(operation2);
            Assert.That(state2, Is.Not.Null);
            var path2 = VariableFlowAnalysis.BuildAccessPath(operation2);
            Assert.That(path2.ToString(), Is.EqualTo("z.Item2").IgnoreWhiteSpace);

            Assert.That(path1.Root, Is.EqualTo(path2.Root).Using(AccessPathRoot.EqualityComparer));

            var tupleValue = state1.Environment[path1.Root] as ValueTypeValue;
            Assert.That(tupleValue, Is.Not.Null);
            Assert.That(tupleValue.Fields, Has.Count.EqualTo(2));
            Assert.That(tupleValue.PossibleValues, Is.Empty);

            var value1 = tupleValue.Fields[path1.Members[0]] as ValueTypeValue;
            Assert.That(value1, Is.Not.Null);
            Assert.That(value1.Fields, Is.Empty);
            Assert.That(
                value1.PossibleValues.Select(x => x.Operation?.Syntax.ToFullString()),
                Is.EquivalentTo(["2"]).IgnoreWhiteSpace);

            var value2 = tupleValue.Fields[path2.Members[0]] as ValueTypeValue;
            Assert.That(value2, Is.Not.Null);
            Assert.That(value2.Fields, Is.Empty);
            Assert.That(
                value2.PossibleValues.Select(x => x.Operation?.Syntax.ToFullString()),
                Is.EquivalentTo(["1"]).IgnoreWhiteSpace);
        }


        [Test]
        [Category(nameof(VariableFlowAnalysis.RunAnalysis))]
        [Category("Operator")]
        public void ShouldProcessOperatorResultAssignments()
        {
            var operation = Process("""
                using System;

                public class Test
                {
                    void Func()
                    {
                        var x = 1;
                        var y = 2;
                        var z = x + y;
                        [|z|].ToString();
                    }
                }
                """,
                out var semanticModel,
                out var methodBody);

            var flowAnalysis = VariableFlowAnalysis.RunAnalysis(
                methodBody,
                semanticModel,
                null,
                default);
            Assert.That(flowAnalysis, Is.Not.Null);

            var state = flowAnalysis.TryGetState(operation);
            Assert.That(state, Is.Not.Null);

            var path = VariableFlowAnalysis.BuildAccessPath(operation);
            Assert.That(path.ToString(), Is.EqualTo("z").IgnoreWhiteSpace);
            var value = state.Environment[path.Root] as ValueTypeValue;
            Assert.That(value, Is.Not.Null);
            Assert.That(value.Fields, Is.Empty);
            Assert.That(
                value.PossibleValues.Select(x => x.Operation?.Syntax.ToFullString()),
                Is.EquivalentTo(["x + y"]).IgnoreWhiteSpace);
        }
        [Test]
        [Category(nameof(VariableFlowAnalysis.RunAnalysis))]
        [Category("Operator")]
        public void ShouldProcessPostfixIncrementAndInvalidatePossibleValues()
        {
            var operation = Process("""
                using System;

                public class Test
                {
                    void Func()
                    {
                        var x = 1;
                        x++;
                        [|x|].ToString();
                    }
                }
                """,
                out var semanticModel,
                out var methodBody);

            var flowAnalysis = VariableFlowAnalysis.RunAnalysis(
                methodBody,
                semanticModel,
                null,
                default);
            Assert.That(flowAnalysis, Is.Not.Null);

            var state = flowAnalysis.TryGetState(operation);
            Assert.That(state, Is.Not.Null);

            var path = VariableFlowAnalysis.BuildAccessPath(operation);
            Assert.That(path.ToString(), Is.EqualTo("x").IgnoreWhiteSpace);
            var value = state.Environment[path.Root] as ValueTypeValue;
            Assert.That(value, Is.Not.Null);
            Assert.That(value.Fields, Is.Empty);
            Assert.That(
                value.PossibleValues.Select(x => x.Operation?.Syntax.ToFullString()),
                Is.EquivalentTo(["x++"]).IgnoreWhiteSpace);
        }
        [Test]
        [Category(nameof(VariableFlowAnalysis.RunAnalysis))]
        [Category("Operator")]
        public void ShouldProcessUnaryOperatorAssignment()
        {
            var operation = Process("""
                using System;

                public class Test
                {
                    void Func()
                    {
                        var x = 1;
                        x = -x;
                        [|x|].ToString();
                    }
                }
                """,
                out var semanticModel,
                out var methodBody);

            var flowAnalysis = VariableFlowAnalysis.RunAnalysis(
                methodBody,
                semanticModel,
                null,
                default);
            Assert.That(flowAnalysis, Is.Not.Null);

            var state = flowAnalysis.TryGetState(operation);
            Assert.That(state, Is.Not.Null);

            var path = VariableFlowAnalysis.BuildAccessPath(operation);
            Assert.That(path.ToString(), Is.EqualTo("x").IgnoreWhiteSpace);
            var value = state.Environment[path.Root] as ValueTypeValue;
            Assert.That(value, Is.Not.Null);
            Assert.That(value.Fields, Is.Empty);
            Assert.That(
                value.PossibleValues.Select(x => x.Operation?.Syntax.ToFullString()),
                Is.EquivalentTo(["-x"]).IgnoreWhiteSpace);
        }
        [Test]
        [Category(nameof(VariableFlowAnalysis.RunAnalysis))]
        [Category("Operator")]
        public void ShouldProcessCompoundOperatorAssignment()
        {
            var operation = Process("""
                using System;

                public class Test
                {
                    void Func()
                    {
                        var x = 1;
                        x <<= 1;
                        [|x|].ToString();
                    }
                }
                """,
                out var semanticModel,
                out var methodBody);

            var flowAnalysis = VariableFlowAnalysis.RunAnalysis(
                methodBody,
                semanticModel,
                null,
                default);
            Assert.That(flowAnalysis, Is.Not.Null);

            var state = flowAnalysis.TryGetState(operation);
            Assert.That(state, Is.Not.Null);

            var path = VariableFlowAnalysis.BuildAccessPath(operation);
            Assert.That(path.ToString(), Is.EqualTo("x").IgnoreWhiteSpace);
            var value = state.Environment[path.Root] as ValueTypeValue;
            Assert.That(value, Is.Not.Null);
            Assert.That(value.Fields, Is.Empty);
            Assert.That(
                value.PossibleValues.Select(x => x.Operation?.Syntax.ToFullString()),
                Is.EquivalentTo([(string?)null]).IgnoreWhiteSpace);
        }
        [Test]
        [Category(nameof(VariableFlowAnalysis.RunAnalysis))]
        [Category("Operator")]
        public void ShouldProcessCoalesceOperatorAssignment()
        {
            var operations = ProcessMultiple("""
                using System;

                public class Test
                {
                    void Func()
                    {
                        int? x = null;
                        string? y = null;
                        x ??= 1;
                        y ??= "";
                        [|x|].ToString();
                        [|y|].ToString();
                    }
                }
                """,
                out var semanticModel,
                out var methodBody);

            var flowAnalysis = VariableFlowAnalysis.RunAnalysis(
                methodBody,
                semanticModel,
                null,
                default);
            Assert.That(flowAnalysis, Is.Not.Null);

            var operation1 = operations[0];
            var operation2 = operations[1];

            var state1 = flowAnalysis.TryGetState(operation1);
            Assert.That(state1, Is.Not.Null);
            var path1 = VariableFlowAnalysis.BuildAccessPath(operation1);
            Assert.That(path1.ToString(), Is.EqualTo("x").IgnoreWhiteSpace);

            var state2 = flowAnalysis.TryGetState(operation2);
            Assert.That(state2, Is.Not.Null);
            var path2 = VariableFlowAnalysis.BuildAccessPath(operation2);
            Assert.That(path2.ToString(), Is.EqualTo("y").IgnoreWhiteSpace);

            var value1 = state1.Environment[path1.Root] as ValueTypeValue;
            Assert.That(value1, Is.Not.Null);
            Assert.That(value1.Fields, Is.Empty);
            Assert.That(
                value1.PossibleValues.Select(x => x.Operation?.Syntax.ToFullString()),
                Is.EquivalentTo(["null", "1"]).IgnoreWhiteSpace);

            var value2 = state2.Environment[path2.Root] as ReferenceTypeValue;
            Assert.That(value2, Is.Not.Null);
            Assert.That(value2.Nodes.IsEmpty, Is.False);
            Assert.That(
                value2.Nodes.Select(x => state2.HeapStore[x].PossibleValue.Operation?.Syntax.ToFullString()),
                Is.EquivalentTo(["null", "\"\""]).IgnoreWhiteSpace);
        }



        [Test]
        [Category(nameof(VariableFlowAnalysis.RunAnalysis))]
        [Category("LocalFunction")]
        public void ShouldProcessLocalFunctionInvocation()
        {
            var operations = ProcessMultiple("""
                using System;

                public class Test
                {
                    void Func()
                    {
                        var y = 1;
                        var x = 1;
                        X();
                        [|x|].ToString();
                        [|y|].ToString();
                        void X()
                        {
                            var y = 2;
                            x = 2;
                        }
                    }

                }
                """,
                out var semanticModel,
                out var methodBody);

            var flowAnalysis = VariableFlowAnalysis.RunAnalysis(
                methodBody,
                semanticModel,
                null,
                default);
            Assert.That(flowAnalysis, Is.Not.Null);

            var operation1 = operations[0];
            var operation2 = operations[1];

            var state1 = flowAnalysis.TryGetState(operation1);
            Assert.That(state1, Is.Not.Null);
            var path1 = VariableFlowAnalysis.BuildAccessPath(operation1);
            Assert.That(path1.ToString(), Is.EqualTo("x").IgnoreWhiteSpace);

            var state2 = flowAnalysis.TryGetState(operation2);
            Assert.That(state2, Is.Not.Null);
            var path2 = VariableFlowAnalysis.BuildAccessPath(operation2);
            Assert.That(path2.ToString(), Is.EqualTo("y").IgnoreWhiteSpace);

            var value1 = state1.Environment[path1.Root] as ValueTypeValue;
            Assert.That(value1, Is.Not.Null);
            Assert.That(value1.Fields, Is.Empty);
            Assert.That(
                value1.PossibleValues.Select(x => x.Operation?.Syntax.ToFullString()),
                Is.EquivalentTo(["2"]).IgnoreWhiteSpace);

            var value2 = state2.Environment[path2.Root] as ValueTypeValue;
            Assert.That(value2, Is.Not.Null);
            Assert.That(value2.Fields, Is.Empty);
            Assert.That(
                value2.PossibleValues.Select(x => x.Operation?.Syntax.ToFullString()),
                Is.EquivalentTo(["1"]).IgnoreWhiteSpace);
        }
        [Test]
        [Category(nameof(VariableFlowAnalysis.RunAnalysis))]
        [Category("LocalFunction")]
        public void ShouldProcessLocalFunctionInvocationWithArgument()
        {
            var operations = ProcessMultiple("""
                using System;

                public class Test
                {
                    void Func()
                    {
                        var y = 1;
                        var x = 1;
                        X(x);
                        [|x|].ToString();
                        [|y|].ToString();
                        void X(int a)
                        {
                            if (a == 1)
                                y = 2;
                            else
                                y = 3;
                            x = 0;
                        }
                    }

                }
                """,
                out var semanticModel,
                out var methodBody);

            var flowAnalysis = VariableFlowAnalysis.RunAnalysis(
                methodBody,
                semanticModel,
                null,
                default);
            Assert.That(flowAnalysis, Is.Not.Null);

            var operation1 = operations[0];
            var operation2 = operations[1];

            var state1 = flowAnalysis.TryGetState(operation1);
            Assert.That(state1, Is.Not.Null);
            var path1 = VariableFlowAnalysis.BuildAccessPath(operation1);
            Assert.That(path1.ToString(), Is.EqualTo("x").IgnoreWhiteSpace);

            var state2 = flowAnalysis.TryGetState(operation2);
            Assert.That(state2, Is.Not.Null);
            var path2 = VariableFlowAnalysis.BuildAccessPath(operation2);
            Assert.That(path2.ToString(), Is.EqualTo("y").IgnoreWhiteSpace);

            var value1 = state1.Environment[path1.Root] as ValueTypeValue;
            Assert.That(value1, Is.Not.Null);
            Assert.That(value1.Fields, Is.Empty);
            Assert.That(
                value1.PossibleValues.Select(x => x.Operation?.Syntax.ToFullString()),
                Is.EquivalentTo(["0"]).IgnoreWhiteSpace);

            var value2 = state2.Environment[path2.Root] as ValueTypeValue;
            Assert.That(value2, Is.Not.Null);
            Assert.That(value2.Fields, Is.Empty);
            Assert.That(
                value2.PossibleValues.Select(x => x.Operation?.Syntax.ToFullString()),
                Is.EquivalentTo(["2"]).IgnoreWhiteSpace);
        }
        [Test]
        [Category(nameof(VariableFlowAnalysis.RunAnalysis))]
        [Category("LocalFunction")]
        [Ignore("TODO: How should this behave?")]
        public void ShouldProcessLocalLambdaInvocationPassedAsParameter()
        {
            var operations = ProcessMultiple("""
                using System;

                public class Test
                {
                    void Func()
                    {
                        var y = 1;
                        var x = 1;
                        X(() =>
                        {
                            var y = 2;
                            x = 2;
                        });
                        [|x|].ToString();
                        [|y|].ToString();
                    }
                    void X(Action x)
                    {
                        x.Invoke();
                    }
                }
                """,
                out var semanticModel,
                out var methodBody);

            var flowAnalysis = VariableFlowAnalysis.RunAnalysis(
                methodBody,
                semanticModel,
                null,
                default);
            Assert.That(flowAnalysis, Is.Not.Null);

            var operation1 = operations[0];
            var operation2 = operations[1];

            var state1 = flowAnalysis.TryGetState(operation1);
            Assert.That(state1, Is.Not.Null);
            var path1 = VariableFlowAnalysis.BuildAccessPath(operation1);
            Assert.That(path1.ToString(), Is.EqualTo("x").IgnoreWhiteSpace);

            var state2 = flowAnalysis.TryGetState(operation2);
            Assert.That(state2, Is.Not.Null);
            var path2 = VariableFlowAnalysis.BuildAccessPath(operation2);
            Assert.That(path2.ToString(), Is.EqualTo("y").IgnoreWhiteSpace);

            var value1 = state1.Environment[path1.Root] as ValueTypeValue;
            Assert.That(value1, Is.Not.Null);
            Assert.That(value1.Fields, Is.Empty);
            Assert.That(
                value1.PossibleValues.Select(x => x.Operation?.Syntax.ToFullString()),
                Is.EquivalentTo(["2"]).IgnoreWhiteSpace);

            var value2 = state2.Environment[path2.Root] as ValueTypeValue;
            Assert.That(value2, Is.Not.Null);
            Assert.That(value2.Fields, Is.Empty);
            Assert.That(
                value2.PossibleValues.Select(x => x.Operation?.Syntax.ToFullString()),
                Is.EquivalentTo(["1"]).IgnoreWhiteSpace);
        }


        [Test]
        [Category(nameof(VariableFlowAnalysis.RunAnalysis))]
        [Category("InstanceFunction")]
        public void ShouldNotKeepPossibleValueAfterInstanceMethodInvocation()
        {
            var operation = Process("""
                using System;

                public class Test
                {
                    int X { get; set; }
                    public void Func()
                    {
                        X = 1;
                        ResetX();
                        [|X|].ToString();
                    }
                    void ResetX()
                    {
                        X = 0;
                    }
                }
                """,
                out var semanticModel,
                out var methodBody);

            var flowAnalysis = VariableFlowAnalysis.RunAnalysis(
                methodBody,
                semanticModel,
                null,
                default);
            Assert.That(flowAnalysis, Is.Not.Null);

            var state = flowAnalysis.TryGetState(operation);
            Assert.That(state, Is.Not.Null);

            var path = VariableFlowAnalysis.BuildAccessPath(operation);
            Assert.That(path.ToString(), Is.EqualTo("this.X").IgnoreWhiteSpace);
            var value = state.Environment[path.Root] as ReferenceTypeValue;
            Assert.That(value, Is.Not.Null);
            Assert.That(value.Nodes.IsEmpty, Is.False);
            Assert.That(value.Nodes, Has.Count.EqualTo(1));

            var node = value.Nodes.First();
            var heapNode = state.HeapStore[node];
            Assert.That(
                heapNode.PossibleValue.Operation?.Syntax.ToFullString(),
                Is.EqualTo(null).IgnoreWhiteSpace);
            Assert.That(heapNode.Fields, Has.Count.EqualTo(1));

            var fieldValue = heapNode.Fields[path.Members[0]] as ValueTypeValue;
            Assert.That(fieldValue, Is.Not.Null);
            Assert.That(
                fieldValue.PossibleValues.Select(x => x.Operation?.Syntax.ToFullString()),
                Is.EquivalentTo([(string?)null]).IgnoreWhiteSpace);
        }
        [Test]
        [Category(nameof(VariableFlowAnalysis.RunAnalysis))]
        [Category("InstanceFunction")]
        public void ShouldKeepPossibleValueAfterPureInstanceMethodInvocation()
        {
            var operation = Process("""
                using System;
                using System.Diagnostics.Contracts;

                public class Test
                {
                    int X { get; set; }
                    public void Func()
                    {
                        X = 1;
                        ResetNothing();
                        [|X|].ToString();
                    }
                    [Pure]
                    void ResetNothing() { }
                }
                """,
                out var semanticModel,
                out var methodBody);

            var flowAnalysis = VariableFlowAnalysis.RunAnalysis(
                methodBody,
                semanticModel,
                null,
                default);
            Assert.That(flowAnalysis, Is.Not.Null);

            var state = flowAnalysis.TryGetState(operation);
            Assert.That(state, Is.Not.Null);

            var path = VariableFlowAnalysis.BuildAccessPath(operation);
            Assert.That(path.ToString(), Is.EqualTo("this.X").IgnoreWhiteSpace);
            var value = state.Environment[path.Root] as ReferenceTypeValue;
            Assert.That(value, Is.Not.Null);
            Assert.That(value.Nodes.IsEmpty, Is.False);
            Assert.That(value.Nodes, Has.Count.EqualTo(1));

            var node = value.Nodes.First();
            var heapNode = state.HeapStore[node];
            Assert.That(
                heapNode.PossibleValue.Operation?.Syntax.ToFullString(),
                Is.EqualTo(null).IgnoreWhiteSpace);
            Assert.That(heapNode.Fields, Has.Count.EqualTo(1));

            var fieldValue = heapNode.Fields[path.Members[0]] as ValueTypeValue;
            Assert.That(fieldValue, Is.Not.Null);
            Assert.That(
                fieldValue.PossibleValues.Select(x => x.Operation?.Syntax.ToFullString()),
                Is.EquivalentTo(["1"]).IgnoreWhiteSpace);
        }
        [Test]
        [Category(nameof(VariableFlowAnalysis.RunAnalysis))]
        [Category("InstanceFunction")]
        public void ShouldKeepPossibleValueAfterStaticMethodInvocation()
        {
            var operation = Process("""
                using System;
                using System.Diagnostics.Contracts;

                public class Test
                {
                    int X { get; set; }
                    public void Func()
                    {
                        X = 1;
                        Static();
                        [|X|].ToString();
                    }
                    static void Static() { }
                }
                """,
                out var semanticModel,
                out var methodBody);

            var flowAnalysis = VariableFlowAnalysis.RunAnalysis(
                methodBody,
                semanticModel,
                null,
                default);
            Assert.That(flowAnalysis, Is.Not.Null);

            var state = flowAnalysis.TryGetState(operation);
            Assert.That(state, Is.Not.Null);

            var path = VariableFlowAnalysis.BuildAccessPath(operation);
            Assert.That(path.ToString(), Is.EqualTo("this.X").IgnoreWhiteSpace);
            var value = state.Environment[path.Root] as ReferenceTypeValue;
            Assert.That(value, Is.Not.Null);
            Assert.That(value.Nodes.IsEmpty, Is.False);
            Assert.That(value.Nodes, Has.Count.EqualTo(1));

            var node = value.Nodes.First();
            var heapNode = state.HeapStore[node];
            Assert.That(
                heapNode.PossibleValue.Operation?.Syntax.ToFullString(),
                Is.EqualTo(null).IgnoreWhiteSpace);
            Assert.That(heapNode.Fields, Has.Count.EqualTo(1));

            var fieldValue = heapNode.Fields[path.Members[0]] as ValueTypeValue;
            Assert.That(fieldValue, Is.Not.Null);
            Assert.That(
                fieldValue.PossibleValues.Select(x => x.Operation?.Syntax.ToFullString()),
                Is.EquivalentTo(["1"]).IgnoreWhiteSpace);
        }
        [Test]
        [Category(nameof(VariableFlowAnalysis.RunAnalysis))]
        [Category("InstanceFunction")]
        public void ShouldNotKeepPossibleValueAfterDerivedInstanceInvocation()
        {
            var operation = Process("""
                using System;

                public class TestBase
                {
                    public int X { get; set; }
                }

                public class Test : TestBase
                {
                    public void Func()
                    {
                        X = 1;
                        ResetX();
                        [|X|].ToString();
                    }
                    void ResetX()
                    {
                        X = 0;
                    }
                }
                """,
                out var semanticModel,
                out var methodBody);

            var flowAnalysis = VariableFlowAnalysis.RunAnalysis(
                 methodBody,
                 semanticModel,
                 null,
                 default);
            Assert.That(flowAnalysis, Is.Not.Null);

            var state = flowAnalysis.TryGetState(operation);
            Assert.That(state, Is.Not.Null);

            var path = VariableFlowAnalysis.BuildAccessPath(operation);
            Assert.That(path.ToString(), Is.EqualTo("this.X").IgnoreWhiteSpace);
            var value = state.Environment[path.Root] as ReferenceTypeValue;
            Assert.That(value, Is.Not.Null);
            Assert.That(value.Nodes.IsEmpty, Is.False);
            Assert.That(value.Nodes, Has.Count.EqualTo(1));

            var node = value.Nodes.First();
            var heapNode = state.HeapStore[node];
            Assert.That(
                heapNode.PossibleValue.Operation?.Syntax.ToFullString(),
                Is.EqualTo(null).IgnoreWhiteSpace);
            Assert.That(heapNode.Fields, Has.Count.EqualTo(1));

            var fieldValue = heapNode.Fields[path.Members[0]] as ValueTypeValue;
            Assert.That(fieldValue, Is.Not.Null);
            Assert.That(
                fieldValue.PossibleValues.Select(x => x.Operation?.Syntax.ToFullString()),
                Is.EquivalentTo([(string?)null]).IgnoreWhiteSpace);
        }
        [Test]
        [Category(nameof(VariableFlowAnalysis.RunAnalysis))]
        [Category("InstanceFunction")]
        public void ShouldNotKeepPossibleValueAfterThisPassedInvocation()
        {
            var operation = Process("""
                using System;

                public class Test
                {
                    public int X;
                    public void Func()
                    {
                        X = 1;
                        ResetX(this);
                        [|X|].ToString();

                    }
                    static void ResetX(Test test)
                    {
                        test.X = 0;
                    }
                }
                """,
                out var semanticModel,
                out var methodBody);

            var flowAnalysis = VariableFlowAnalysis.RunAnalysis(
                 methodBody,
                 semanticModel,
                 null,
                 default);
            Assert.That(flowAnalysis, Is.Not.Null);

            var state = flowAnalysis.TryGetState(operation);
            Assert.That(state, Is.Not.Null);

            var path = VariableFlowAnalysis.BuildAccessPath(operation);
            Assert.That(path.ToString(), Is.EqualTo("this.X").IgnoreWhiteSpace);
            var value = state.Environment[path.Root] as ReferenceTypeValue;
            Assert.That(value, Is.Not.Null);
            Assert.That(value.Nodes.IsEmpty, Is.False);
            Assert.That(value.Nodes, Has.Count.EqualTo(1));

            var node = value.Nodes.First();
            var heapNode = state.HeapStore[node];
            Assert.That(
                heapNode.PossibleValue.Operation?.Syntax.ToFullString(),
                Is.EqualTo(null).IgnoreWhiteSpace);
            Assert.That(heapNode.Fields, Has.Count.EqualTo(1));

            var fieldValue = heapNode.Fields[path.Members[0]] as ValueTypeValue;
            Assert.That(fieldValue, Is.Not.Null);
            Assert.That(
                fieldValue.PossibleValues.Select(x => x.Operation?.Syntax.ToFullString()),
                Is.EquivalentTo([(string?)null]).IgnoreWhiteSpace);
        }

        [Test]
        [Category(nameof(VariableFlowAnalysis.RunAnalysis))]
        [Category("Special")]
        public void ShouldProcessDiscardAssignment()
        {
            var operation = Process("""
                using System;

                public class Test
                {
                    public void Func()
                    {
                        int x = 1;
                        _ = x = 2;
                        [|x|].ToString();
                    }
                }
                """,
                out var semanticModel,
                out var methodBody);

            var flowAnalysis = VariableFlowAnalysis.RunAnalysis(
                 methodBody,
                 semanticModel,
                 null,
                 default);
            Assert.That(flowAnalysis, Is.Not.Null);

            var state = flowAnalysis.TryGetState(operation);
            Assert.That(state, Is.Not.Null);

            var path = VariableFlowAnalysis.BuildAccessPath(operation);
            Assert.That(path.ToString(), Is.EqualTo("x").IgnoreWhiteSpace);
            var value = state.Environment[path.Root] as ValueTypeValue;
            Assert.That(value, Is.Not.Null);
            Assert.That(value.Fields, Is.Empty);
            Assert.That(
                value.PossibleValues.Select(x => x.Operation?.Syntax.ToFullString()),
                Is.EquivalentTo(["2"]).IgnoreWhiteSpace);
        }
        [Test]
        [Category(nameof(VariableFlowAnalysis.RunAnalysis))]
        [Category("Special")]
        public void ShouldProcessPatternMatching()
        {
            var operations = ProcessMultiple("""
                using System;

                public class Test
                {
                    public void Func()
                    {
                        int x = 1;
                        var y = x is > 10;
                        var z = x is int;
                        [|y|].ToString();
                        [|z|].ToString();
                    }
                }
                """,
                out var semanticModel,
                out var methodBody);

            var flowAnalysis = VariableFlowAnalysis.RunAnalysis(
                 methodBody,
                 semanticModel,
                 null,
                 default);
            Assert.That(flowAnalysis, Is.Not.Null);

            var operation1 = operations[0];
            var operation2 = operations[1];

            var state1 = flowAnalysis.TryGetState(operation1);
            Assert.That(state1, Is.Not.Null);
            var path1 = VariableFlowAnalysis.BuildAccessPath(operation1);
            Assert.That(path1.ToString(), Is.EqualTo("y").IgnoreWhiteSpace);

            var state2 = flowAnalysis.TryGetState(operation2);
            Assert.That(state2, Is.Not.Null);
            var path2 = VariableFlowAnalysis.BuildAccessPath(operation2);
            Assert.That(path2.ToString(), Is.EqualTo("z").IgnoreWhiteSpace);

            var value1 = state1.Environment[path1.Root] as ValueTypeValue;
            Assert.That(value1, Is.Not.Null);
            Assert.That(value1.Fields, Is.Empty);
            Assert.That(
                value1.PossibleValues.Select(x => x.Operation?.Syntax.ToFullString()),
                Is.EquivalentTo(["x is > 10"]).IgnoreWhiteSpace);

            var value2 = state2.Environment[path2.Root] as ValueTypeValue;
            Assert.That(value2, Is.Not.Null);
            Assert.That(value2.Fields, Is.Empty);
            Assert.That(
                value2.PossibleValues.Select(x => x.Operation?.Syntax.ToFullString()),
                Is.EquivalentTo(["x is int"]).IgnoreWhiteSpace);
        }
        [Test]
        [Category(nameof(VariableFlowAnalysis.RunAnalysis))]
        [Category("Special")]
        public void ShouldProcessTypeOf()
        {
            var operation = Process("""
                using System;

                public class Test
                {
                    public void Func()
                    {
                        var x = typeof(int);
                        [|x|].ToString();
                    }
                }
                """,
                out var semanticModel,
                out var methodBody);

            var flowAnalysis = VariableFlowAnalysis.RunAnalysis(
                 methodBody,
                 semanticModel,
                 null,
                 default);
            Assert.That(flowAnalysis, Is.Not.Null);

            var state = flowAnalysis.TryGetState(operation);
            Assert.That(state, Is.Not.Null);

            var path = VariableFlowAnalysis.BuildAccessPath(operation);
            Assert.That(path.ToString(), Is.EqualTo("x").IgnoreWhiteSpace);
            var value = state.Environment[path.Root] as ReferenceTypeValue;
            Assert.That(value, Is.Not.Null);
            Assert.That(value.Nodes.IsEmpty, Is.False);
            Assert.That(
                value.Nodes.Select(x => state.HeapStore[x].PossibleValue.Operation?.Syntax.ToFullString()),
                Is.EquivalentTo(["typeof(int)"]).IgnoreWhiteSpace);
        }
        [Test]
        [Category(nameof(VariableFlowAnalysis.RunAnalysis))]
        [Category("Special")]
        public void ShouldProcessNameOf()
        {
            var operation = Process("""
                using System;

                public class Test
                {
                    public void Func()
                    {
                        var x = nameof(Test);
                        [|x|].ToString();
                    }
                }
                """,
                out var semanticModel,
                out var methodBody);

            var flowAnalysis = VariableFlowAnalysis.RunAnalysis(
                 methodBody,
                 semanticModel,
                 null,
                 default);
            Assert.That(flowAnalysis, Is.Not.Null);

            var state = flowAnalysis.TryGetState(operation);
            Assert.That(state, Is.Not.Null);

            var path = VariableFlowAnalysis.BuildAccessPath(operation);
            Assert.That(path.ToString(), Is.EqualTo("x").IgnoreWhiteSpace);
            var value = state.Environment[path.Root] as ReferenceTypeValue;
            Assert.That(value, Is.Not.Null);
            Assert.That(value.Nodes.IsEmpty, Is.False);
            Assert.That(
                value.Nodes.Select(x => state.HeapStore[x].PossibleValue.Operation?.Syntax.ToFullString()),
                Is.EquivalentTo(["nameof(Test)"]).IgnoreWhiteSpace);
        }
        [Test]
        [Category(nameof(VariableFlowAnalysis.RunAnalysis))]
        [Category("Special")]
        public void ShouldProcessSizeOf()
        {
            var operation = Process("""
                using System;

                public class Test
                {
                    public void Func()
                    {
                        var x = sizeof(int);
                        [|x|].ToString();
                    }
                }
                """,
                out var semanticModel,
                out var methodBody);

            var flowAnalysis = VariableFlowAnalysis.RunAnalysis(
                 methodBody,
                 semanticModel,
                 null,
                 default);
            Assert.That(flowAnalysis, Is.Not.Null);

            var state = flowAnalysis.TryGetState(operation);
            Assert.That(state, Is.Not.Null);

            var path = VariableFlowAnalysis.BuildAccessPath(operation);
            Assert.That(path.ToString(), Is.EqualTo("x").IgnoreWhiteSpace);
            var value = state.Environment[path.Root] as ValueTypeValue;
            Assert.That(value, Is.Not.Null);
            Assert.That(value.Fields, Is.Empty);
            Assert.That(
                value.PossibleValues.Select(x => x.Operation?.Syntax.ToFullString()),
                Is.EquivalentTo(["sizeof(int)"]).IgnoreWhiteSpace);
        }









        [Test]
        [Category(nameof(VariableFlowAnalysis.RunAnalysis))]
        [Category("Complex")]
        [Description("An AI-generated method that incorporates a wide variety of syntactic constructs. It is primarily intended for testing whether the parser can process everything.")]
        public void ShouldProcessAllCombined1()
        {
            var operations = ProcessMultiple("""
                using System;
                using System.Collections.Generic;
                using System.Threading.Tasks;

                public class Test
                {
                    class Nested
                    {
                        public int X { get; set; }
                        public int Y { get; set; }
                        public Nested N { get; set; }
                    }
                    public int AllCombined(
                        int regularParam,
                        ref int refParam,
                        out string outParam,
                        in double inParam,
                        params object[] paramsArray)
                    {
                        // 1. Initialization, Locals, Constants, and Tuples
                        outParam = "Initialized";
                        const int constLocal = 42;
                        var inferredLocal = 100;
                        int explicitLocal = 10;
                        (int x, string y) tupleLocal = (1, "test");
                        Span<int> stackAllocSpan = stackalloc int[3] { 1, 2, 3 };
                        dynamic dynamicLocal = 10.5;

                        // 2. Checked / Unchecked & Unsafe / Fixed Statements
                        checked
                        { explicitLocal++; }
                        unchecked
                        { explicitLocal--; }

                        int rawValue = 10;
                        //int* ptr = &rawValue;
                        //fixed (int* fixedPtr = &stackAllocSpan[0])
                        //{
                        //    *fixedPtr = 5;
                        //}

                        // 3. Collection Expressions & Spreads (C# 12+)
                        int[] firstList = [1, 2];
                        int[] combinedList = [.. firstList, 3, 4, .. stackAllocSpan];
                        int[,] multiDimensional = new int[3, 3];

                        // 4. Arithmetic, Bitwise, Logical, and Null-Coalescing Operators
                        int mathResult = +explicitLocal - constLocal * 2 / 1 % 3;
                        int bitwiseResult = (1 << 2) & 3 | 5 ^ ~0;
                        bool logicResult = true && false || !true;
                        string nullCoalesce = null ?? "default";
                        string nullAssign = null;
                        nullAssign ??= "assigned";
                        int ternary = (mathResult > 0) ? 1 : 0;

                        // 5. Ranges and Indices
                        int[] rangeTest = [10, 20, 30, 40, 50];
                        int lastElement = rangeTest[^1];
                        var subRange = rangeTest[1..3];
                        rangeTest[0] = 1;
                        multiDimensional[0,1] = multiDimensional[2,0];
                        var nestedArray = new Nested[3];
                        nestedArray[0].Y = nestedArray[1].X;
                        var nestedArrayElement = nestedArray[^1].N.X;
                        Dictionary<string, string> dict = new Dictionary<string, string>();
                        dict["x"] = "X";
                        var dictElement = dict["x"];

                        // 6. Using Declarations and Lock Statements
                        using var disposableResource = new System.IO.MemoryStream();
                        lock (disposableResource)
                        {
                            disposableResource.Write([1, 2, 3]);
                        }

                        // 7. Control Flow: If, Switch Statement, and Switch Expression
                        if (inferredLocal > 50)
                        {
                            inferredLocal += 1;
                        }
                        else if (inferredLocal == 50)
                        {
                            inferredLocal = 0;
                        }
                        else
                        {
                            inferredLocal -= 1;
                        }

                        switch (explicitLocal)
                        {
                            case 0:
                                goto TargetLabel;
                            case 1 when dynamicLocal > 0:
                                break;
                            default:
                                break;
                        }

                        string switchExprResult = explicitLocal switch
                        {
                            > 5 => "Large",
                            <= 5 and not 0 => "Small",
                            _ => "Zero"
                        };

                        // 8. Pattern Matching (Property, Positional, Relational, List, Type)
                        object patternObj = "Hello Roslyn";
                        if (patternObj is string { Length: > 5 } strVal)
                        {
                            // Matched property pattern
                        }

                        if (tupleLocal is (1, var nameVal))
                        {
                            // Matched positional/tuple pattern
                        }

                        if (combinedList is [1, .., > 2])
                        {
                            // Matched list pattern
                        }

                        // 9. Loops: For, Foreach, While, Do-While
                        for (int i = 0; i < 2; i++)
                        {
                            if (i == 1)
                                continue;
                            break;
                        }

                        foreach (var item in combinedList)
                        {
                            if (item == 3)
                                goto breakLabel;
                        }
                    breakLabel:

                        int whileCounter = 0;
                        while (whileCounter < 1)
                        {
                            whileCounter++;
                        }

                        do
                        {
                            whileCounter--;
                        } while (whileCounter > 0);

                        // 10. Exception Handling: Try, Catch with Filters, Finally
                        try
                        {
                            throw new InvalidOperationException("Demo exception");
                        }
                        catch (ArgumentNullException ex) when (ex.ParamName != null)
                        {
                            throw;
                        }
                        catch (Exception ex)
                        {
                            Console.WriteLine(ex.Message);
                        }
                        finally
                        {
                            refParam++;
                        }

                        // 11. Anonymous Functions & Local Functions
                        Func<int, int> anonymousMethod = delegate (int val)
                        {
                            return val * 2;
                        };
                        Func<int, int> lambdaExpr = val => val * 3;

                        static int InnerLocalFunction(int a) => a + 10;
                        int localFuncResult = InnerLocalFunction(5);

                        mathResult = mathResult + [|localFuncResult|];
                    TargetLabel:
                        return [|mathResult|];
                    }
                }
                """,
                out var semanticModel,
                out var methodBody);

            var flowAnalysis = VariableFlowAnalysis.RunAnalysis(
                methodBody,
                semanticModel,
                null,
                default);
            Assert.That(flowAnalysis, Is.Not.Null);

            var operation1 = operations[0];
            var operation2 = operations[1];

            var state1 = flowAnalysis.TryGetState(operation1);
            Assert.That(state1, Is.Not.Null);
            var path1 = VariableFlowAnalysis.BuildAccessPath(operation1);
            Assert.That(path1.ToString(), Is.EqualTo("localFuncResult").IgnoreWhiteSpace);

            var state2 = flowAnalysis.TryGetState(operation2);
            Assert.That(state2, Is.Not.Null);
            var path2 = VariableFlowAnalysis.BuildAccessPath(operation2);
            Assert.That(path2.ToString(), Is.EqualTo("mathResult").IgnoreWhiteSpace);

            var value1 = state1.Environment[path1.Root] as ValueTypeValue;
            Assert.That(value1, Is.Not.Null);
            Assert.That(value1.Fields, Is.Empty);
            Assert.That(
                value1.PossibleValues.Select(x => x.Operation?.Syntax.ToFullString()),
                Is.EquivalentTo(["InnerLocalFunction(5)"]).IgnoreWhiteSpace);

            var value2 = state2.Environment[path2.Root] as ValueTypeValue;
            Assert.That(value2, Is.Not.Null);
            Assert.That(value2.Fields, Is.Empty);
            Assert.That(
                value2.PossibleValues.Select(x => x.Operation?.Syntax.ToFullString()),
                Is.EquivalentTo([
                    "+explicitLocal - constLocal * 2 / 1 % 3",
                    "mathResult + localFuncResult"
                    ]).IgnoreWhiteSpace);

        }
        [Test]
        [Category(nameof(VariableFlowAnalysis.RunAnalysis))]
        [Category("Complex")]
        [Description("An AI-generated method that incorporates a wide variety of syntactic constructs. It is primarily intended for testing whether the parser can process everything.")]
        public void ShouldProcessAllCombined2()
        {
            var operations = ProcessMultiple("""
                using System;
                using System.Collections.Generic;
                using System.IO;
                using System.Threading;
                using System.Threading.Tasks;
                using System.Runtime.CompilerServices;

                public class Test
                {
                    public static void AllCombined<T>(T? input = default, params T[] items)
                        where T : class
                    {
                        // Variables, constants, declarations, nullable, tuples
                        const int Constant = 42;
                        var inferred = "Hello";
                        string explicitlyTyped = "World";
                        dynamic dynamicValue = 123;
                        object boxed = Constant;
                        int? nullable = null;
                        T? genericValue = input;

                        (int Number, string Text) tuple = (1, "One");
                        var (tupleNumber, tupleText) = tuple;

                        int[] array = [1, 2, 3];
                        Span<int> span = stackalloc int[] { 4, 5, 6 };
                        ReadOnlySpan<char> chars = "Span";

                        // Arithmetic, bitwise, logical, comparison, assignment operators
                        int x = 10, y = 20;
                        x += y;
                        x -= y;
                        x *= y;
                        x /= y;
                        x %= y;
                        x &= y;
                        x |= y;
                        x ^= y;
                        x <<= 1;
                        x >>= 1;
                        x >>>= 1;
                        x++;
                        x--;
                        ++x;
                        --x;

                        bool b = true;
                        b &= false;
                        b |= true;
                        b ^= false;

                        int result = x + y - 1 * 2 / 1 % 3;
                        result = (x << 2) | (y >> 1);
                        result = x ^ y;
                        result = x & y;
                        result = x | y;
                        result = ~x;
                        result = -x;
                        result = +x;

                        bool comparison = x == y || x != y || x < y || x > y || x <= y || x >= y;
                        bool logical = b && comparison || !b;
                        bool nullCheck = input is not null;
                        bool conditional = nullCheck ? true : false;

                        int? nullCoalescing = nullable ?? 5;
                        nullable ??= 10;
                        string nullConditional = input?.ToString() ?? "null";
                        int safeLength = nullConditional?.Length ?? 0;

                        // Type conversions, casts, checked and unchecked
                        long converted = (long)x;
                        int narrowed = unchecked((int)converted);
                        int checkedValue = checked(x + y);
                        int uncheckedValue = unchecked(x * y);

                        // Conditional access, invocation, indexers, ranges
                        string text = "abcdef";
                        char first = text[0];
                        char last = text[^1];
                        string sliced = text[1..^1];
                        string prefix = text[..3];
                        string suffix = text[3..];

                        int[] slicedArray = array[1..];
                        int[] indexedArray = array[^1..];

                        // Object creation, collection expressions, initializers
                        var list = new List<int> { 1, 2, 3 };
                        var dictionary = new Dictionary<string, int>
                        {
                            ["one"] = 1,
                            ["two"] = 2
                        };

                        var set = new HashSet<int> { 1, 2, 3 };
                        var objectArray = new object[] { "string", 123, true };

                        var collectionExpression = new int[] { 1, 2, 3 };
                        int[] collectionExpression2 = [4, 5, 6];
                        List<int> collectionExpression3 = [7, 8, 9];

                        var anonymous = new { Name = "Anonymous", Value = 10 };

                        // Pattern matching
                        object patternValue = 42;

                        bool isInteger = patternValue is int;
                        bool isNotInteger = patternValue is not int;
                        bool isPositive = patternValue is > 0;
                        bool isInRange = patternValue is > 0 and < 100;
                        bool isNull = patternValue is null;
                        bool isNotNull = patternValue is not null;
                        bool isIntOrString = patternValue is int or string;
                        bool hasValue = patternValue is { };
                        bool matchesPropertyPattern = patternValue is { };

                        // Switch statement
                        int switchResult = 0;

                        switch (patternValue)
                        {
                            case null:
                                switchResult = -1;
                                break;

                            case int n when n > 10:
                                switchResult = n;
                                break;

                            case int n:
                                switchResult = n;
                                break;

                            case string s:
                                switchResult = s.Length;
                                break;

                            case { }:
                                switchResult = 1;
                                break;

                            default:
                                switchResult = 0;
                                break;
                        }

                        // Switch expression
                        string patternSwitch = patternValue switch
                        {
                            null => "Null",
                            int n when n > 0 => "Positive",
                            int n => $"Integer: {n}",
                            string s => s,
                            _ => "Unknown"
                        };

                        // If / else-if / else
                        int branchResult = x > 0 ? 1 : x < 0 ? -1 : 0;

                        if (x > 0)
                        {
                            branchResult = 1;
                        }
                        else if (x < 0)
                        {
                            branchResult = -1;
                        }
                        else
                        {
                            branchResult = 0;
                        }

                        // Switch statement with goto
                        int gotoSwitchResult = 0;

                        switch (x)
                        {
                            case 0:
                                gotoSwitchResult = 0;
                                break;

                            case 1:
                                goto case 0;

                            default:
                                gotoSwitchResult = -1;
                                goto default;
                        }

                        // Loops with conditional branches
                        int loopResult = 0;

                        for (int i = 0; i < 10; i++)
                        {
                            if (i == 2)
                            {
                                loopResult += 2;
                                continue;
                            }

                            if (i == 5)
                            {
                                loopResult = -1;
                                break;
                            }

                            loopResult += i;
                        }

                        // Foreach
                        int foreachResult = 0;

                        foreach (var item in items)
                        {
                            if (item is not null)
                            {
                                foreachResult++;
                            }
                        }

                        // While
                        int whileResult = 0;

                        while (x > 0)
                        {
                            whileResult += x;
                            x--;
                        }

                        // Do-while
                        int doWhileResult = 0;

                        do
                        {
                            doWhileResult += y;
                            y--;
                        } while (y > 0);

                        // Local functions: static, regular, expression-bodied, generic
                        int LocalFunction(int value) => value * 2;

                        static int StaticLocalFunction(int value) => value + 1;

                        TOutput GenericLocalFunction<TOutput>(TOutput value)
                            => value;

                        void VoidLocalFunction()
                        {
                            Console.WriteLine("Void local function");
                        }

                        // Ref returns and ref locals (illustrative)
                        int localRefValue = 10;
                        ref int localRef = ref localRefValue;
                        localRef += 1;

                        // Lambdas, anonymous functions, delegates
                        Func<int, int> lambda = value => value * 2;
                        Func<int, int, int> multiLambda = (a, c) => a + c;
                        Action action = () => Console.WriteLine("Action");
                        Predicate<int> predicate = value => value > 0;

                        Func<int, int> blockLambda = value =>
                        {
                            var temp = value * 2;
                            return temp;
                        };

                        Func<int, int> staticLambda = static value => value + 1;

                        // Events (subscription syntax)
                        EventHandler handler = (sender, args) => Console.WriteLine("Event");
                        //eventSource.SomeEvent += handler;
                        //eventSource.SomeEvent -= handler;

                        // Exception handling
                        try
                        {
                            throw new InvalidOperationException("Example");
                        }
                        catch (InvalidOperationException ex)
                        {
                            Console.WriteLine(ex.Message);
                        }
                        catch (Exception ex) when (ex is not ArgumentException)
                        {
                            Console.WriteLine(ex);
                        }
                        finally
                        {
                            Console.WriteLine("Finally");
                        }

                        // Using declarations and using statements
                        using var disposable = new MemoryStream();

                        using (var anotherDisposable = new MemoryStream())
                        {
                            anotherDisposable.WriteByte(1);
                        }

                        // Lock
                        object sync = new();
                        lock (sync)
                        {
                            Console.WriteLine("Locked");
                        }

                        // Unsafe / pointer syntax (requires unsafe context)
                        // unsafe
                        // {
                        //     int* pointer = &localRefValue;
                        //     *pointer = 100;
                        // }

                        // Local async function
                        async Task<int> AsyncLocalFunction()
                        {
                            await Task.Delay(1);
                            return 42;
                        }

                        async Task AsyncVoidLikeFunction()
                        {
                            await Task.Yield();
                        }

                        async Task<int> AsyncWithConfigureAwait()
                        {
                            await Task.Delay(1).ConfigureAwait(false);
                            return 1;
                        }

                        // Local iterator function
                        IEnumerable<int> IteratorLocalFunction()
                        {
                            yield return 1;
                            yield return 2;
                            yield break;
                        }

                        // Async iterator local function
                        async IAsyncEnumerable<int> AsyncIteratorLocalFunction()
                        {
                            await Task.Yield();
                            yield return 1;
                            await Task.Yield();
                            yield return 2;
                        }

                        // Async iterator with cancellation token
                        async IAsyncEnumerable<int> AsyncIteratorWithCancellation(
                            [EnumeratorCancellation] CancellationToken cancellationToken = default)
                        {
                            await Task.Delay(1, cancellationToken);
                            yield return 1;
                        }

                        // Await foreach
                        async Task ConsumeAsyncEnumerable()
                        {
                            await foreach (var value in AsyncIteratorLocalFunction())
                            {
                                Console.WriteLine(value);
                            }
                        }

                        // Await using
                        async Task AwaitUsingFunction()
                        {
                            await using var resource = new AsyncDisposableExample();
                        }

                        // Await foreach with cancellation
                        async Task AwaitForeachCancellation(CancellationToken cancellationToken)
                        {
                            await foreach (
                                var value in AsyncIteratorWithCancellation(cancellationToken)
                                    .WithCancellation(cancellationToken))
                            {
                                Console.WriteLine(value);
                            }
                        }

                        // Local functions calling each other
                        void RecursiveFunction(int depth)
                        {
                            if (depth <= 0)
                                return;

                            RecursiveFunction(depth - 1);
                        }

                        // Expression-bodied local function with conditional
                        int ConditionalFunction(int value) => value switch
                        {
                            < 0 => -1,
                            0 => 0,
                            > 0 => 1
                        };

                        // Tuple return local function
                        (int, string) TupleFunction() => (1, "Tuple");

                        // Function with ref parameter
                        void RefFunction(ref int value) => value++;

                        // Function with out parameter
                        void OutFunction(out int value) => value = 10;

                        // Function with in parameter
                        void InFunction(in int value) => Console.WriteLine(value);

                        // Function with params
                        void ParamsFunction(params int[] values) => Console.WriteLine(values.Length);

                        // Function with optional parameters
                        void OptionalFunction(int value = 10) => Console.WriteLine(value);

                        // Named arguments
                        OptionalFunction(value: 20);

                        // Local function invocation
                        int doubled = LocalFunction(10);
                        int incremented = StaticLocalFunction(10);
                        int generic = GenericLocalFunction(10);
                        VoidLocalFunction();

                        int asyncResult = AsyncLocalFunction().GetAwaiter().GetResult();
                        AsyncVoidLikeFunction().GetAwaiter().GetResult();
                        AsyncWithConfigureAwait().GetAwaiter().GetResult();

                        foreach (var iteratorValue in IteratorLocalFunction())
                        {
                            Console.WriteLine(iteratorValue);
                        }

                        RecursiveFunction(5);

                        // Discards
                        _ = LocalFunction(10);
                        //_ = tuple.Item1;
                        //_ = tupleText;

                        // nameof, typeof, default, sizeof
                        string name = nameof(AllCombined);
                        Type type = typeof(T);
                        T defaultValue = default!;
                        int size = sizeof(int);

                        // Conditional compilation directives
                    #if DEBUG
                        Console.WriteLine("Debug");
                    #else
                        Console.WriteLine("Release");
                    #endif

                        [|switchResult|].ToString();
                        [|patternSwitch|].ToString();
                        // Return
                        return;
                    }

                    // Example supporting type required for await using
                    private sealed class AsyncDisposableExample : IAsyncDisposable
                    {
                        public ValueTask DisposeAsync() => ValueTask.CompletedTask;
                    }
                }
                """,
                out var semanticModel,
                out var methodBody);

            var flowAnalysis = VariableFlowAnalysis.RunAnalysis(
                methodBody,
                semanticModel,
                null,
                default);
            Assert.That(flowAnalysis, Is.Not.Null);

            var operation1 = operations[0];
            var operation2 = operations[1];

            var state1 = flowAnalysis.TryGetState(operation1);
            Assert.That(state1, Is.Not.Null);
            var path1 = VariableFlowAnalysis.BuildAccessPath(operation1);
            Assert.That(path1.ToString(), Is.EqualTo("switchResult").IgnoreWhiteSpace);

            var state2 = flowAnalysis.TryGetState(operation2);
            Assert.That(state2, Is.Not.Null);
            var path2 = VariableFlowAnalysis.BuildAccessPath(operation2);
            Assert.That(path2.ToString(), Is.EqualTo("patternSwitch").IgnoreWhiteSpace);

            var value1 = state1.Environment[path1.Root] as ValueTypeValue;
            Assert.That(value1, Is.Not.Null);
            Assert.That(value1.Fields, Is.Empty);
            Assert.That(
                value1.PossibleValues.Select(x => x.Operation?.Syntax.ToFullString()),
                Is.EquivalentTo(["-1", "int n", "int n", "s.Length", "1", "0"]).IgnoreWhiteSpace);

            var value2 = state2.Environment[path2.Root] as ReferenceTypeValue;
            Assert.That(value2, Is.Not.Null);
            Assert.That(value2.Nodes.IsEmpty, Is.False);
            Assert.That(
                value2.Nodes.Select(x => state2.HeapStore[x].PossibleValue.Operation?.Syntax.ToFullString()),
                Is.EquivalentTo(["\"Null\"", "\"Positive\"", "$\"Integer: {n}\"", "s", "\"Unknown\""]).IgnoreWhiteSpace);
        }

    }

}
