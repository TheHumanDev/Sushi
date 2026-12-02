using System.Text;
using AwesomeAssertions;
using NUnit.Framework;
using Sushi.Compiler.Analysis;
using Sushi.Compiler.Diagnostics;
using Sushi.Core.Analysis;
using Sushi.Core.Diagnostics;
using Sushi.Core.Source;

namespace Sushi.Testing.Compiler.Configuration;

[TestFixture]
public sealed class SolutionMembershipResolverTests
{
    [TestCase(TestName = "Solution Membership Should Resolve Literal Projects In Distinct Descendant Directories")]
    public async Task SolutionMembershipShouldResolveLiteralProjectsInDistinctDescendantDirectories()
    {
        string directory = CreateTemporaryDirectory();

        try
        {
            string main = CreateFile(directory, "MainProject/.susproj", "");
            string library = CreateFile(directory, "LibraryProject/.susproj", "");

            const string configuration = """
                name = "Test Solution"

                [projects]
                paths = [
                    "MainProject/.susproj",
                    "LibraryProject/.susproj"
                ]
                """;

            (_, SolutionAnalysisResult result, IReadOnlyList<SushiDiagnostic> diagnostics) =
                await Analyze(directory, configuration);

            diagnostics
                .Should()
                .BeEmpty();

            result.Solution
                .Should()
                .NotBeNull();

            result.Membership
                .Should()
                .NotBeNull();

            SolutionMembershipResolutionResult membership = result.Membership;

            membership.IsValid
                .Should()
                .BeTrue();

            membership.ResolvedProjectPaths
                .Should()
                .Equal(main, library);
        }
        finally
        {
            Directory.Delete(directory, recursive: true);
        }
    }

    [TestCase(TestName = "Solution Membership Should Expand Recursive And Single Character Globs")]
    public async Task SolutionMembershipShouldExpandRecursiveAndSingleCharacterGlobs()
    {
        string directory = CreateTemporaryDirectory();

        try
        {
            string first = CreateFile(directory, "Projects/P1/.susproj", "");
            string second = CreateFile(directory, "Projects/P2/.susproj", "");
            string deep = CreateFile(directory, "Projects/Deep/Nested/.susproj", "");
            CreateFile(directory, "Other/.susproj", "");

            const string configuration = """
                [projects]
                paths = [
                    "Projects/P?/.susproj",
                    "Projects/Deep/**/*.susproj"
                ]
                """;

            (_, SolutionAnalysisResult result, IReadOnlyList<SushiDiagnostic> diagnostics) =
                await Analyze(directory, configuration);

            diagnostics
                .Should()
                .BeEmpty();

            result.Membership
                .Should()
                .NotBeNull();

            SolutionMembershipResolutionResult membership = result.Membership;

            membership.IsValid
                .Should()
                .BeTrue();

            membership.ResolvedProjectPaths
                .Should()
                .Equal(first, second, deep);
        }
        finally
        {
            Directory.Delete(directory, recursive: true);
        }
    }

    [TestCase(TestName = "Solution Membership Should Allow Absolute Paths Within The Solution Root")]
    public async Task SolutionMembershipShouldAllowAbsolutePathsWithinTheSolutionRoot()
    {
        string directory = CreateTemporaryDirectory();

        try
        {
            string projectPath = CreateFile(directory, "Application/.susproj", "");

            string configuration = $"""
                [projects]
                paths = ["{projectPath.Replace('\\', '/')}"]
                """;

            (_, SolutionAnalysisResult result, IReadOnlyList<SushiDiagnostic> diagnostics) =
                await Analyze(directory, configuration);

            diagnostics
                .Should()
                .BeEmpty();

            result.Membership
                .Should()
                .NotBeNull();

            SolutionMembershipResolutionResult membership = result.Membership;

            membership.IsValid
                .Should()
                .BeTrue();

            membership.ResolvedProjectPaths
                .Should()
                .Equal(projectPath);
        }
        finally
        {
            Directory.Delete(directory, recursive: true);
        }
    }

    [TestCase(TestName = "Missing Literal Project Should Report Its Source Span And Preserve Valid Members")]
    public async Task MissingLiteralProjectShouldReportItsSourceSpanAndPreserveValidMembers()
    {
        string directory = CreateTemporaryDirectory();

        try
        {
            string existing = CreateFile(directory, "Application/.susproj", "");

            const string configuration = """
                [projects]
                paths = [
                    "Application/.susproj",
                    "Missing/.susproj"
                ]
                """;

            (SourceSnapshot snapshot, SolutionAnalysisResult result, IReadOnlyList<SushiDiagnostic> diagnostics) =
                await Analyze(directory, configuration);

            result.Membership
                .Should()
                .NotBeNull();

            SolutionMembershipResolutionResult membership = result.Membership;

            membership.IsValid
                .Should()
                .BeFalse();

            membership.ResolvedProjectPaths
                .Should()
                .Equal(existing);

            SushiDiagnostic diagnostic = diagnostics
                .Should()
                .ContainSingle(item => item.IsType(ErrorType.TomlMissingSolutionProject))
                .Which;

            int expectedStart = Encoding.UTF8.GetByteCount(
                configuration[..configuration.IndexOf("\"Missing/.susproj\"", StringComparison.Ordinal)]);

            diagnostic.Span.Snapshot
                .Should()
                .BeSameAs(snapshot);

            diagnostic.Span.Start
                .Should()
                .Be(expectedStart);

            diagnostic.Span.Length
                .Should()
                .Be(Encoding.UTF8.GetByteCount("\"Missing/.susproj\""));
        }
        finally
        {
            Directory.Delete(directory, recursive: true);
        }
    }

    [TestCase(TestName = "Unmatched Glob Should Warn Without Invalidating Other Membership")]
    public async Task UnmatchedGlobShouldWarnWithoutInvalidatingOtherMembership()
    {
        string directory = CreateTemporaryDirectory();

        try
        {
            string project = CreateFile(directory, "Application/.susproj", "");

            const string configuration = """
                [projects]
                paths = [
                    "Application/.susproj",
                    "Missing/**/*.susproj"
                ]
                """;

            (_, SolutionAnalysisResult result, IReadOnlyList<SushiDiagnostic> diagnostics) =
                await Analyze(directory, configuration);

            result.Membership
                .Should()
                .NotBeNull();

            SolutionMembershipResolutionResult membership = result.Membership;

            membership.IsValid
                .Should()
                .BeTrue();

            membership.ResolvedProjectPaths
                .Should()
                .Equal(project);

            diagnostics
                .Should()
                .ContainSingle(item => item.IsType(WarningType.TomlUnmatchedSolutionProjectGlob));

            diagnostics
                .Should()
                .OnlyContain(item => item.Severity == DiagnosticSeverity.Warning);
        }
        finally
        {
            Directory.Delete(directory, recursive: true);
        }
    }

    [TestCase(TestName = "Duplicate Normalized Membership Should Warn And Retain One Project")]
    public async Task DuplicateNormalizedMembershipShouldWarnAndRetainOneProject()
    {
        string directory = CreateTemporaryDirectory();

        try
        {
            string project = CreateFile(directory, "Application/.susproj", "");

            const string configuration = """
                [projects]
                paths = [
                    "./Application/.susproj",
                    "Application/../Application/.susproj"
                ]
                """;

            (_, SolutionAnalysisResult result, IReadOnlyList<SushiDiagnostic> diagnostics) =
                await Analyze(directory, configuration);

            result.Membership
                .Should()
                .NotBeNull();

            SolutionMembershipResolutionResult membership = result.Membership;

            membership.IsValid
                .Should()
                .BeTrue();

            membership.ResolvedProjectPaths
                .Should()
                .Equal(project);

            diagnostics
                .Should()
                .ContainSingle(item => item.IsType(WarningType.TomlRedundantSolutionProject));
        }
        finally
        {
            Directory.Delete(directory, recursive: true);
        }
    }

    [TestCase(TestName = "Overlapping Literal And Glob Membership Should Warn Only For Duplicate Projects")]
    public async Task OverlappingLiteralAndGlobMembershipShouldWarnOnlyForDuplicateProjects()
    {
        string directory = CreateTemporaryDirectory();

        try
        {
            string first = CreateFile(directory, "Application/.susproj", "");
            string second = CreateFile(directory, "Library/.susproj", "");

            const string configuration = """
                [projects]
                paths = [
                    "Application/.susproj",
                    "*/.susproj"
                ]
                """;

            (_, SolutionAnalysisResult result, IReadOnlyList<SushiDiagnostic> diagnostics) =
                await Analyze(directory, configuration);

            result.Membership
                .Should()
                .NotBeNull();

            SolutionMembershipResolutionResult membership = result.Membership;

            membership.IsValid
                .Should()
                .BeTrue();

            membership.ResolvedProjectPaths
                .Should()
                .Equal(first, second);

            diagnostics
                .Should()
                .ContainSingle(item => item.IsType(WarningType.TomlRedundantSolutionProject));
        }
        finally
        {
            Directory.Delete(directory, recursive: true);
        }
    }

    [TestCase(TestName = "Solution Without Any Resolved Projects Should Be Invalid")]
    public async Task SolutionWithoutAnyResolvedProjectsShouldBeInvalid()
    {
        string directory = CreateTemporaryDirectory();

        try
        {
            const string configuration = """
                [projects]
                paths = ["Missing/**/*.susproj"]
                """;

            (_, SolutionAnalysisResult result, IReadOnlyList<SushiDiagnostic> diagnostics) =
                await Analyze(directory, configuration);

            result.Membership
                .Should()
                .NotBeNull();

            SolutionMembershipResolutionResult membership = result.Membership;

            membership.IsValid
                .Should()
                .BeFalse();

            membership.ResolvedProjectPaths
                .Should()
                .BeEmpty();

            diagnostics
                .Should()
                .ContainSingle(item => item.IsType(WarningType.TomlUnmatchedSolutionProjectGlob));

            diagnostics
                .Should()
                .ContainSingle(item => item.IsType(ErrorType.TomlNoResolvedSolutionProjects));
        }
        finally
        {
            Directory.Delete(directory, recursive: true);
        }
    }

    [TestCase(TestName = "Project Path Escaping The Solution Root Should Be Rejected")]
    public async Task ProjectPathEscapingTheSolutionRootShouldBeRejected()
    {
        string directory = CreateTemporaryDirectory();

        try
        {
            string project = CreateFile(directory, "Application/.susproj", "");

            const string configuration = """
                [projects]
                paths = [
                    "Application/.susproj",
                    "../Outside/.susproj"
                ]
                """;

            (_, SolutionAnalysisResult result, IReadOnlyList<SushiDiagnostic> diagnostics) =
                await Analyze(directory, configuration);

            result.Membership
                .Should()
                .NotBeNull();

            SolutionMembershipResolutionResult membership = result.Membership;

            membership.IsValid
                .Should()
                .BeFalse();

            membership.ResolvedProjectPaths
                .Should()
                .Equal(project);

            diagnostics
                .Should()
                .ContainSingle(item => item.IsType(ErrorType.TomlInvalidSolutionProjectPath));
        }
        finally
        {
            Directory.Delete(directory, recursive: true);
        }
    }

    [TestCase(TestName = "Project Beside The Solution File Should Be Rejected")]
    public async Task ProjectBesideTheSolutionFileShouldBeRejected()
    {
        string directory = CreateTemporaryDirectory();

        try
        {
            CreateFile(directory, ".susproj", "");
            string descendant = CreateFile(directory, "Application/.susproj", "");

            const string configuration = """
                [projects]
                paths = [
                    ".susproj",
                    "Application/.susproj"
                ]
                """;

            (_, SolutionAnalysisResult result, IReadOnlyList<SushiDiagnostic> diagnostics) =
                await Analyze(directory, configuration);

            result.Membership
                .Should()
                .NotBeNull();

            SolutionMembershipResolutionResult membership = result.Membership;

            membership.IsValid
                .Should()
                .BeFalse();

            membership.ResolvedProjectPaths
                .Should()
                .Equal(descendant);

            diagnostics
                .Should()
                .ContainSingle(item => item.IsType(ErrorType.TomlInvalidSolutionProjectLayout));
        }
        finally
        {
            Directory.Delete(directory, recursive: true);
        }
    }

    [TestCase(TestName = "Nested Member Projects Should Be Rejected")]
    public async Task NestedMemberProjectsShouldBeRejected()
    {
        string directory = CreateTemporaryDirectory();

        try
        {
            string outer = CreateFile(directory, "Outer/.susproj", "");
            CreateFile(directory, "Outer/Inner/.susproj", "");

            const string configuration = """
                [projects]
                paths = [
                    "Outer/Inner/.susproj",
                    "Outer/.susproj"
                ]
                """;

            (_, SolutionAnalysisResult result, IReadOnlyList<SushiDiagnostic> diagnostics) =
                await Analyze(directory, configuration);

            result.Membership
                .Should()
                .NotBeNull();

            SolutionMembershipResolutionResult membership = result.Membership;

            membership.IsValid
                .Should()
                .BeFalse();

            membership.ResolvedProjectPaths
                .Should()
                .Equal(outer);

            diagnostics
                .Should()
                .ContainSingle(item => item.IsType(ErrorType.TomlInvalidSolutionProjectLayout));
        }
        finally
        {
            Directory.Delete(directory, recursive: true);
        }
    }

    [TestCase(TestName = "Multiple Member Projects In One Directory Should Be Rejected")]
    public async Task MultipleMemberProjectsInOneDirectoryShouldBeRejected()
    {
        string directory = CreateTemporaryDirectory();

        try
        {
            string first = CreateFile(directory, "Application/First.susproj", "");
            CreateFile(directory, "Application/Second.susproj", "");

            const string configuration = """
                [projects]
                paths = [
                    "Application/First.susproj",
                    "Application/Second.susproj"
                ]
                """;

            (_, SolutionAnalysisResult result, IReadOnlyList<SushiDiagnostic> diagnostics) =
                await Analyze(directory, configuration);

            result.Membership
                .Should()
                .NotBeNull();

            SolutionMembershipResolutionResult membership = result.Membership;

            membership.IsValid
                .Should()
                .BeFalse();

            membership.ResolvedProjectPaths
                .Should()
                .Equal(first);

            diagnostics
                .Should()
                .ContainSingle(item => item.IsType(ErrorType.TomlInvalidSolutionProjectLayout));
        }
        finally
        {
            Directory.Delete(directory, recursive: true);
        }
    }

    [TestCase(TestName = "Nested Solution Should Invalidate Membership Without Discarding Projects")]
    public async Task NestedSolutionShouldInvalidateMembershipWithoutDiscardingProjects()
    {
        string directory = CreateTemporaryDirectory();

        try
        {
            string project = CreateFile(directory, "Application/.susproj", "");
            CreateFile(directory, "Nested/.susln", "");

            const string configuration = """
                [projects]
                paths = ["Application/.susproj"]
                """;

            (_, SolutionAnalysisResult result, IReadOnlyList<SushiDiagnostic> diagnostics) =
                await Analyze(directory, configuration);

            result.Membership
                .Should()
                .NotBeNull();

            SolutionMembershipResolutionResult membership = result.Membership;

            membership.IsValid
                .Should()
                .BeFalse();

            membership.ResolvedProjectPaths
                .Should()
                .Equal(project);

            diagnostics
                .Should()
                .ContainSingle(item => item.IsType(ErrorType.TomlInvalidSolutionProjectLayout));
        }
        finally
        {
            Directory.Delete(directory, recursive: true);
        }
    }

    [TestCase(TestName = "Unsupported Glob Syntax Should Be Rejected")]
    public async Task UnsupportedGlobSyntaxShouldBeRejected()
    {
        string directory = CreateTemporaryDirectory();

        try
        {
            string project = CreateFile(directory, "Application/.susproj", "");

            const string configuration = """
                [projects]
                paths = [
                    "Application/.susproj",
                    "Projects/[AB]*/.susproj"
                ]
                """;

            (_, SolutionAnalysisResult result, IReadOnlyList<SushiDiagnostic> diagnostics) =
                await Analyze(directory, configuration);

            result.Membership
                .Should()
                .NotBeNull();

            SolutionMembershipResolutionResult membership = result.Membership;

            membership.IsValid
                .Should()
                .BeFalse();

            membership.ResolvedProjectPaths
                .Should()
                .Equal(project);

            diagnostics
                .Should()
                .ContainSingle(item => item.IsType(ErrorType.TomlInvalidSolutionProjectPath));
        }
        finally
        {
            Directory.Delete(directory, recursive: true);
        }
    }

    [TestCase(TestName = "Existing Invalid Project Should Remain A Member Without Duplicating Its Diagnostics")]
    public async Task ExistingInvalidProjectShouldRemainAMemberWithoutDuplicatingItsDiagnostics()
    {
        string directory = CreateTemporaryDirectory();

        try
        {
            string project = CreateFile(directory, "Application/.susproj", "not valid TOML @");

            const string configuration = """
                [projects]
                paths = ["Application/.susproj"]
                """;

            (_, SolutionAnalysisResult result, IReadOnlyList<SushiDiagnostic> diagnostics) =
                await Analyze(directory, configuration);

            diagnostics
                .Should()
                .BeEmpty();

            result.Membership
                .Should()
                .NotBeNull();

            SolutionMembershipResolutionResult membership = result.Membership;

            membership.IsValid
                .Should()
                .BeTrue();

            membership.ResolvedProjectPaths
                .Should()
                .Equal(project);
        }
        finally
        {
            Directory.Delete(directory, recursive: true);
        }
    }

    [TestCase(TestName = "Membership Analysis Should Not Publish Diagnostics When Cancelled")]
    public async Task MembershipAnalysisShouldNotPublishDiagnosticsWhenCancelled()
    {
        string directory = CreateTemporaryDirectory();

        try
        {
            string configuration = """
                [projects]
                paths = ["Application/.susproj"]
                """;

            string solutionPath = CreateFile(directory, ".susln", configuration);
            SourceSnapshot snapshot = SourceSnapshot.FromText(new Uri(solutionPath), null, configuration);
            IDiagnosticReporter reporter = new DiagnosticReporter();
            CancellationToken cancellationToken = new(canceled: true);

            Func<Task> action = async () =>
                await SolutionAnalyzer.AnalyzeWithMembership(snapshot, reporter, cancellationToken);

            await action
                .Should()
                .ThrowAsync<OperationCanceledException>();

            reporter.ReportDiagnostics()
                .Should()
                .BeEmpty();
        }
        finally
        {
            Directory.Delete(directory, recursive: true);
        }
    }

    private static async Task<(
        SourceSnapshot Snapshot,
        SolutionAnalysisResult Result,
        IReadOnlyList<SushiDiagnostic> Diagnostics)> Analyze(string directory, string configuration)
    {
        string solutionPath = CreateFile(directory, ".susln", configuration);
        SourceSnapshot snapshot = SourceSnapshot.FromText(new Uri(solutionPath), null, configuration);
        IDiagnosticReporter reporter = new DiagnosticReporter();

        SolutionAnalysisResult result = await SolutionAnalyzer.AnalyzeWithMembership(snapshot, reporter, CancellationToken.None);

        return (snapshot, result, reporter.ReportDiagnostics());
    }

    private static string CreateTemporaryDirectory()
    {
        string directory = Path.Combine(Path.GetTempPath(), $"SushiSolutionMembership-{Guid.NewGuid():N}");
        Directory.CreateDirectory(directory);
        return directory;
    }

    private static string CreateFile(string directory, string relativePath, string contents)
    {
        string path = Path.Combine(directory, relativePath.Replace('/', Path.DirectorySeparatorChar));
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        File.WriteAllText(path, contents);
        return path;
    }
}
