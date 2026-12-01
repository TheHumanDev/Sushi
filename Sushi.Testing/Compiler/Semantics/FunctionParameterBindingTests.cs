
using AwesomeAssertions;
using NUnit.Framework;
using Sushi.Compiler;
using Sushi.Compiler.Analysis;
using Sushi.Compiler.Diagnostics;
using Sushi.Compiler.Intermediate;
using Sushi.Compiler.Lexing;
using Sushi.Compiler.Parsing;
using Sushi.Compiler.Parsing.Syntax;
using Sushi.Compiler.Semantics;
using Sushi.Core.Analysis;
using Sushi.Core.Diagnostics;
using Sushi.Core.Lexing;
using Sushi.Core.Parsing.Syntax;
using Sushi.Core.Semantics;
using Sushi.Core.Source;

namespace Sushi.Testing.Compiler.Semantics;

[TestFixture]
public sealed class FunctionParameterBindingTests
{
    private static readonly Uri testUri = new("file:///TestProject/FunctionParameters.sus");

    [TestCase(TestName = "Repeated Discard Parameters Should Preserve Positions And Types Through IR")]
    public async Task RepeatedDiscardParametersShouldPreservePositionsAndTypesThroughIR()
    {
        const string source = """
            package Example;
            namespace Example;

            public void Process(int32 _, bool _, int32 count)
            {
            }
            """;

        (SourceAnalysisResult result, IReadOnlyList<SushiDiagnostic> diagnostics) = await Analyze(source);

        diagnostics.Should().BeEmpty();

        SourceFileSyntax syntax = (SourceFileSyntax)result.Tree.Root;
        FunctionDeclarationSyntax declaration = syntax.FunctionDeclarations.Single();

        declaration.Parameters
            .Should()
            .HaveCount(3);

        declaration.Parameters[0].IsDiscard
            .Should()
            .BeTrue();

        declaration.Parameters[1].IsDiscard
            .Should()
            .BeTrue();

        declaration.Parameters[2].IsDiscard
            .Should()
            .BeFalse();

        declaration.Parameters[0].NameToken.Type
            .Should()
            .Be(SyntaxType.DiscardToken);

        declaration.Parameters[1].NameToken.Type
            .Should()
            .Be(SyntaxType.DiscardToken);

        declaration.Parameters[2].NameToken.Type
            .Should()
            .Be(SyntaxType.IdentifierToken);

        BoundFunction function = result.Functions
            .Should()
            .ContainSingle()
            .Which;

        function.Name
            .Should()
            .Be("Process");

        function.Parameters
            .Should()
            .HaveCount(3);

        function.Parameters[0].Index
            .Should()
            .Be(0);

        function.Parameters[0].Name
            .Should()
            .BeNull();

        function.Parameters[0].IsDiscard
            .Should()
            .BeTrue();

        function.Parameters[0].Type
            .Should()
            .Be(BoundType.Int32);

        function.Parameters[1].Index
            .Should()
            .Be(1);

        function.Parameters[1].Name
            .Should()
            .BeNull();

        function.Parameters[1].IsDiscard
            .Should()
            .BeTrue();

        function.Parameters[1].Type
            .Should()
            .Be(BoundType.Bool);

        function.Parameters[2].Index
            .Should()
            .Be(2);

        function.Parameters[2].Name
            .Should()
            .Be("count");

        function.Parameters[2].IsDiscard
            .Should()
            .BeFalse();

        function.Parameters[2].Type
            .Should()
            .Be(BoundType.Int32);

        IRFunction ir = BoundFunctionIRConverter.Convert(function, CancellationToken.None);

        ir.Parameters
            .Should()
            .HaveCount(3);

        ir.Parameters[0].Index
            .Should()
            .Be(0);

        ir.Parameters[0].Name
            .Should()
            .Be("sushi.discard.0");

        ir.Parameters[0].Type
            .Should()
            .Be(IRType.Int32);

        ir.Parameters[1].Index
            .Should()
            .Be(1);

        ir.Parameters[1].Name
            .Should()
            .Be("sushi.discard.1");

        ir.Parameters[1].Type
            .Should()
            .Be(IRType.Bool);

        ir.Parameters[2].Index
            .Should()
            .Be(2);

        ir.Parameters[2].Name
            .Should()
            .Be("count");

        ir.Parameters[2].Type
            .Should()
            .Be(IRType.Int32);
    }

    [TestCase(TestName = "Duplicate Named Parameters Should Still Produce Diagnostic")]
    public async Task DuplicateNamedParametersShouldStillProduceADiagnostic()
    {
        const string source = """
            package Example;
            namespace Example;

            public void Process(int32 value, bool value)
            {
            }
            """;

        (SourceAnalysisResult result, IReadOnlyList<SushiDiagnostic> diagnostics) = await Analyze(source);

        result.Functions
            .Should()
            .BeEmpty();

        diagnostics
            .Should()
            .ContainSingle(diagnostic => diagnostic.IsType(ErrorType.DuplicateParameter));
    }

    private static async Task<(SourceAnalysisResult Result, IReadOnlyList<SushiDiagnostic> Diagnostics)> Analyze(string source)
    {
        SourceSnapshot snapshot = SourceSnapshot.FromText(testUri, null, source);
        IDiagnosticReporter reporter = new DiagnosticReporter();

        IKeywordProvider keywordProvider = new KeywordProvider();
        SushiContext context = new(keywordProvider, new SourceLexer(keywordProvider), new SourceParser(), new CallableSymbolRegistry());
        SourceAnalyzer analyzer = new(context);

        SourceAnalysisResult result = (SourceAnalysisResult)await analyzer.Analyze(snapshot, reporter, CancellationToken.None);

        return (result, reporter.ReportDiagnostics());
    }
}
