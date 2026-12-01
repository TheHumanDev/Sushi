using System.Text;
using AwesomeAssertions;
using Microsoft.VisualStudio.TestPlatform.ObjectModel;
using NUnit.Framework;
using Sushi.Compiler.Analysis;
using Sushi.Compiler.Configuration;
using Sushi.Compiler.Diagnostics;
using Sushi.Core.Analysis;
using Sushi.Core.Diagnostics;
using Sushi.Core.Source;

namespace Sushi.Testing.Compiler.Configuration;

[TestFixture]
public sealed class SolutionConfigurationBinderTests
{
    private static readonly Uri testUri = new("file:///TestSolution/.susln");

    [TestCase(TestName = "Bind Should Preserve Solution Name And Declared Project Paths")]
    public void BindShouldPreserveSolutionNameAndDeclaredProjectPaths()
    {
        const string text = """
            name = "Example Solution"

            [projects]
            paths = [
                "MainProject/.susproj",
                "Libraries/*/.susproj"
            ]
            """;

        (_, SolutionConfigurationBindResult result, IReadOnlyList<SushiDiagnostic> diagnostics) = Bind(text);

        diagnostics
            .Should()
            .BeEmpty();

        result.Solution
            .Should()
            .NotBeNull();

        SolutionDefinition solution = result.Solution;

        solution.Name
            .Should()
            .Be("Example Solution");

        solution.ProjectPaths
            .Should()
            .Equal("MainProject/.susproj", "Libraries/*/.susproj");
    }

    [TestCase(TestName = "Bind Should Allow Omitting Optional Solution Name")]
    public void BindShouldAllowOmittingOptionalSolutionName()
    {
        const string text = """
            [projects]
            paths = ["MainProject/.susproj"]
            """;

        (_, SolutionConfigurationBindResult result, IReadOnlyList<SushiDiagnostic> diagnostics) = Bind(text);

        diagnostics.Should().BeEmpty();

        result.Solution
            .Should()
            .NotBeNull();

        SolutionDefinition solution = result.Solution;

        solution.Name
            .Should()
            .BeNull();

        solution.ProjectPaths
            .Should()
            .Equal("MainProject/.susproj");
    }

    [TestCase(TestName = "Bind Should Accept Dotted Solution Configuration")]
    public void BindShouldAcceptDottedSolutionConfiguration()
    {
        const string text = """
            name = "Example Solution"
            projects.paths = ["MainProject/.susproj"]
            """;

        (_, SolutionConfigurationBindResult result, IReadOnlyList<SushiDiagnostic> diagnostics) = Bind(text);

        diagnostics
            .Should()
            .BeEmpty();

        result.Solution
            .Should()
            .NotBeNull();

        result.Solution.ProjectPaths
            .Should()
            .Equal("MainProject/.susproj");
    }

    [TestCase(TestName = "Bind Should Accept Inline Solution Configuration")]
    public void BindShouldAcceptInlineSolutionConfiguration()
    {
        const string text = """
            projects = { paths = ["MainProject/.susproj"] }
            """;

        (_, SolutionConfigurationBindResult result, IReadOnlyList<SushiDiagnostic> diagnostics) = Bind(text);

        diagnostics
            .Should()
            .BeEmpty();

        result.Solution
            .Should()
            .NotBeNull();

        result.Solution.ProjectPaths
            .Should()
            .Equal("MainProject/.susproj");
    }

    [TestCase(TestName = "Bind Should Diagnose Missing Projects Table")]
    public void BindShouldDiagnoseMissingProjectsTable()
    {
        const string text = """name = "Example Solution" """;

        (SourceSnapshot snapshot, SolutionConfigurationBindResult result, IReadOnlyList<SushiDiagnostic> diagnostics) = Bind(text);

        result.Solution
            .Should()
            .BeNull();

        SushiDiagnostic diagnostic = diagnostics
            .Should()
            .ContainSingle()
            .Which;

        diagnostic.IsType(ErrorType.TomlMissingRequiredKey)
            .Should()
            .BeTrue();

        diagnostic.Message
            .Should()
            .Contain("projects");

        diagnostic.Span.Snapshot
            .Should()
            .BeSameAs(snapshot);

        diagnostic.Span.Start
            .Should()
            .Be(snapshot.SourceLength);

        diagnostic.Span.End
            .Should()
            .Be(snapshot.SourceLength);
    }

    [TestCase(TestName = "Bind Should Diagnose Missing Project Paths")]
    public void BindShouldDiagnoseMissingProjectPaths()
    {
        const string text = """
            [projects]
            """;

        (_, SolutionConfigurationBindResult result, IReadOnlyList<SushiDiagnostic> diagnostics) = Bind(text);

        result.Solution
            .Should()
            .BeNull();

        SushiDiagnostic diagnostic = diagnostics
            .Should()
            .ContainSingle()
            .Which;

        diagnostic.IsType(ErrorType.TomlMissingRequiredKey)
            .Should()
            .BeTrue();

        diagnostic.Message
            .Should()
            .Contain("projects.paths");
    }

    [TestCase(TestName = "Bind Should Reject Empty Project Path Array")]
    public void BindShouldRejectEmptyProjectPathArray()
    {
        const string text = """
            [projects]
            paths = []
            """;

        (SourceSnapshot snapshot, SolutionConfigurationBindResult result, IReadOnlyList<SushiDiagnostic> diagnostics) = Bind(text);

        result.Solution
            .Should()
            .BeNull();

        SushiDiagnostic diagnostic = diagnostics
            .Should()
            .ContainSingle()
            .Which;

        diagnostic.IsType(ErrorType.TomlEmptySolutionProjects)
            .Should()
            .BeTrue();
        diagnostic.Span.Snapshot
            .Should()
            .BeSameAs(snapshot);

        diagnostic.Span.Length
            .Should()
            .Be(2);
    }

    [TestCase(TestName = "Bind Should Diagnose Incorrect Configuration Value Types")]
    public void BindShouldDiagnoseIncorrectConfigurationValueTypes()
    {
        const string text = """
            name = 42

            [projects]
            paths = "MainProject/.susproj"
            """;

        (_, SolutionConfigurationBindResult result, IReadOnlyList<SushiDiagnostic> diagnostics) = Bind(text);

        result.Solution
            .Should()
            .BeNull();

        diagnostics
            .Should()
            .HaveCount(2)
            .And
            .OnlyContain(diagnostic => diagnostic.IsType(ErrorType.TomlInvalidValueType));
    }

    [TestCase(TestName = "Bind Should Diagnose Invalid Array Item At Its Own Source Span")]
    public void BindShouldDiagnoseInvalidArrayItemAtItsOwnSourceSpan()
    {
        const string text = """
            [projects]
            paths = [
                "MainProject/.susproj",
                42,
                "LibraryProject/.susproj"
            ]
            """;

        (SourceSnapshot snapshot, SolutionConfigurationBindResult result, IReadOnlyList<SushiDiagnostic> diagnostics) = Bind(text);

        result.Solution
            .Should()
            .BeNull();

        SushiDiagnostic diagnostic = diagnostics
            .Should()
            .ContainSingle()
            .Which;

        int position = Encoding.UTF8.GetByteCount(text[..text.IndexOf("42", StringComparison.Ordinal)]);

        diagnostic.IsType(ErrorType.TomlInvalidValueType)
            .Should()
            .BeTrue();

        diagnostic.Span.Snapshot
            .Should()
            .BeSameAs(snapshot);

        diagnostic.Span.Start
            .Should()
            .Be(position);

        diagnostic.Span.Length
            .Should()
            .Be(2);
    }

    [TestCase(TestName = "Bind Should Reject Unknown Root And Nested Keys")]
    public void BindShouldRejectUnknownRootAndNestedKeys()
    {
        const string text = """
            name = "Example Solution"
            unexpected = true

            [projects]
            paths = ["MainProject/.susproj"]
            unknown = false
            """;

        (_, SolutionConfigurationBindResult result, IReadOnlyList<SushiDiagnostic> diagnostics) = Bind(text);

        result.Solution
            .Should()
            .BeNull();

        diagnostics
            .Should()
            .HaveCount(2)
            .And
            .OnlyContain(diagnostic => diagnostic.IsType(ErrorType.TomlUnknownConfigurationKey));

        diagnostics
            .Should()
            .Contain(diagnostic => diagnostic.Message.Contains("unexpected", StringComparison.Ordinal));
        diagnostics
            .Should()
            .Contain(diagnostic => diagnostic.Message.Contains("projects.unknown", StringComparison.Ordinal));
    }

    [TestCase(TestName = "Bind Should Treat Configuration Keys As Case Sensitive")]
    public void BindShouldTreatConfigurationKeysAsCaseSensitive()
    {
        const string text = """
            [projects]
            Paths = ["MainProject/.susproj"]
            """;

        (_, SolutionConfigurationBindResult result, IReadOnlyList<SushiDiagnostic> diagnostics) = Bind(text);

        result.Solution
            .Should()
            .BeNull();

        diagnostics
            .Should()
            .ContainSingle(diagnostic => diagnostic.IsType(ErrorType.TomlUnknownConfigurationKey));

        diagnostics
            .Should()
            .ContainSingle(diagnostic => diagnostic.IsType(ErrorType.TomlMissingRequiredKey));
    }

    [TestCase(TestName = "Bind Should Not Resolve Project Paths During Schema Analysis")]
    public void BindShouldNotResolveProjectPathsDuringSchemaAnalysis()
    {
        const string text = """
            [projects]
            paths = ["DoesNotExist/.susproj"]
            """;

        (_, SolutionConfigurationBindResult result, IReadOnlyList<SushiDiagnostic> diagnostics) = Bind(text);

        diagnostics
            .Should()
            .BeEmpty();

        result.Solution
            .Should()
            .NotBeNull();

        result.Solution.ProjectPaths
            .Should()
            .Equal("DoesNotExist/.susproj");
    }

    [TestCase(TestName = "Solution Analyzer Should Produce Bound Solution Definition")]
    public async Task SolutionAnalyzerShouldProduceBoundSolutionDefinition()
    {
        const string text = """
            name = "Example Solution"

            [projects]
            paths = ["MainProject/.susproj", "LibraryProject/.susproj"]
            """;

        SourceSnapshot snapshot = SourceSnapshot.FromText(testUri, null, text);
        IDiagnosticReporter reporter = new DiagnosticReporter();

        SolutionAnalysisResult result = (SolutionAnalysisResult)await new SolutionAnalyzer()
            .Analyze(snapshot, reporter, CancellationToken.None);

        reporter
            .ReportDiagnostics()
            .Should()
            .BeEmpty();

        result.Snapshot
            .Should()
            .BeSameAs(snapshot);

        result.Solution
            .Should()
            .NotBeNull();

        result.Solution.Name
            .Should()
            .Be("Example Solution");

        result.Solution.ProjectPaths
            .Should()
            .Equal("MainProject/.susproj", "LibraryProject/.susproj");
    }

    [TestCase(TestName = "Solution Analyzer Should Reject Missing Membership")]
    public async Task SolutionAnalyzerShouldRejectMissingMembership()
    {
        SourceSnapshot snapshot = SourceSnapshot.FromText(testUri, null, """name = "Example Solution" """);
        IDiagnosticReporter reporter = new DiagnosticReporter();

        SolutionAnalysisResult result = (SolutionAnalysisResult)await new SolutionAnalyzer()
            .Analyze(snapshot, reporter, CancellationToken.None);

        result.Solution
            .Should()
            .BeNull();

        reporter.ReportDiagnostics()
            .Should()
            .ContainSingle(diagnostic => diagnostic.IsType(ErrorType.TomlMissingRequiredKey));
    }

    [TestCase(TestName = "Solution Analyzer Should Reject Malformed UTF-8")]
    public async Task SolutionAnalyzerShouldRejectMalformedUTF8()
    {
        SourceSnapshot snapshot = SourceSnapshot.FromUTF8(testUri, null, [0xFF]);
        IDiagnosticReporter reporter = new DiagnosticReporter();

        SolutionAnalysisResult result = (SolutionAnalysisResult)await new SolutionAnalyzer()
            .Analyze(snapshot, reporter, CancellationToken.None);

        result.Solution
            .Should()
            .BeNull();

        reporter.ReportDiagnostics()
            .Should()
            .ContainSingle(diagnostic => diagnostic.IsType(ErrorType.InvalidUtf8));
    }

    [TestCase(TestName = "Bind Should Respect Cancellation")]
    public void BindShouldRespectCancellation()
    {
        SourceSnapshot snapshot = SourceSnapshot.FromText(testUri, null, ValidSolution);
        IDiagnosticReporter reporter = new DiagnosticReporter();
        TomlConfigurationParseResult parsed = TomlConfigurationParser.Parse(snapshot, reporter, CancellationToken.None);

        CancellationToken token = new(canceled: true);

        Action action = () => SolutionConfigurationBinder.Bind(snapshot, reporter, parsed.Document, token);

        action
            .Should()
            .Throw<OperationCanceledException>();
    }

    private static (SourceSnapshot Snapshot, SolutionConfigurationBindResult Result, IReadOnlyList<SushiDiagnostic> Diagnostics) Bind(string text)
    {
        SourceSnapshot snapshot = SourceSnapshot.FromText(testUri, null, text);
        IDiagnosticReporter parserReporter = new DiagnosticReporter();

        TomlConfigurationParseResult parsed =
            TomlConfigurationParser.Parse(snapshot, parserReporter, CancellationToken.None);

        parserReporter.ReportDiagnostics()
            .Should()
            .BeEmpty("schema tests require syntactically valid TOML");

        IDiagnosticReporter binderReporter = new DiagnosticReporter();

        SolutionConfigurationBindResult result =
            SolutionConfigurationBinder.Bind(snapshot, binderReporter, parsed.Document, CancellationToken.None);

        return (snapshot, result, binderReporter.ReportDiagnostics());
    }

    private const string ValidSolution = """
        name = "Example Solution"

        [projects]
        paths = ["MainProject/.susproj"]
        """;
}
