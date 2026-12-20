using Abaddax.Roslyn.Analyzers.Analyzers;
using Abaddax.Roslyn.Analyzers.Tests.Common;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.Testing;
using Microsoft.EntityFrameworkCore;
using NUnit.Framework;

namespace Abaddax.Roslyn.Analyzers.Tests.Analyzers
{
    public sealed class EfCorePreferAsyncCallAnalyzerTests
         : AnalyzerTestBase<EfCorePreferAsyncCallAnalyzer>
    {
        protected override void SetupTestState(SolutionState state)
        {
            state.Sources.Add(
                """
                global using System.Linq;
                global using System.Threading.Tasks;
                """);
            state.AdditionalReferences.Add(MetadataReference.CreateFromFile(typeof(DbContext).Assembly.Location));
            base.SetupTestState(state);
        }

        [Test]
        public async Task ShouldSuggestAsyncOverloadIfIQueryable()
        {
            var source =
                """
                namespace TestNamespace
                {
                    public class Test
                    {
                        public Task<int> Main()
                        {
                            IQueryable<int> query = null!;
                            var x = {|#0:query.First()|};
                            return Task.FromResult(x);
                        }
                    }
                }
                """;
            await VerifyAnalyzerAsync(source,
                new DiagnosticResult(AnalyzerIdentifiers.EfCorePreferAsyncCallAnalyzer, DiagnosticSeverity.Warning)
                    .WithLocation(0)
                );
        }
        [Test]
        public async Task ShouldNotSuggestAsyncOverloadInSyncMethod()
        {
            var source =
                """
                namespace TestNamespace
                {
                    public class Test
                    {
                        public int Main()
                        {
                            IQueryable<int> query = null!;
                            var x = query.First();
                            return x;
                        }
                    }
                }
                """;
            await VerifyAnalyzerAsync(source);
        }
        [Test]
        public async Task ShouldNotSuggestAsyncOverloadIfNotQueryable()
        {
            var source =
                """
                namespace TestNamespace
                {
                    public class Test
                    {
                        public Task<int> Main()
                        {
                            IQueryable<int> query = null!;
                            var query2 = query.AsEnumerable();
                            var x = query2.First();
                            return Task.FromResult(x);
                        }
                    }
                }
                """;
            await VerifyAnalyzerAsync(source);
        }
    }
}
