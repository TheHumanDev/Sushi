using System.Text;
using AwesomeAssertions;
using NUnit.Framework;
using Sushi.Compiler.Analysis;
using Sushi.Compiler.Configuration;
using Sushi.Compiler.Diagnostics;
using Sushi.Core.Analysis;
using Sushi.Core.Diagnostics;
using Sushi.Core.Source;

namespace Sushi.Testing.Compiler.Configuration;

[TestFixture]
public sealed class ProjectReferenceConfigurationTests
{
    private static readonly Uri testUri = new("file:///TestSolution/MainProject/.susproj");

    [TestCase(TestName = "Project References Should Preserve Paths And Source Spans")]
    public async Task ProjectReferencesShouldPreservePathsAndSourceSpans()
    {
        string configuration = CreateConfiguration("""
            [references]
            projects = [
                "../LibraryProject/.susproj",
                "../Utilities/.susproj"
            ]
            """);

        (SourceSnapshot snapshot, ProjectAnalysisResult result, IReadOnlyList<SushiDiagnostic> diagnostics) =
            await Analyze(configuration);

        diagnostics
            .Should()
            .BeEmpty();

        result.Project!.References
            .Should()
            .NotBeNull();

        ProjectReferenceDefinition references = result.Project.References;

        references.Projects.Select(reference => reference.Path)
            .Should()
            .Equal("../LibraryProject/.susproj", "../Utilities/.susproj");

        ProjectReferenceDeclaration first = references.Projects[0];

        int expectedStart = Encoding.UTF8.GetByteCount(
            configuration[..configuration.IndexOf("\"../LibraryProject/.susproj\"", StringComparison.Ordinal)]);

        first.Span.Snapshot
            .Should()
            .BeSameAs(snapshot);

        first.Span.Start
            .Should()
            .Be(expectedStart);

        first.Span.Length
            .Should()
            .Be(Encoding.UTF8.GetByteCount("\"../LibraryProject/.susproj\""));
    }

    [TestCase(TestName = "Project Without References Should Have No Reference Definition")]
    public async Task ProjectWithoutReferencesShouldHaveNoReferenceDefinition()
    {
        (_, ProjectAnalysisResult result, IReadOnlyList<SushiDiagnostic> diagnostics) =
            await Analyze(CreateConfiguration(""));

        diagnostics
            .Should()
            .BeEmpty();

        result.Project
            .Should()
            .NotBeNull();

        result.Project.References
            .Should()
            .BeNull();
    }

    [TestCase(TestName = "Empty Project Reference Array Should Remain Explicitly Declared")]
    public async Task EmptyProjectReferenceArrayShouldRemainExplicitlyDeclared()
    {
        string configuration = CreateConfiguration("""
            [references]
            projects = []
            """);

        (_, ProjectAnalysisResult result, IReadOnlyList<SushiDiagnostic> diagnostics) =
            await Analyze(configuration);

        diagnostics
            .Should()
            .BeEmpty();

        result.Project!.References
            .Should()
            .NotBeNull();

        ProjectReferenceDefinition references = result.Project.References;

        references.Projects
            .Should()
            .BeEmpty();
    }

    [TestCase(TestName = "Project References Should Accept Dotted Configuration")]
    public async Task ProjectReferencesShouldAcceptDottedConfiguration()
    {
        string configuration = CreateConfiguration(rootConfiguration: """
        references.projects = ["../LibraryProject/.susproj"]
        """);

        (_, ProjectAnalysisResult result, IReadOnlyList<SushiDiagnostic> diagnostics) =
            await Analyze(configuration);

        diagnostics
            .Should()
            .BeEmpty();

        result.Project
            .Should()
            .NotBeNull();

        result.Project.References
            .Should()
            .NotBeNull();

        result.Project.References.Projects
            .Should()
            .ContainSingle()
            .Which
            .Path
            .Should()
            .Be("../LibraryProject/.susproj");
    }

    [TestCase(TestName = "Project References Should Reject Missing Projects Property")]
    public async Task ProjectReferencesShouldRejectMissingProjectsProperty()
    {
        string configuration = CreateConfiguration("""
            [references]
            """);

        (_, ProjectAnalysisResult result, IReadOnlyList<SushiDiagnostic> diagnostics) =
            await Analyze(configuration);

        result.Project
            .Should()
            .BeNull();

        diagnostics
            .Should()
            .ContainSingle(diagnostic =>
            diagnostic.IsType(ErrorType.TomlMissingRequiredKey)
            && diagnostic.Message.Contains("references.projects", StringComparison.Ordinal));
    }

    [TestCase(TestName = "Project References Should Reject Non-Array Value")]
    public async Task ProjectReferencesShouldRejectNonArrayValue()
    {
        string configuration = CreateConfiguration("""
            [references]
            projects = "../LibraryProject/.susproj"
            """);

        (_, ProjectAnalysisResult result, IReadOnlyList<SushiDiagnostic> diagnostics) =
            await Analyze(configuration);

        result.Project
            .Should()
            .BeNull();

        diagnostics
            .Should()
            .ContainSingle(diagnostic => diagnostic.IsType(ErrorType.TomlInvalidValueType));
    }

    [TestCase(TestName = "Project References Should Reject Non-String Array Elements")]
    public async Task ProjectReferencesShouldRejectNonStringArrayElements()
    {
        string configuration = CreateConfiguration("""
            [references]
            projects = ["../LibraryProject/.susproj", 42]
            """);

        (SourceSnapshot snapshot, ProjectAnalysisResult result, IReadOnlyList<SushiDiagnostic> diagnostics) =
            await Analyze(configuration);

        result.Project
            .Should()
            .BeNull();

        SushiDiagnostic diagnostic = diagnostics
            .Should()
            .ContainSingle(item => item.IsType(ErrorType.TomlInvalidValueType))
            .Which;

        int expectedStart = Encoding.UTF8.GetByteCount(configuration[..configuration.IndexOf("42", StringComparison.Ordinal)]);

        diagnostic.Span.Snapshot
            .Should()
            .BeSameAs(snapshot);

        diagnostic.Span.Start
            .Should()
            .Be(expectedStart);

        diagnostic.Span.Length
            .Should()
            .Be(2);
    }

    [TestCase(TestName = "Project References Should Reject Unknown Reference Keys")]
    public async Task ProjectReferencesShouldRejectUnknownReferenceKeys()
    {
        string configuration = CreateConfiguration("""
            [references]
            projects = ["../LibraryProject/.susproj"]
            packages = ["Example.Package"]
            """);

        (_, ProjectAnalysisResult result, IReadOnlyList<SushiDiagnostic> diagnostics) =
            await Analyze(configuration);

        result.Project
            .Should()
            .BeNull();

        diagnostics
            .Should()
            .ContainSingle(diagnostic =>
            diagnostic.IsType(ErrorType.TomlUnknownConfigurationKey)
            && diagnostic.Message.Contains("references.packages", StringComparison.Ordinal));
    }

    [TestCase(TestName = "Standalone Project Should Reject Declared Project References")]
    public async Task StandaloneProjectShouldRejectDeclaredProjectReferences()
    {
        string configuration = CreateConfiguration("""
            [references]
            projects = ["../LibraryProject/.susproj"]
            """);

        (SourceSnapshot snapshot, ProjectAnalysisResult result, IReadOnlyList<SushiDiagnostic> diagnostics) =
            await Analyze(configuration);

        diagnostics
            .Should()
            .BeEmpty();

        IDiagnosticReporter standaloneDiagnostics = new DiagnosticReporter();
        ProjectReferenceValidator.ValidateStandalone(result.Project!, standaloneDiagnostics);

        SushiDiagnostic diagnostic = standaloneDiagnostics.ReportDiagnostics()
            .Should()
            .ContainSingle()
            .Which;

        diagnostic.IsType(ErrorType.TomlProjectReferencesRequireSolution)
            .Should()
            .BeTrue();

        diagnostic.Span.Snapshot
            .Should()
            .BeSameAs(snapshot);
    }

    [TestCase(TestName = "Standalone Project Should Reject Even An Empty Declared Reference Array")]
    public async Task StandaloneProjectShouldRejectEvenAnEmptyDeclaredReferenceArray()
    {
        string configuration = CreateConfiguration("""
            [references]
            projects = []
            """);

        (_, ProjectAnalysisResult result, IReadOnlyList<SushiDiagnostic> diagnostics) =
            await Analyze(configuration);

        diagnostics
            .Should()
            .BeEmpty();

        IDiagnosticReporter standaloneDiagnostics = new DiagnosticReporter();
        ProjectReferenceValidator.ValidateStandalone(result.Project!, standaloneDiagnostics);

        standaloneDiagnostics.ReportDiagnostics()
            .Should()
            .ContainSingle(item => item.IsType(ErrorType.TomlProjectReferencesRequireSolution));
    }

    [TestCase(TestName = "Standalone Project Without Reference Declaration Should Remain Valid")]
    public async Task StandaloneProjectWithoutReferenceDeclarationShouldRemainValid()
    {
        (_, ProjectAnalysisResult result, IReadOnlyList<SushiDiagnostic> diagnostics) =
            await Analyze(CreateConfiguration(""));

        diagnostics
            .Should()
            .BeEmpty();

        IDiagnosticReporter standaloneDiagnostics = new DiagnosticReporter();
        ProjectReferenceValidator.ValidateStandalone(result.Project!, standaloneDiagnostics);

        standaloneDiagnostics.ReportDiagnostics()
            .Should()
            .BeEmpty();
    }

    private static async Task<(
        SourceSnapshot Snapshot,
        ProjectAnalysisResult Result,
        IReadOnlyList<SushiDiagnostic> Diagnostics)> Analyze(string configuration)
    {
        SourceSnapshot snapshot = SourceSnapshot.FromText(testUri, null, configuration);
        IDiagnosticReporter reporter = new DiagnosticReporter();

        ProjectAnalysisResult result = (ProjectAnalysisResult)await new ProjectAnalyzer()
            .Analyze(snapshot, reporter, CancellationToken.None);

        return (snapshot, result, reporter.ReportDiagnostics());
    }

    private static string CreateConfiguration(string referenceConfiguration)
        => $"""
            name = "Main Project"
            assembly = "MainProject"
            language-version = "1.0"

            [build]
            default = "debug"

            [build.targets.debug]
            type = "Executable"

            {referenceConfiguration}
            """;

    private static string CreateConfiguration(string referenceConfiguration = "", string rootConfiguration = "")
    => $"""
        name = "Main Project"
        assembly = "MainProject"
        language-version = "1.0"

        {rootConfiguration}

        [build]
        default = "debug"

        [build.targets.debug]
        type = "Executable"

        {referenceConfiguration}
        """;
}
