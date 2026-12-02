using AwesomeAssertions;
using NUnit.Framework;
using Sushi.Compiler;
using Sushi.Compiler.Analysis;
using Sushi.Compiler.Configuration;
using Sushi.Compiler.Diagnostics;
using Sushi.Compiler.Lexing;
using Sushi.Compiler.Parsing;
using Sushi.Compiler.Semantics;
using Sushi.Compiler.Source;
using Sushi.Core;
using Sushi.Core.Analysis;
using Sushi.Core.Configuration;
using Sushi.Core.Diagnostics;
using Sushi.Core.Lexing;
using Sushi.Core.Source;

namespace Sushi.Testing.Compiler.Configuration;

[TestFixture]
public sealed class SolutionProjectGraphResolverTests
{
    [TestCase(TestName = "Project Graph Should Resolve An Explicit Sibling Project Reference")]
    public async Task ProjectGraphShouldResolveAnExplicitSiblingProjectReference()
    {
        string directory = CreateTemporaryDirectory();

        try
        {
            string main = CreateProject(directory, "Main", ["../Library/.susproj"]);
            string library = CreateProject(directory, "Library");

            (_, SolutionProjectGraphResult graph, IReadOnlyList<SushiDiagnostic> diagnostics) =
                await AnalyzeGraph(directory, "Main/.susproj", "Library/.susproj");

            diagnostics
                .Should()
                .BeEmpty();

            graph.IsValid
                .Should()
                .BeTrue();

            graph.Projects
                .Should()
                .HaveCount(2);

            ResolvedSolutionProject mainProject = graph.Projects.Single(project => project.Path == main);

            mainProject.Dependencies
                .Should()
                .Equal(library);

            graph.DependencyFirstProjectPaths
                .Should()
                .Equal(library, main);
        }
        finally
        {
            Directory.Delete(directory, recursive: true);
        }
    }

    [TestCase(TestName = "Unrelated Solution Members Should Not Become Implicit Dependencies")]
    public async Task UnrelatedSolutionMembersShouldNotBecomeImplicitDependencies()
    {
        string directory = CreateTemporaryDirectory();

        try
        {
            string first = CreateProject(directory, "Alpha");
            string second = CreateProject(directory, "Beta");

            (_, SolutionProjectGraphResult graph, IReadOnlyList<SushiDiagnostic> diagnostics) =
                await AnalyzeGraph(directory, "Beta/.susproj", "Alpha/.susproj");

            diagnostics
                .Should()
                .BeEmpty();

            graph.IsValid
                .Should()
                .BeTrue();

            graph.Projects
                .Should()
                .OnlyContain(project => project.Dependencies.Count == 0);

            graph.DependencyFirstProjectPaths
                .Should()
                .Equal(first, second);
        }
        finally
        {
            Directory.Delete(directory, recursive: true);
        }
    }

    [TestCase(TestName = "Dependency-First Ordering Should Handle Transitive And Shared Dependencies")]
    public async Task DependencyFirstOrderingShouldHandleTransitiveAndSharedDependencies()
    {
        string directory = CreateTemporaryDirectory();

        try
        {
            string app = CreateProject(directory, "App", ["../Right/.susproj", "../Left/.susproj"]);
            string left = CreateProject(directory, "Left", ["../Base/.susproj"]);
            string right = CreateProject(directory, "Right", ["../Base/.susproj"]);
            string baseProject = CreateProject(directory, "Base");

            (_, SolutionProjectGraphResult graph, IReadOnlyList<SushiDiagnostic> diagnostics) =
                await AnalyzeGraph(directory, "App/.susproj", "Right/.susproj", "Base/.susproj", "Left/.susproj");

            diagnostics
                .Should()
                .BeEmpty();

            graph.IsValid
                .Should()
                .BeTrue();

            graph.DependencyFirstProjectPaths
                .Should()
                .Equal(baseProject, left, right, app);
        }
        finally
        {
            Directory.Delete(directory, recursive: true);
        }
    }

    [TestCase(TestName = "Duplicate References Should Produce Only One Dependency Edge")]
    public async Task DuplicateReferencesShouldProduceOnlyOneDependencyEdge()
    {
        string directory = CreateTemporaryDirectory();

        try
        {
            string main = CreateProject(directory, "Main", [
                "../Library/.susproj",
                "../Library/./.susproj"
            ]);

            string library = CreateProject(directory, "Library");

            (_, SolutionProjectGraphResult graph, IReadOnlyList<SushiDiagnostic> diagnostics) =
                await AnalyzeGraph(directory, "Main/.susproj", "Library/.susproj");

            diagnostics
                .Should()
                .BeEmpty();

            graph.IsValid
                .Should()
                .BeTrue();

            ResolvedSolutionProject project = graph.Projects.Single(item => item.Path == main);

            project.Dependencies
                .Should()
                .Equal(library);

            graph.DependencyFirstProjectPaths
                .Should()
                .Equal(library, main);
        }
        finally
        {
            Directory.Delete(directory, recursive: true);
        }
    }

    [TestCase(TestName = "Reference To Existing Project Outside Solution Membership Should Be Rejected")]
    public async Task ReferenceToExistingProjectOutsideSolutionMembershipShouldBeRejected()
    {
        string directory = CreateTemporaryDirectory();

        try
        {
            string main = CreateProject(directory, "Main", ["../Unlisted/.susproj"]);
            CreateProject(directory, "Unlisted");

            (_, SolutionProjectGraphResult graph, IReadOnlyList<SushiDiagnostic> diagnostics) =
                await AnalyzeGraph(directory, "Main/.susproj");

            graph.IsValid
                .Should()
                .BeFalse();

            graph.DependencyFirstProjectPaths
                .Should()
                .BeEmpty();

            graph.Projects
                .Should()
                .ContainSingle()
                .Which
                .Path
                .Should()
                .Be(main);

            diagnostics
                .Should()
                .ContainSingle(item => item.IsType(ErrorType.TomlProjectReferenceOutsideSolution));
        }
        finally
        {
            Directory.Delete(directory, recursive: true);
        }
    }

    [TestCase(TestName = "Missing Project Reference Should Produce A Source-Backed Diagnostic")]
    public async Task MissingProjectReferenceShouldProduceASourceBackedDiagnostic()
    {
        string directory = CreateTemporaryDirectory();

        try
        {
            string main = CreateProject(directory, "Main", ["../Missing/.susproj"]);

            (_, SolutionProjectGraphResult graph, IReadOnlyList<SushiDiagnostic> diagnostics) =
                await AnalyzeGraph(directory, "Main/.susproj");

            graph.IsValid
                .Should()
                .BeFalse();

            SushiDiagnostic diagnostic = diagnostics
                .Should()
                .ContainSingle(item => item.IsType(ErrorType.TomlMissingProjectReference))
                .Which;

            diagnostic.Span.Snapshot.Uri.LocalPath
                .Should()
                .Be(main);

            diagnostic.Span.Length
                .Should()
                .BePositive();
        }
        finally
        {
            Directory.Delete(directory, recursive: true);
        }
    }

    [TestCase(TestName = "Reference Escaping The Solution Root Should Be Rejected")]
    public async Task ReferenceEscapingTheSolutionRootShouldBeRejected()
    {
        string directory = CreateTemporaryDirectory();

        try
        {
            CreateProject(directory, "Main", ["../../Outside/.susproj"]);

            (_, SolutionProjectGraphResult graph, IReadOnlyList<SushiDiagnostic> diagnostics) =
                await AnalyzeGraph(directory, "Main/.susproj");

            graph.IsValid
                .Should()
                .BeFalse();

            diagnostics
                .Should()
                .ContainSingle(item => item.IsType(ErrorType.TomlInvalidProjectReference));
        }
        finally
        {
            Directory.Delete(directory, recursive: true);
        }
    }

    [TestCase(TestName = "Glob Based Project References Should Be Rejected")]
    public async Task GlobBasedProjectReferencesShouldBeRejected()
    {
        string directory = CreateTemporaryDirectory();

        try
        {
            CreateProject(directory, "Main", ["../Libraries/*/.susproj"]);
            CreateProject(directory, "Libraries/Core");

            (_, SolutionProjectGraphResult graph, IReadOnlyList<SushiDiagnostic> diagnostics) =
                await AnalyzeGraph(directory, "Main/.susproj", "Libraries/Core/.susproj");

            graph.IsValid
                .Should()
                .BeFalse();

            diagnostics
                .Should()
                .ContainSingle(item => item.IsType(ErrorType.TomlInvalidProjectReference));
        }
        finally
        {
            Directory.Delete(directory, recursive: true);
        }
    }

    [TestCase(TestName = "Reference To A File That Is Not A Project Should Be Rejected")]
    public async Task ReferenceToAFileThatIsNotAProjectShouldBeRejected()
    {
        string directory = CreateTemporaryDirectory();

        try
        {
            CreateProject(directory, "Main", ["../Library/README.txt"]);
            CreateFile(directory, "Library/README.txt", "");

            (_, SolutionProjectGraphResult graph, IReadOnlyList<SushiDiagnostic> diagnostics) =
                await AnalyzeGraph(directory, "Main/.susproj");

            graph.IsValid
                .Should()
                .BeFalse();

            diagnostics
                .Should()
                .ContainSingle(item => item.IsType(ErrorType.TomlInvalidProjectReference));
        }
        finally
        {
            Directory.Delete(directory, recursive: true);
        }
    }

    [TestCase(TestName = "Direct Self-Reference Should Be Diagnosed As A Cycle")]
    public async Task DirectSelfReferenceShouldBeDiagnosedAsACycle()
    {
        string directory = CreateTemporaryDirectory();

        try
        {
            CreateProject(directory, "Main", ["./.susproj"]);

            (_, SolutionProjectGraphResult graph, IReadOnlyList<SushiDiagnostic> diagnostics) =
                await AnalyzeGraph(directory, "Main/.susproj");

            graph.IsValid
                .Should()
                .BeFalse();

            graph.DependencyFirstProjectPaths
                .Should()
                .BeEmpty();

            diagnostics
                .Should()
                .ContainSingle(item => item.IsType(ErrorType.TomlProjectReferenceCycle));
        }
        finally
        {
            Directory.Delete(directory, recursive: true);
        }
    }

    [TestCase(TestName = "Indirect Project Reference Cycle Should Be Diagnosed")]
    public async Task IndirectProjectReferenceCycleShouldBeDiagnosed()
    {
        string directory = CreateTemporaryDirectory();

        try
        {
            CreateProject(directory, "Alpha", ["../Beta/.susproj"]);
            CreateProject(directory, "Beta", ["../Gamma/.susproj"]);
            CreateProject(directory, "Gamma", ["../Alpha/.susproj"]);

            (_, SolutionProjectGraphResult graph, IReadOnlyList<SushiDiagnostic> diagnostics) =
                await AnalyzeGraph(directory, "Alpha/.susproj", "Beta/.susproj", "Gamma/.susproj");

            graph.IsValid
                .Should()
                .BeFalse();

            graph.DependencyFirstProjectPaths
                .Should()
                .BeEmpty();

            diagnostics
                .Should()
                .ContainSingle(item => item.IsType(ErrorType.TomlProjectReferenceCycle));
        }
        finally
        {
            Directory.Delete(directory, recursive: true);
        }
    }

    [TestCase(TestName = "Invalid Member Project Should Retain Other Valid Projects")]
    public async Task InvalidMemberProjectShouldRetainOtherValidProjects()
    {
        string directory = CreateTemporaryDirectory();

        try
        {
            string valid = CreateProject(directory, "Valid");
            string invalid = CreateFile(directory, "Invalid/.susproj", "broken = @");

            (_, SolutionProjectGraphResult graph, IReadOnlyList<SushiDiagnostic> diagnostics) =
                await AnalyzeGraph(directory, "Valid/.susproj", "Invalid/.susproj");

            graph.IsValid
                .Should()
                .BeFalse();

            graph.DependencyFirstProjectPaths
                .Should()
                .BeEmpty();

            graph.Projects
                .Should()
                .ContainSingle()
                .Which
                .Path
                .Should()
                .Be(valid);

            diagnostics
                .Should()
                .Contain(item =>
                item.IsType(ErrorType.TomlSyntaxError)
                && item.Span.Snapshot.Uri.LocalPath == invalid);
        }
        finally
        {
            Directory.Delete(directory, recursive: true);
        }
    }

    [TestCase(TestName = "Invalid Referenced Project Should Not Be Misreported As Missing")]
    public async Task InvalidReferencedProjectShouldNotBeMisreportedAsMissing()
    {
        string directory = CreateTemporaryDirectory();

        try
        {
            string main = CreateProject(directory, "Main", ["../Invalid/.susproj"]);
            string invalid = CreateFile(directory, "Invalid/.susproj", "broken = @");

            (_, SolutionProjectGraphResult graph, IReadOnlyList<SushiDiagnostic> diagnostics) =
                await AnalyzeGraph(directory, "Main/.susproj", "Invalid/.susproj");

            graph.IsValid
                .Should()
                .BeFalse();

            graph.Projects
                .Should()
                .ContainSingle()
                .Which
                .Path
                .Should()
                .Be(main);

            diagnostics
                .Should()
                .Contain(item =>
                item.IsType(ErrorType.TomlSyntaxError)
                && item.Span.Snapshot.Uri.LocalPath == invalid);

            diagnostics
                .Should()
                .NotContain(item =>
                item.IsType(ErrorType.TomlMissingProjectReference)
                || item.IsType(ErrorType.TomlProjectReferenceOutsideSolution));
        }
        finally
        {
            Directory.Delete(directory, recursive: true);
        }
    }

    [TestCase(TestName = "Existing Solution Fixture Should Resolve Its Explicit Project Graph")]
    public async Task ExistingSolutionFixtureShouldResolveItsExplicitProjectGraph()
    {
        string directory = CreateTemporaryDirectory();

        try
        {
            string main = CreateProject(directory, "Main", ["../Library/.susproj"]);
            string library = CreateProject(directory, "Library");

            const string configuration = """
                name = "Example Solution"

                [projects]
                paths = [
                    "Main/.susproj",
                    "Library/.susproj"
                ]
                """;

            (_, SolutionProjectGraphResult graph, IReadOnlyList<SushiDiagnostic> diagnostics) =
                await AnalyzeGraphConfiguration(directory, configuration);

            diagnostics
                .Should()
                .BeEmpty();

            graph.IsValid
                .Should()
                .BeTrue();

            graph.DependencyFirstProjectPaths
                .Should()
                .Equal(library, main);
        }
        finally
        {
            Directory.Delete(directory, recursive: true);
        }
    }

    [TestCase(TestName = "Cancelled Graph Resolution Should Not Publish Additional Diagnostics")]
    public async Task CancelledGraphResolutionShouldNotPublishAdditionalDiagnostics()
    {
        string directory = CreateTemporaryDirectory();

        try
        {
            CreateProject(directory, "Main");

            string solutionPath = CreateFile(directory, ".susln", """
                [projects]
                paths = ["Main/.susproj"]
                """);

            byte[] bytes = await File.ReadAllBytesAsync(solutionPath);
            SourceSnapshot snapshot = SourceSnapshot.FromUTF8(new Uri(solutionPath), null, bytes);

            IDiagnosticReporter reporter = new DiagnosticReporter();

            SolutionAnalysisResult solution = await SolutionAnalyzer.AnalyzeWithMembership(
                snapshot, reporter, CancellationToken.None);

            reporter.ReportDiagnostics()
                .Should()
                .BeEmpty();

            CancellationToken cancelled = new(canceled: true);

            Func<Task> action = async () => await SolutionProjectGraphResolver.ResolveAsync(
                solution, CreateSourceLoader(), reporter, cancelled);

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

    private static Task<(
        SolutionAnalysisResult Solution,
        SolutionProjectGraphResult Graph,
        IReadOnlyList<SushiDiagnostic> Diagnostics)> AnalyzeGraph(string directory, params string[] projectPaths)
    {
        string paths = string.Join(", ", projectPaths.Select(path => $"\"{path}\""));
        string configuration = $"[projects]\npaths = [{paths}]";

        return AnalyzeGraphConfiguration(directory, configuration);
    }

    private static async Task<(
        SolutionAnalysisResult Solution,
        SolutionProjectGraphResult Graph,
        IReadOnlyList<SushiDiagnostic> Diagnostics)> AnalyzeGraphConfiguration(string directory, string configuration)
    {
        string solutionPath = CreateFile(directory, ".susln", configuration);
        SourceSnapshot snapshot = SourceSnapshot.FromText(new Uri(solutionPath), null, configuration);

        IDiagnosticReporter reporter = new DiagnosticReporter();

        SolutionAnalysisResult solution = await SolutionAnalyzer.AnalyzeWithMembership(
            snapshot, reporter, CancellationToken.None);

        solution.Solution
            .Should()
            .NotBeNull();

        solution.Membership
            .Should()
            .NotBeNull();

        SolutionProjectGraphResult graph = await SolutionProjectGraphResolver.ResolveAsync(
            solution, CreateSourceLoader(), reporter, CancellationToken.None);

        return (solution, graph, reporter.ReportDiagnostics());
    }

    private static IProjectSourceLoader CreateSourceLoader()
    {
        IKeywordProvider keywords = new KeywordProvider();
        ISushiContext<ParsingContext> context = new SushiContext(
            keywords,
            new SourceLexer(keywords),
            new SourceParser(),
            new CallableSymbolRegistry());

        return new ProjectSourceLoader(new SushiSourceDocumentProvider(context));
    }

    private static string CreateTemporaryDirectory()
    {
        string directory = Path.Combine(Path.GetTempPath(), $"SushiProjectGraph-{Guid.NewGuid():N}");
        Directory.CreateDirectory(directory);
        return directory;
    }

    private static string CreateProject(
        string directory,
        string name,
        IReadOnlyList<string>? references = null)
    {
        string configuration = $"""
            name = "{name}"
            assembly = "{name}"
            language-version = "1.0"

            [build]
            default = "debug"

            [build.targets.debug]
            type = "Executable"
            """;

        if (references is not null)
        {
            string values = string.Join(", ", references.Select(path => $"\"{path}\""));
            configuration += $"\n\n[references]\nprojects = [{values}]\n";
        }

        return CreateFile(directory, $"{name}/.susproj", configuration);
    }

    private static string CreateFile(string directory, string relativePath, string contents)
    {
        string path = Path.Combine(directory, relativePath.Replace('/', Path.DirectorySeparatorChar));
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        File.WriteAllText(path, contents);
        return path;
    }
}
