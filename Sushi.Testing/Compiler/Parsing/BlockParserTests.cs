using AwesomeAssertions;
using NUnit.Framework;
using Sushi.Compiler.Diagnostics;
using Sushi.Compiler.Lexing;
using Sushi.Compiler.Parsing;
using Sushi.Core.Diagnostics;
using Sushi.Core.Lexing;
using Sushi.Core.Parsing.Syntax;
using Sushi.Core.Source;

namespace Sushi.Testing.Compiler.Parsing;

[TestFixture]
public sealed class BlockParserTests
{
    private BlockParser blockParser;
    private IKeywordProvider keywordProvider;
    private ILexer sourceLexer;
    private static readonly Uri testUri = new("file:///TestProject/Block.sus");
    [OneTimeSetUp]
    public void OneTimeSetUp()
    {
        this.blockParser = new BlockParser();
        this.keywordProvider = new KeywordProvider();
        this.sourceLexer = new SourceLexer(this.keywordProvider);
    }

    [TestCase(TestName = "BlockParser Should Recognize Opening Brace As Valid Start Token")]
    public async Task BlockParserShouldRecognizeOpeningBraceAsValidStartToken()
    {
        const string source = "{}";

        IDiagnosticReporter diagnosticReporter = new DiagnosticReporter();

        SourceSnapshot snapshot = SourceSnapshot.FromText(testUri, null, source);

        ParsingContext context = await this.GetMockParsingContext(snapshot, diagnosticReporter);

        this.blockParser.CanStart(context)
            .Should()
            .BeTrue();
    }

    [TestCase(TestName = "BlockParser Should Recognize Braces As Valid Block")]
    public async Task BlockParserShouldRecognizeBracesAsValidBlock()
    {
        const string source = "{}";

        IDiagnosticReporter diagnosticReporter = new DiagnosticReporter();

        SourceSnapshot snapshot = SourceSnapshot.FromText(testUri, null, source);

        ParsingContext context = await this.GetMockParsingContext(snapshot, diagnosticReporter);

        BlockSyntax syntax = await this.blockParser.Parse(context, diagnosticReporter, CancellationToken.None);

        syntax.OpenBraceToken
            .Should()
            .NotBeNull();

        syntax.CloseBraceToken
            .Should()
            .NotBeNull();

        syntax.OpenBraceToken.Should()
            .BeOfType<SyntaxToken>();

        syntax.CloseBraceToken.Should()
            .BeOfType<SyntaxToken>();

        syntax.OpenBraceToken.IsMissing
            .Should()
            .BeFalse();

        syntax.OpenBraceToken.IsSourceBacked
            .Should()
            .BeTrue();

        syntax.CloseBraceToken.IsMissing
            .Should()
            .BeFalse();

        syntax.CloseBraceToken.IsSourceBacked
            .Should()
            .BeTrue();

        syntax.Statements.Should()
            .NotBeNull();

        syntax.Statements.Should()
            .BeEmpty();

        syntax.Span.Snapshot
            .Should()
            .BeSameAs(snapshot);

        diagnosticReporter.HasErrors()
            .Should()
            .BeFalse();
    }

    [TestCase(TestName = "BlockParser Should Emit Diagnostic On Unclosed Block")]
    public async Task BlockParserShouldEmitDiagnosticOnUnclosedBlock()
    {
        const string source = "{";

        IDiagnosticReporter diagnosticReporter = new DiagnosticReporter();

        SourceSnapshot snapshot = SourceSnapshot.FromText(testUri, null, source);

        ParsingContext context = await this.GetMockParsingContext(snapshot, diagnosticReporter);

        BlockSyntax syntax = await this.blockParser.Parse(context, diagnosticReporter, CancellationToken.None);

        syntax.OpenBraceToken
            .Should()
            .NotBeNull();

        syntax.CloseBraceToken
            .Should()
            .NotBeNull();

        syntax.OpenBraceToken.Should()
            .BeOfType<SyntaxToken>();

        syntax.CloseBraceToken.Should()
            .BeOfType<SyntaxToken>();

        syntax.OpenBraceToken.IsMissing
            .Should()
            .BeFalse();

        syntax.OpenBraceToken.IsSourceBacked
            .Should()
            .BeTrue();

        syntax.CloseBraceToken.IsMissing
            .Should()
            .BeTrue();

        syntax.CloseBraceToken.IsSourceBacked
            .Should()
            .BeFalse();

        syntax.Statements.Should()
            .NotBeNull();

        syntax.Statements.Should()
            .BeEmpty();

        syntax.Span.Snapshot
            .Should()
            .BeSameAs(snapshot);

        diagnosticReporter.HasErrors()
            .Should()
            .BeTrue();

        SushiDiagnostic diagnostic = diagnosticReporter.ReportDiagnostics()
            .Should()
            .ContainSingle()
            .Which;

        diagnostic
            .Code
            .Should()
            .Be((int)ErrorType.ExpectedSyntax);

        diagnostic
            .Message
            .Should()
            .Be("Expected \"}\" to end statement block.");
    }

    [TestCase(TestName = "BlockParser Should Emit Diagnostic On Unopened Block")]
    public async Task BlockParserShouldEmitDiagnosticOnUnopenedBlock()
    {
        const string source = "}";

        IDiagnosticReporter diagnosticReporter = new DiagnosticReporter();

        SourceSnapshot snapshot = SourceSnapshot.FromText(testUri, null, source);

        ParsingContext context = await this.GetMockParsingContext(snapshot, diagnosticReporter);

        BlockSyntax syntax = await this.blockParser.Parse(context, diagnosticReporter, CancellationToken.None);

        syntax.OpenBraceToken
            .Should()
            .NotBeNull();

        syntax.CloseBraceToken
            .Should()
            .NotBeNull();

        syntax.OpenBraceToken.Should()
            .BeOfType<SyntaxToken>();

        syntax.CloseBraceToken.Should()
            .BeOfType<SyntaxToken>();

        syntax.OpenBraceToken.IsMissing
            .Should()
            .BeTrue();

        syntax.OpenBraceToken.IsSourceBacked
            .Should()
            .BeFalse();

        syntax.CloseBraceToken.IsMissing
            .Should()
            .BeFalse();

        syntax.CloseBraceToken.IsSourceBacked
            .Should()
            .BeTrue();

        syntax.Statements.Should()
            .NotBeNull();

        syntax.Statements.Should()
            .BeEmpty();

        syntax.Span.Snapshot
            .Should()
            .BeSameAs(snapshot);

        diagnosticReporter.HasErrors()
            .Should()
            .BeTrue();

        SushiDiagnostic diagnostic = diagnosticReporter.ReportDiagnostics()
            .Should()
            .ContainSingle()
            .Which;

        diagnostic
            .Code
            .Should()
            .Be((int)ErrorType.ExpectedSyntax);

        diagnostic
            .Message
            .Should()
            .Be("Expected \"{\" to begin statement block.");
    }

    private async Task<ParsingContext> GetMockParsingContext(SourceSnapshot snapshot, IDiagnosticReporter diagnosticReporter)
    {

        LexResult result = await this.sourceLexer.Lex(snapshot, diagnosticReporter, CancellationToken.None);
        ParserCursor cursor = new(result, this.keywordProvider, CancellationToken.None);

        return new ParsingContext(result, cursor, this.keywordProvider);
    }
}
