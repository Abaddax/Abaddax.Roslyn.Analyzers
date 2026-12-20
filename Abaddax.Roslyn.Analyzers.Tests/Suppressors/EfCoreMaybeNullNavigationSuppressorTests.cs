using Abaddax.Roslyn.Analyzers.Attributes;
using Abaddax.Roslyn.Analyzers.Suppressors;
using Abaddax.Roslyn.Analyzers.Tests.Common;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.Testing;
using Microsoft.EntityFrameworkCore;
using NUnit.Framework;

namespace Abaddax.Roslyn.Analyzers.Tests.Suppressors
{
    public sealed class EfCoreMaybeNullNavigationSuppressorTests
        : SuppressorTestBase<EfCoreMaybeNullNavigationSuppressor>
    {
        protected override void SetupTestState(SolutionState state)
        {
            state.Sources.Add("""
                global using System;
                global using System.Collections;
                global using System.Collections.Generic;
                global using System.Diagnostics.CodeAnalysis;
                global using System.Linq;
                global using System.Linq.Expressions;
                global using System.Threading;
                global using System.Threading.Tasks;
                global using Microsoft.EntityFrameworkCore;
                global using Microsoft.EntityFrameworkCore.Query;
                """);
            state.Sources.Add(
                """
                #nullable enable

                namespace TestNamespace
                {
                    public class TestContext : DbContext
                    {
                        public class TestEntity
                        {
                            [MaybeNull]
                            public TestEntity Mother { get; set; }
                            [MaybeNull]
                            public TestEntity Father { get; set; }
                            public List<TestEntity> Childs { get; set; } = new();
                        }
                        public DbSet<TestEntity> Persons { get; set; } = null!;
                    }
                }
                """);
            state.AnalyzerConfigFiles.Add(("/.editorconfig",
                    $"""
                    root = true

                    [*.cs]
                    dotnet_code_quality.{AnalyzerIdentifiers.EfCoreDereferencePossibleNullReferenceSuppression}.enabled = true

                    [*.cs]
                    dotnet_diagnostic.CS1591.severity = none
                    dotnet_diagnostic.CS8019.severity = none
                    """));
            state.AdditionalReferences.Add(MetadataReference.CreateFromFile(typeof(DbContext).Assembly.Location));
            state.AdditionalReferences.Add(MetadataReference.CreateFromFile(typeof(EfCorePropertyIncludedAttribute).Assembly.Location));
            base.SetupTestState(state);
        }

        [Test]
        public async Task ShouldSuppressIfIncluded()
        {
            var source =
                """
                #nullable enable

                namespace TestNamespace
                {
                    public class Test
                    {
                        public void Func()
                        {
                            var db = new TestContext();

                            var p = db.Persons
                                .Include(x => x.Mother)
                                .First();

                            var m = {|#0:p.Mother|}.ToString();
                        }
                    }
                }
                """;
            await VerifySuppressorAsync(source,
                DiagnosticResult.CompilerWarning("CS8602")
                    .WithLocation(0)
                    .WithIsSuppressed(true)
                );
        }
        [Test]
        public async Task ShouldSuppressIfIncludedAsync()
        {
            var source =
                """
                #nullable enable

                namespace TestNamespace
                {
                    public class Test
                    {
                        public async Task FuncAsync(CancellationToken cancellationToken)
                        {
                            var db = new TestContext();

                            var p = await db.Persons
                                .Include(x => x.Mother)
                                .FirstAsync(cancellationToken);

                            var m = {|#0:p.Mother|}.ToString();
                        }
                    }
                }
                """;
            await VerifySuppressorAsync(source,
                DiagnosticResult.CompilerWarning("CS8602")
                    .WithLocation(0)
                    .WithIsSuppressed(true)
                );
        }
        [Test]
        public async Task ShouldSuppressIfIncludedTaskResult()
        {
            var source =
                """
                #nullable enable

                namespace TestNamespace
                {
                    public class Test
                    {
                        public void FuncAsync(CancellationToken cancellationToken)
                        {
                            var db = new TestContext();

                            var p = db.Persons
                                .Include(x => x.Mother)
                                .FirstAsync(cancellationToken)
                                .Result;

                            var m = {|#0:p.Mother|}.ToString();
                        }
                    }
                }
                """;
            await VerifySuppressorAsync(source,
                DiagnosticResult.CompilerWarning("CS8602")
                    .WithLocation(0)
                    .WithIsSuppressed(true)
                );
        }
        [Test]
        public async Task ShouldSuppressIfIncludedChain()
        {
            var source =
                """
                #nullable enable

                namespace TestNamespace
                {
                    public class Test
                    {
                        public void Func()
                        {
                            var db = new TestContext();

                            var p = db.Persons
                                .Include(x => x.Mother).ThenInclude(x => {|#0:x|}.Father)
                                .First();

                            var f = {|#2:{|#1:p.Mother|}.Father|}.ToString();
                        }
                    }
                }
                """;
            await VerifySuppressorAsync(source,
                DiagnosticResult.CompilerWarning("CS8602")
                    .WithLocation(0)
                    .WithIsSuppressed(false),
                DiagnosticResult.CompilerWarning("CS8602")
                    .WithLocation(1)
                    .WithIsSuppressed(true),
                DiagnosticResult.CompilerWarning("CS8602")
                    .WithLocation(2)
                    .WithIsSuppressed(true)
                );
        }
        [Test]
        public async Task ShouldSuppressIfIncludedChainAsync()
        {
            var source =
                """
                #nullable enable

                namespace TestNamespace
                {
                    public class Test
                    {
                        public async Task FuncAsync()
                        {
                            var db = new TestContext();

                            var p = await db.Persons
                                .Include(x => x.Mother).ThenInclude(x => {|#0:x|}.Father)
                                .FirstAsync();

                            var f = {|#2:{|#1:p.Mother|}.Father|}.ToString();
                        }
                    }
                }
                """;
            await VerifySuppressorAsync(source,
                DiagnosticResult.CompilerWarning("CS8602")
                    .WithLocation(0)
                    .WithIsSuppressed(false),
                DiagnosticResult.CompilerWarning("CS8602")
                    .WithLocation(1)
                    .WithIsSuppressed(true),
                DiagnosticResult.CompilerWarning("CS8602")
                    .WithLocation(2)
                    .WithIsSuppressed(true)
                );
        }
        [Test]
        public async Task ShouldSuppressIfDelayedQueryExecution()
        {
            var source =
                """
                #nullable enable

                namespace TestNamespace
                {
                    public class Test
                    {
                        public void Func()
                        {
                            var db = new TestContext();

                            var query = db.Persons
                                .Include(x => x.Mother).ThenInclude(x => {|#0:x|}.Father);

                           var p = query.First();

                            var f = {|#2:{|#1:p.Mother|}.Father|}.ToString();
                        }
                    }
                }
                """;
            await VerifySuppressorAsync(source,
                DiagnosticResult.CompilerWarning("CS8602")
                    .WithLocation(0)
                    .WithIsSuppressed(false),
                DiagnosticResult.CompilerWarning("CS8602")
                    .WithLocation(1)
                    .WithIsSuppressed(true),
                DiagnosticResult.CompilerWarning("CS8602")
                    .WithLocation(2)
                    .WithIsSuppressed(true)
                );
        }
        [Test]
        public async Task ShouldSuppressIfDelayedQueryExecutionAsync()
        {
            var source =
                """
                #nullable enable

                namespace TestNamespace
                {
                    public class Test
                    {
                        public async Task FuncAsync()
                        {
                            var db = new TestContext();

                            var query = db.Persons
                                .Include(x => x.Mother).ThenInclude(x => {|#0:x|}.Father);

                           var p = await query.FirstAsync();

                            var f = {|#2:{|#1:p.Mother|}.Father|}.ToString();
                        }
                    }
                }
                """;
            await VerifySuppressorAsync(source,
                DiagnosticResult.CompilerWarning("CS8602")
                    .WithLocation(0)
                    .WithIsSuppressed(false),
                DiagnosticResult.CompilerWarning("CS8602")
                    .WithLocation(1)
                    .WithIsSuppressed(true),
                DiagnosticResult.CompilerWarning("CS8602")
                    .WithLocation(2)
                    .WithIsSuppressed(true)
                );
        }

        [Test]
        public async Task ShouldNotSuppressIfNotIncluded()
        {
            var source =
                """
                #nullable enable

                namespace TestNamespace
                {
                    public class Test
                    {
                        public void Func()
                        {
                            var db = new TestContext();

                            var p = db.Persons
                                .Include(x => x.Mother)
                                .First();

                            var m = {|#0:p.Father|}.ToString();
                        }
                    }
                }
                """;
            await VerifySuppressorAsync(source,
                DiagnosticResult.CompilerWarning("CS8602")
                    .WithLocation(0)
                    .WithIsSuppressed(false)
                );
        }
        [Test]
        public async Task ShouldNotSuppressIfNotIncludedChain()
        {
            var source =
                """
                #nullable enable

                namespace TestNamespace
                {
                    public class Test
                    {
                        public void Func()
                        {
                            var db = new TestContext();

                            var p = db.Persons
                                .Include(x => x.Mother).ThenInclude(x => {|#0:x|}.Father)
                                .First();

                            var f = {|#2:{|#1:p.Mother|}.Mother|}.ToString();
                        }
                    }
                }
                """;
            await VerifySuppressorAsync(source,
                DiagnosticResult.CompilerWarning("CS8602")
                    .WithLocation(0)
                    .WithIsSuppressed(false),
                DiagnosticResult.CompilerWarning("CS8602")
                    .WithLocation(1)
                    .WithIsSuppressed(true),
                DiagnosticResult.CompilerWarning("CS8602")
                    .WithLocation(2)
                    .WithIsSuppressed(false)
                );
        }
        [Test]
        public async Task ShouldNotSuppressIfNotIncludedAsync()
        {
            var source =
                """
                #nullable enable

                namespace TestNamespace
                {
                    public class Test
                    {
                        public async Task FuncAsync(CancellationToken cancellationToken)
                        {
                            var db = new TestContext();

                            var p = await db.Persons
                                .Include(x => x.Mother)
                                .FirstAsync(cancellationToken);

                            var m = {|#0:p.Father|}.ToString();
                        }
                    }
                }
                """;
            await VerifySuppressorAsync(source,
                DiagnosticResult.CompilerWarning("CS8602")
                    .WithLocation(0)
                    .WithIsSuppressed(false)
                );
        }
        [Test]
        public async Task ShouldNotSuppressIfNotIncludedChainAsync()
        {
            var source =
                """
                #nullable enable

                namespace TestNamespace
                {
                    public class Test
                    {
                        public async Task FuncAsync()
                        {
                            var db = new TestContext();

                            var p = await db.Persons
                                .Include(x => x.Mother).ThenInclude(x => {|#0:x|}.Father)
                                .FirstAsync();

                            var f = {|#2:{|#1:p.Mother|}.Mother|}.ToString();
                        }
                    }
                }
                """;
            await VerifySuppressorAsync(source,
                DiagnosticResult.CompilerWarning("CS8602")
                    .WithLocation(0)
                    .WithIsSuppressed(false),
                DiagnosticResult.CompilerWarning("CS8602")
                    .WithLocation(1)
                    .WithIsSuppressed(true),
                DiagnosticResult.CompilerWarning("CS8602")
                    .WithLocation(2)
                    .WithIsSuppressed(false)
                );
        }

        [Test]
        public async Task ShouldNotSuppressIfSelectProjection()
        {
            var source =
                """
                #nullable enable

                namespace TestNamespace
                {
                    public class Test
                    {
                        public void Func()
                        {
                            var db = new TestContext();
                            var p = db.Persons
                                .Include(x => x.Mother)
                                .Select(x => new { x.Mother })
                                .First();

                            var ms = {|#0:p.Mother|}.ToString();
                        }
                    }
                }
                """;

            await VerifySuppressorAsync(source,
                DiagnosticResult.CompilerWarning("CS8602")
                    .WithLocation(0)
                    .WithIsSuppressed(false)
                );
        }
        [Test]
        public async Task ShouldSuppressIfIncludedSelectProperty()
        {
            var source =
                """
                #nullable enable

                namespace TestNamespace
                {
                    public class Test
                    {
                        public void Func()
                        {
                            var db = new TestContext();
                            var m = db.Persons
                                .Include(x => x.Mother).ThenInclude(x => {|#0:x|}.Father)
                                .Select(x => x.Mother)
                                .First();

                            var ms = {|#2:{|#1:m|}.Father|}.ToString();
                        }
                    }
                }
                """;

            await VerifySuppressorAsync(source,
                DiagnosticResult.CompilerWarning("CS8602")
                    .WithLocation(0)
                    .WithIsSuppressed(false),
                DiagnosticResult.CompilerWarning("CS8602")
                    .WithLocation(1)
                    .WithIsSuppressed(true),
                DiagnosticResult.CompilerWarning("CS8602")
                    .WithLocation(2)
                    .WithIsSuppressed(true)
                );
        }
        [Test]
        public async Task ShouldNotSuppressIfNotIncludedSelectProperty()
        {
            var source =
                """
                #nullable enable

                namespace TestNamespace
                {
                    public class Test
                    {
                        public void Func()
                        {
                            var db = new TestContext();
                            var m = db.Persons
                                .Include(x => x.Mother)
                                .Select(x => x.Mother)
                                .First();

                            var ms = {|#1:{|#0:m|}.Father|}.ToString();
                        }
                    }
                }
                """;

            await VerifySuppressorAsync(source,
                DiagnosticResult.CompilerWarning("CS8602")
                    .WithLocation(0)
                    .WithIsSuppressed(true),
                DiagnosticResult.CompilerWarning("CS8602")
                    .WithLocation(1)
                    .WithIsSuppressed(false)
                );
        }

        [Test]
        public async Task ShouldSuppressIfIncludedInEnumerable()
        {
            var source =
                """
                #nullable enable

                namespace TestNamespace
                {
                    public class Test
                    {
                        public void Func()
                        {
                            var db = new TestContext();
                            var p = db.Persons
                                .Include(x => x.Mother)
                                .ToArray();

                            var ms = {|#0:p[0].Mother|}.ToString();
                            foreach(var x in p)
                            {
                                var ms2 = {|#1:x.Mother|}.ToString();
                            }
                        }
                    }
                }
                """;

            await VerifySuppressorAsync(source,
                DiagnosticResult.CompilerWarning("CS8602")
                    .WithLocation(0)
                    .WithIsSuppressed(true),
                DiagnosticResult.CompilerWarning("CS8602")
                    .WithLocation(1)
                    .WithIsSuppressed(true)
            );
        }
        [Test]
        public async Task ShouldSuppressIfIncludedInEnumerableFiltered()
        {
            var source =
                """
                #nullable enable

                namespace TestNamespace
                {
                    public class Test
                    {
                        public void Func()
                        {
                            var db = new TestContext();
                            var p = db.Persons
                                .Include(x => x.Mother)
                                .ToArray();

                            foreach(var x in p.Where(x => x.Childs.Count == 0))
                            {
                                var ms2 = {|#0:x.Mother|}.ToString();
                            }
                        }
                    }
                }
                """;

            await VerifySuppressorAsync(source,
                DiagnosticResult.CompilerWarning("CS8602")
                    .WithLocation(0)
                    .WithIsSuppressed(true)
                );
        }
        [Test]
        public async Task ShouldSuppressIfIncludedInEnumerableLinq()
        {
            var source =
                """
                #nullable enable

                namespace TestNamespace
                {
                    public class Test
                    {
                        public void Func()
                        {
                            var db = new TestContext();
                            var p = db.Persons
                                .Include(x => x.Mother)
                                .ToArray();
                            var y = p.Select(x => {|#0:x.Mother|}.ToString());
                        }
                    }
                }
                """;

            await VerifySuppressorAsync(source,
                DiagnosticResult.CompilerWarning("CS8602")
                    .WithLocation(0)
                    .WithIsSuppressed(true)
                );
        }

        [Test]
        public async Task ShouldNotSuppressIfIncludedInEnumerableSelectProjection()
        {
            var source =
                """
                #nullable enable

                namespace TestNamespace
                {
                    public class Test
                    {
                        public void Func()
                        {
                            var db = new TestContext();
                            var p = db.Persons
                                .Include(x => x.Mother)
                                .ToArray();

                            foreach(var x in p.Select(x => new { x.Mother }))
                            {
                                var ms2 = {|#0:x.Mother|}.ToString();
                            }
                        }
                    }
                }
                """;

            await VerifySuppressorAsync(source,
                DiagnosticResult.CompilerWarning("CS8602")
                    .WithLocation(0)
                    .WithIsSuppressed(false)
                );
        }
        [Test]
        public async Task ShouldSuppressIfIncludedInEnumerableSelectProperty()
        {
            var source =
                """
                #nullable enable

                namespace TestNamespace
                {
                    public class Test
                    {
                        public void Func()
                        {
                            var db = new TestContext();
                            var p = db.Persons
                                .Include(x => x.Mother).ThenInclude(x => {|#0:x|}.Father)
                                .ToArray();

                            foreach(var x in p.Select(x => x.Mother))
                            {
                                var ms2 = {|#2:{|#1:x|}.Father|}.ToString();
                            }
                        }
                    }
                }
                """;

            await VerifySuppressorAsync(source,
                DiagnosticResult.CompilerWarning("CS8602")
                    .WithLocation(0)
                    .WithIsSuppressed(false),
                DiagnosticResult.CompilerWarning("CS8602")
                    .WithLocation(1)
                    .WithIsSuppressed(true),
                DiagnosticResult.CompilerWarning("CS8602")
                    .WithLocation(2)
                    .WithIsSuppressed(true)
                );
        }
        [Test]
        public async Task ShouldNotSuppressIfNotIncludedInEnumerableSelectProperty()
        {
            var source =
                """
                #nullable enable

                namespace TestNamespace
                {
                    public class Test
                    {
                        public void Func()
                        {
                            var db = new TestContext();
                            var p = db.Persons
                                .Include(x => x.Mother)
                                .ToArray();

                            foreach(var x in p.Select(x => x.Mother))
                            {
                                var ms2 = {|#1:{|#0:x|}.Father|}.ToString();
                            }
                        }
                    }
                }
                """;

            await VerifySuppressorAsync(source,
                DiagnosticResult.CompilerWarning("CS8602")
                    .WithLocation(0)
                    .WithIsSuppressed(true),
                DiagnosticResult.CompilerWarning("CS8602")
                    .WithLocation(1)
                    .WithIsSuppressed(false)
                );
        }
        [Test]
        public async Task ShouldSuppressIfIncludedInEnumerableSelectNestedProperty()
        {
            var source =
                """
                #nullable enable

                namespace TestNamespace
                {
                    public class Test
                    {
                        public async Task FuncAsync()
                        {
                            var db = new TestContext();
                            var p = await db.Persons
                                .Include(x => x.Mother).ThenInclude(x => {|#0:x|}.Father)
                                .ToListAsync();

                            var f = p.Select(x => {|#2:{|#1:x.Mother|}.Father|}.ToString());
                        }
                    }
                }
                """;

            await VerifySuppressorAsync(source,
                DiagnosticResult.CompilerWarning("CS8602")
                    .WithLocation(0)
                    .WithIsSuppressed(false),
                DiagnosticResult.CompilerWarning("CS8602")
                    .WithLocation(1)
                    .WithIsSuppressed(true),
                DiagnosticResult.CompilerWarning("CS8602")
                    .WithLocation(2)
                    .WithIsSuppressed(true)
                );
        }
        [Test]
        public async Task ShouldSuppressIfIncludedInEnumerableSelectListProperty()
        {
            var source =
                """
                #nullable enable

                namespace TestNamespace
                {
                    public class Test
                    {
                        public async Task FuncAsync()
                        {
                            var db = new TestContext();
                            var p = await db.Persons
                                .Include(x => x.Childs).ThenInclude(x => x.Mother).ThenInclude(x => {|#0:x|}.Father)
                                .FirstAsync();

                            var f = p.Childs.Select(x => {|#2:{|#1:x.Mother|}.Father|}.ToString());
                        }
                    }
                }
                """;

            await VerifySuppressorAsync(source,
                DiagnosticResult.CompilerWarning("CS8602")
                    .WithLocation(0)
                    .WithIsSuppressed(false),
                DiagnosticResult.CompilerWarning("CS8602")
                    .WithLocation(1)
                    .WithIsSuppressed(true),
                DiagnosticResult.CompilerWarning("CS8602")
                    .WithLocation(2)
                    .WithIsSuppressed(true)
                );
        }

        [Test]
        public async Task ShouldSuppressIfVariableAssignedFromIncluded()
        {
            var source =
                """
                #nullable enable

                namespace TestNamespace
                {
                    public class Test
                    {
                        public void Func()
                        {
                            var db = new TestContext();

                            var p = db.Persons
                                .Include(x => x.Mother).ThenInclude(x => {|#0:x|}.Father)
                                .First();

                            var f = {|#1:p.Mother|}.Father;
                            var f2 = f;
                            var s = {|#2:f2|}.ToString();
                        }
                    }
                }
                """;
            await VerifySuppressorAsync(source,
                DiagnosticResult.CompilerWarning("CS8602")
                    .WithLocation(0)
                    .WithIsSuppressed(false),
                DiagnosticResult.CompilerWarning("CS8602")
                    .WithLocation(1)
                    .WithIsSuppressed(true),
                DiagnosticResult.CompilerWarning("CS8602")
                    .WithLocation(2)
                    .WithIsSuppressed(true)
                );
        }
        [Test]
        public async Task ShouldSuppressIfVariableAssignedFromIncludedAsync()
        {
            var source =
                """
                #nullable enable

                namespace TestNamespace
                {
                    public class Test
                    {
                        public async Task FuncAsync()
                        {
                            var db = new TestContext();

                            var pT = db.Persons
                                .Include(x => x.Mother).ThenInclude(x => {|#0:x|}.Father)
                                .FirstAsync();

                            var p = await pT;

                            var f = {|#1:p.Mother|}.Father;
                            var f2 = f;
                            var s = {|#2:f2|}.ToString();
                        }
                    }
                }
                """;
            await VerifySuppressorAsync(source,
                DiagnosticResult.CompilerWarning("CS8602")
                    .WithLocation(0)
                    .WithIsSuppressed(false),
                DiagnosticResult.CompilerWarning("CS8602")
                    .WithLocation(1)
                    .WithIsSuppressed(true),
                DiagnosticResult.CompilerWarning("CS8602")
                    .WithLocation(2)
                    .WithIsSuppressed(true)
                );
        }
        [Test]
        public async Task ShouldSuppressIfMultipleIncludes()
        {
            var source =
                """
                #nullable enable

                namespace TestNamespace
                {
                    public class Test
                    {
                        public void Func()
                        {
                            var db = new TestContext();

                            var p = db.Persons
                                .Include(x => x.Mother).ThenInclude(x => {|#0:x|}.Father)
                                .Include(x => x.Father).ThenInclude(x => {|#1:x|}.Mother).ThenInclude(x => {|#2:x|}.Mother)
                                .First();

                            var f = {|#4:{|#3:p.Mother|}.Father|}.ToString();
                            var m = {|#6:p.Father|}.Mother;
                            var ms = {|#5:m|}.ToString();
                            var f2 = {|#7:m.Father|}.ToString();
                        }
                    }
                }
                """;
            await VerifySuppressorAsync(source,
                DiagnosticResult.CompilerWarning("CS8602")
                    .WithLocation(0)
                    .WithIsSuppressed(false),
                DiagnosticResult.CompilerWarning("CS8602")
                    .WithLocation(1)
                    .WithIsSuppressed(false),
                DiagnosticResult.CompilerWarning("CS8602")
                    .WithLocation(2)
                    .WithIsSuppressed(false),
                DiagnosticResult.CompilerWarning("CS8602")
                    .WithLocation(3)
                    .WithIsSuppressed(true),
                DiagnosticResult.CompilerWarning("CS8602")
                    .WithLocation(4)
                    .WithIsSuppressed(true),
                DiagnosticResult.CompilerWarning("CS8602")
                    .WithLocation(5)
                    .WithIsSuppressed(true),
                DiagnosticResult.CompilerWarning("CS8602")
                    .WithLocation(6)
                    .WithIsSuppressed(true),
                DiagnosticResult.CompilerWarning("CS8602")
                    .WithLocation(7)
                    .WithIsSuppressed(false)
                );
        }
        [Test]
        public async Task ShouldSuppressIfCasted()
        {
            var source =
                """
                #nullable enable

                namespace TestNamespace
                {
                    public class Test
                    {
                        public void Func()
                        {
                            var db = new TestContext();

                            var p = db.Persons
                                .Include(x => {|#0:(TestContext.TestEntity)x.Mother|})
                                .Include(x => x.Father as TestContext.TestEntity)
                                .First();

                            var m = {|#1:p.Mother|}.ToString();
                            var f = {|#2:p.Father|}.ToString();
                        }
                    }
                }
                """;
            await VerifySuppressorAsync(source,
                DiagnosticResult.CompilerWarning("CS8600")
                    .WithLocation(0)
                    .WithIsSuppressed(false),
                DiagnosticResult.CompilerWarning("CS8602")
                    .WithLocation(1)
                    .WithIsSuppressed(true),
                DiagnosticResult.CompilerWarning("CS8602")
                    .WithLocation(2)
                    .WithIsSuppressed(true)
                );
        }

        [Test]
        public async Task ShouldNotSuppressIfReassignedAfterQuery()
        {
            var source =
                """
                #nullable enable

                namespace TestNamespace
                {
                    public class Test
                    {
                        public void Func()
                        {
                            var db = new TestContext();

                            var p = db.Persons
                                .Include(x => x.Mother)
                                .First();
                
                            TestContext.TestEntity? m2 = null;
                            var m = p.Mother;
                            p.Mother = {|#0:m2|};
                            var ms1 = {|#1:m|}.ToString();
                            var ms2 = {|#2:p.Mother|}.ToString();
                        }
                    }
                }
                """;

            await VerifySuppressorAsync(source,
                DiagnosticResult.CompilerWarning("CS8601")
                    .WithLocation(0)
                    .WithIsSuppressed(false),
                DiagnosticResult.CompilerWarning("CS8602")
                    .WithLocation(1)
                    .WithIsSuppressed(true),
                DiagnosticResult.CompilerWarning("CS8602")
                    .WithLocation(2)
                    .WithIsSuppressed(false)
                );
        }
        [Test]
        public async Task ShouldNotSuppressIfAssignedInBranch()
        {
            var source =
                """
                #nullable enable

                namespace TestNamespace
                {
                    public class Test
                    {
                        public void Func()
                        {
                            var db = new TestContext();

                            TestContext.TestEntity p;
                            if (DateTime.UtcNow.Second > 100)
                            {
                                p = db.Persons
                                    .Include(x => x.Mother)
                                    .First();
                            }
                            else
                            {
                                p = new();
                            }

                            var ms = {|#0:p.Mother|}.ToString();
                        }
                    }
                }
                """;

            await VerifySuppressorAsync(source,
                DiagnosticResult.CompilerWarning("CS8602")
                    .WithLocation(0)
                    .WithIsSuppressed(false)
                );
        }
        [Test]
        public async Task ShouldSuppressIfAssignedInAlwaysReachableBranch()
        {
            var source =
                """
                #nullable enable

                namespace TestNamespace
                {
                    #pragma warning disable CS0162

                    public class Test
                    {
                        public void Func()
                        {
                            var db = new TestContext();

                            TestContext.TestEntity p;
                            if (true)
                            {
                                p = db.Persons
                                    .Include(x => x.Mother)
                                    .First();
                            }
                            else
                            {
                                p = new();
                            }

                            var ms = {|#0:p.Mother|}.ToString();
                        }
                    }
                }
                """;

            await VerifySuppressorAsync(source,
                DiagnosticResult.CompilerWarning("CS8602")
                    .WithLocation(0)
                    .WithIsSuppressed(true)
                );
        }
        [Test]
        public async Task ShouldNotSuppressIfReassignedInLoop()
        {
            var source =
                """
                #nullable enable

                namespace TestNamespace
                {
                    public class Test
                    {
                        public void Func()
                        {
                            var db = new TestContext();

                            TestContext.TestEntity p = new();
                            for (int i = 0; i < 10; i++)
                            {
                                p = db.Persons
                                    .Include(x => x.Mother)
                                    .First();
                            }

                            var ms = {|#0:p.Mother|}.ToString();
                        }
                    }
                }
                """;

            await VerifySuppressorAsync(source,
                DiagnosticResult.CompilerWarning("CS8602")
                    .WithLocation(0)
                    .WithIsSuppressed(false)
                );
        }
        [Test]
        public async Task ShouldNotSuppressIfAccessedAfterCatch()
        {
            var source =
                """
                #nullable enable

                namespace TestNamespace
                {
                    public class Test
                    {
                        public void Func()
                        {
                            var db = new TestContext();

                            TestContext.TestEntity p;
                            try
                            {
                                 p = db.Persons
                                    .Include(x => x.Mother)
                                    .First();
                            }
                            catch
                            {
                                p = new();
                            }

                            var ms = {|#0:p.Mother|}.ToString();
                        }
                    }
                }
                """;

            await VerifySuppressorAsync(source,
                DiagnosticResult.CompilerWarning("CS8602")
                    .WithLocation(0)
                    .WithIsSuppressed(false)
                );
        }
        [Test]
        //TODO: Maybe only assume sure path and exclude only branched includes?
        public async Task ShouldNotSuppressIfPartialBranchQuery()
        {
            var source =
                """
                #nullable enable

                namespace TestNamespace
                {
                    public class Test
                    {
                        public void Func(bool includeFather)
                        {
                            var db = new TestContext();

                            var query = db.Persons.Include(x => x.Mother);

                            if (includeFather)
                                query = query.Include(x => x.Father);

                            var p = query.First();

                            var ms = {|#0:p.Mother|}.ToString();
                            var fs = {|#1:p.Father|}.ToString();
                        }
                    }
                }
                """;

            await VerifySuppressorAsync(source,
                DiagnosticResult.CompilerWarning("CS8602")
                    .WithLocation(0)
                    .WithIsSuppressed(false),
                DiagnosticResult.CompilerWarning("CS8602")
                    .WithLocation(1)
                    .WithIsSuppressed(false)
                );
        }


        [Test]
        public async Task ShouldSuppressIfNestedDbSet()
        {
            var source =
                """
                #nullable enable

                namespace TestNamespace
                {
                    public class Container
                    {
                        public TestContext DB { get; set; } = new();
                    }
                    public class Test
                    {
                        public void Func()
                        {
                            var container = new Container();

                            var p = container.DB.Persons
                                .Include(x => x.Mother)
                                .First();

                            var m = {|#0:p.Mother|}.ToString();
                        }
                    }
                }
                """;
            await VerifySuppressorAsync(source,
                DiagnosticResult.CompilerWarning("CS8602")
                    .WithLocation(0)
                    .WithIsSuppressed(true)
                );
        }
        [Test]
        public async Task ShouldSuppressIfFactoryDbSet()
        {
            var source =
                """
                #nullable enable

                namespace TestNamespace
                {
                    public class Container
                    {
                        public TestContext DB { get; set; } = new();
                    }
                    public class Test
                    {
                        public Container Create() => new Container();
                        public void Func()
                        {
                            var container = Create();

                            var p = container.DB.Persons
                                .Include(x => x.Mother)
                                .First();

                            var m = {|#0:p.Mother|}.ToString();
                        }
                    }
                }
                """;
            await VerifySuppressorAsync(source,
                DiagnosticResult.CompilerWarning("CS8602")
                    .WithLocation(0)
                    .WithIsSuppressed(true)
                );
        }
        [Test]
        public async Task ShouldSuppressIfOutFactoryDbSet()
        {
            var source =
                """
                #nullable enable

                namespace TestNamespace
                {
                    public class Container
                    {
                        public TestContext DB { get; set; } = new();
                    }
                    public class Test
                    {
                        public void Create(out Container container) => container = new Container();
                        public void Func()
                        {
                            Create(out var container);

                            var p = container.DB.Persons
                                .Include(x => x.Mother)
                                .First();

                            var m = {|#0:p.Mother|}.ToString();
                        }
                    }
                }
                """;
            await VerifySuppressorAsync(source,
                DiagnosticResult.CompilerWarning("CS8602")
                    .WithLocation(0)
                    .WithIsSuppressed(true)
                );
        }

        [Test]
        public async Task ShouldSuppressIfCustomMarkedFactory()
        {
            var source =
                """
                #nullable enable
                using Abaddax.Roslyn.Analyzers.Attributes;

                namespace TestNamespace
                {
                    public class Test
                    {
                        [return: EfCorePropertyIncluded("Mother")]
                        public TestContext.TestEntity CreateEntity() => null!;
                        public void Func()
                        {
                            var p = CreateEntity();

                            var m = {|#0:p.Mother|}.ToString();
                        }
                    }
                }
                """;
            await VerifySuppressorAsync(source,
                DiagnosticResult.CompilerWarning("CS8602")
                    .WithLocation(0)
                    .WithIsSuppressed(true)
                );
        }
        [Test]
        public async Task ShouldSuppressIfCustomMarkedOutFactory()
        {
            var source =
                """
                #nullable enable
                using Abaddax.Roslyn.Analyzers.Attributes;

                namespace TestNamespace
                {
                    public class Test
                    {
                        public void CreateEntity([EfCorePropertyIncluded("Mother")] out TestContext.TestEntity entity) => entity = null!;
                        public void Func()
                        {
                            CreateEntity(out var p);

                            var m = {|#0:p.Mother|}.ToString();
                        }
                    }
                }
                """;
            await VerifySuppressorAsync(source,
                DiagnosticResult.CompilerWarning("CS8602")
                    .WithLocation(0)
                    .WithIsSuppressed(true)
                );
        }
        [Test]
        public async Task ShouldNotSuppressIfCustomMarkedRefFactory()
        {
            var source =
                """
                #nullable enable
                using Abaddax.Roslyn.Analyzers.Attributes;

                namespace TestNamespace
                {
                    public class Test
                    {
                        public void CreateEntity([EfCorePropertyIncluded("Mother")] ref TestContext.TestEntity entity) => entity = null!;
                        public void Func()
                        {
                            TestContext.TestEntity p = new();
                            CreateEntity(ref p);

                            var m = {|#0:p.Mother|}.ToString();
                        }
                    }
                }
                """;
            await VerifySuppressorAsync(source,
                DiagnosticResult.CompilerWarning("CS8602")
                    .WithLocation(0)
                    .WithIsSuppressed(false)
                );
        }
        [Test]
        public async Task ShouldSuppressIfCustomMarkedQueryExtension()
        {
            var source =
                """
                #nullable enable
                using Abaddax.Roslyn.Analyzers.Attributes;

                namespace TestNamespace
                {
                    public static class Extensions
                    {
                        [return: EfCorePropertyIncluded("Mother")]
                        public static IQueryable<TestContext.TestEntity> IncludeMother(this IQueryable<TestContext.TestEntity> source)
                        {
                            return source;
                        }
                    }
                    public class Test
                    {
                        public void Func()
                        {
                            var db = new TestContext();
                
                            var p = db.Persons
                                .Include(x => x.Father)
                                .IncludeMother()
                                .First();

                            var m = {|#0:p.Mother|}.ToString();
                            var f = {|#1:p.Father|}.ToString();
                        }
                    }
                }
                """;
            await VerifySuppressorAsync(source,
                DiagnosticResult.CompilerWarning("CS8602")
                    .WithLocation(0)
                    .WithIsSuppressed(true),
                DiagnosticResult.CompilerWarning("CS8602")
                    .WithLocation(1)
                    .WithIsSuppressed(true)
                );
        }
        [Test]
        [Ignore("TODO: Unsupported at the moment")]
        public async Task ShouldSuppressIfCustomMarkedQueryFilter()
        {
            var source =
                """
                #nullable enable
                using Abaddax.Roslyn.Analyzers.Attributes;

                namespace TestNamespace
                {
                    public class Test
                    {
                        [return: EfCorePropertyIncluded("Mother")]
                        public static IQueryable<TestContext.TestEntity> IncludeMother(IQueryable<TestContext.TestEntity> source)
                        {
                            return source;
                        }
                        public void Func()
                        {
                            var db = new TestContext();

                            IQueryable<TestContext.TestEntity> query = db.Persons
                                .Include(x => x.Father);
                            query = IncludeMother(query);
                            var p = query
                                .First();

                            var m = {|#0:p.Mother|}.ToString();
                            var f = {|#1:p.Father|}.ToString();
                        }
                    }
                }
                """;
            await VerifySuppressorAsync(source,
                DiagnosticResult.CompilerWarning("CS8602")
                    .WithLocation(0)
                    .WithIsSuppressed(true),
                DiagnosticResult.CompilerWarning("CS8602")
                    .WithLocation(1)
                    .WithIsSuppressed(true)
                );
        }
        [Test]
        public async Task ShouldSuppressIfCustomMarkedForwardedLambda()
        {
            var source =
                """
                #nullable enable
                using Abaddax.Roslyn.Analyzers.Attributes;

                namespace TestNamespace
                {
                    public class Test
                    {
                        public void Process(TestContext.TestEntity entity, [ForwardedParameter(nameof(entity))] Action<TestContext.TestEntity> action)
                        {
                            return;
                        }
                        public void Func()
                        {
                            var db = new TestContext();
                
                            var p = db.Persons
                                .Include(x => x.Father)
                                .First();

                            Process(p, (pp) =>
                            {
                                var f = {|#0:pp.Father|}.ToString();
                            });
                            Process(new(), (pp) =>
                            {
                                var f = {|#1:pp.Father|}.ToString();
                            });
                        }
                    }
                }
                """;
            await VerifySuppressorAsync(source,
                DiagnosticResult.CompilerWarning("CS8602")
                    .WithLocation(0)
                    .WithIsSuppressed(true),
                 DiagnosticResult.CompilerWarning("CS8602")
                    .WithLocation(1)
                    .WithIsSuppressed(false)
                );
        }

        [Test]
        [Ignore("TODO: Is this desired behavior?")]
        public async Task ShouldSuppressIfIgnoreUnknownQueryExtension()
        {
            var source =
                """
                #nullable enable
                using Abaddax.Roslyn.Analyzers.Attributes;

                namespace TestNamespace
                {
                    public static class Extensions
                    {
                #pragma warning disable CS0626
                        public static extern IQueryable<TestContext.TestEntity> IncludeMother(this IQueryable<TestContext.TestEntity> source);
                #pragma warning restore CS0626
                    }
                    public class Test
                    {
                        public void Func()
                        {
                            var db = new TestContext();
                
                            var p = db.Persons
                                .Include(x => x.Father)
                                .IncludeMother()
                                .First();

                            var m = {|#0:p.Mother|}.ToString();
                            var f = {|#1:p.Father|}.ToString();
                        }
                    }
                }
                """;
            await VerifySuppressorAsync(source,
                DiagnosticResult.CompilerWarning("CS8602")
                    .WithLocation(0)
                    .WithIsSuppressed(false),
                DiagnosticResult.CompilerWarning("CS8602")
                    .WithLocation(1)
                    .WithIsSuppressed(true)
                );
        }
        [Test]
        public async Task ShouldSuppressIfLocalFunctionQueryFilter()
        {
            var source =
                """
                #nullable enable
                using Abaddax.Roslyn.Analyzers.Attributes;

                namespace TestNamespace
                {
                    public class Test
                    {
                        public void Func()
                        {
                            var db = new TestContext();
                
                            IQueryable<TestContext.TestEntity> query = db.Persons
                                .Include(x => x.Father);
                            query = IncludeMother(query);
                            var p = query.First();

                            var m = {|#0:p.Mother|}.ToString();
                            var f = {|#1:p.Father|}.ToString();

                            static IQueryable<TestContext.TestEntity> IncludeMother(IQueryable<TestContext.TestEntity> source)
                            {
                                return source.Include(x => x.Mother);
                            }
                        }
                    }
                }
                """;
            await VerifySuppressorAsync(source,
                DiagnosticResult.CompilerWarning("CS8602")
                    .WithLocation(0)
                    .WithIsSuppressed(true),
                DiagnosticResult.CompilerWarning("CS8602")
                    .WithLocation(1)
                    .WithIsSuppressed(true)
                );
        }


    }
}
