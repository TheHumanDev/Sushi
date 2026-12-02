using Sushi.Compiler.Analysis;
using Sushi.Compiler.Diagnostics;
using Sushi.Core.Analysis;
using Sushi.Core.Configuration;
using Sushi.Core.Diagnostics;
using Sushi.Core.Source;

namespace Sushi.Compiler.Configuration;

/// <summary>
/// Resolves and validates the dependency graph among explicitly selected
/// projects in one Sushi solution.
/// </summary>
public static class SolutionProjectGraphResolver
{
    private sealed record ReferenceEdge(string Target, SourceSpan Span);

    private sealed record GraphNode(ResolvedSolutionProject Project, IReadOnlyList<ReferenceEdge> Edges);

    private static StringComparer PathComparer => OperatingSystem.IsWindows()
        ? StringComparer.OrdinalIgnoreCase
        : StringComparer.Ordinal;

    private static StringComparison PathComparison => OperatingSystem.IsWindows()
        ? StringComparison.OrdinalIgnoreCase
        : StringComparison.Ordinal;

    /// <summary>
    /// Analyzes solution members, resolves their references, and computes
    /// dependency-first ordering when the graph is valid.
    /// </summary>
    /// <param name="solution">
    /// Solution analysis with filesystem-backed membership already resolved.
    /// </param>
    /// <param name="sourceLoader">
    /// Loads the authoritative project configuration snapshots.
    /// </param>
    /// <param name="diagnosticReporter">
    /// Receives project-owned diagnostics and dependency-graph diagnostics.
    /// </param>
    /// <param name="cancellationToken">
    /// Cancels project loading and graph validation.
    /// </param>
    /// <returns>
    /// A resolved graph retaining valid projects even when other members are invalid.
    /// </returns>
    public static async Task<SolutionProjectGraphResult> ResolveAsync(
        SolutionAnalysisResult solution,
        IProjectSourceLoader sourceLoader,
        IDiagnosticReporter diagnosticReporter,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(solution);
        ArgumentNullException.ThrowIfNull(sourceLoader);
        ArgumentNullException.ThrowIfNull(diagnosticReporter);
        cancellationToken.ThrowIfCancellationRequested();

        if (solution.Solution is null || solution.Membership is null)
        {
            throw new ArgumentException("Dependency resolution requires a schema-bound solution with resolved membership.", nameof(solution));
        }

        if (!solution.Snapshot.Uri.IsFile)
        {
            throw new ArgumentException("Dependency resolution requires a file-backed solution.", nameof(solution));
        }

        string solutionRoot = Path.GetDirectoryName(solution.Snapshot.Uri.LocalPath)
            ?? throw new ArgumentException("The solution has no containing directory.", nameof(solution));

        IDiagnosticReporter localDiagnostics = new DiagnosticReporter();

        IReadOnlyList<string> membershipPaths = solution.Membership.ResolvedProjectPaths;
        HashSet<string> includedPaths = new(membershipPaths, PathComparer);
        Dictionary<string, ProjectDefinition> definitions = [with(PathComparer)];

        foreach (string path in membershipPaths)
        {
            cancellationToken.ThrowIfCancellationRequested();

            try
            {
                SourceSnapshot snapshot = await sourceLoader.LoadSnapshot(path, cancellationToken);
                ProjectAnalysisResult analysis = (ProjectAnalysisResult)await new ProjectAnalyzer().Analyze(snapshot, localDiagnostics, cancellationToken);

                if (analysis.Project is not null)
                {
                    definitions.Add(path, analysis.Project);
                }
            }
            catch (IOException exception) when (!cancellationToken.IsCancellationRequested)
            {
                ReportProjectLoadFailure(solution.Snapshot, localDiagnostics, path, exception.Message);
            }
            catch (UnauthorizedAccessException exception) when (!cancellationToken.IsCancellationRequested)
            {
                ReportProjectLoadFailure(solution.Snapshot, localDiagnostics, path, exception.Message);
            }
        }

        List<ResolvedSolutionProject> projects = [];
        Dictionary<string, GraphNode> nodes = [with(PathComparer)];

        foreach (string path in membershipPaths)
        {
            cancellationToken.ThrowIfCancellationRequested();

            if (!definitions.TryGetValue(path, out ProjectDefinition? project))
            {
                continue;
            }

            IReadOnlyList<ReferenceEdge> edges = ResolveReferences(
                solutionRoot, path, project, includedPaths, localDiagnostics, cancellationToken);

            IReadOnlyList<string> dependencies = [.. edges.Select(edge => edge.Target).Distinct(PathComparer)];

            ResolvedSolutionProject resolved = new(path, project, dependencies);

            projects.Add(resolved);
            nodes.Add(path, new GraphNode(resolved, edges));
        }

        IReadOnlyList<string> dependencyFirstPaths = OrderProjects(nodes, localDiagnostics, cancellationToken);

        bool valid = solution.Membership.IsValid
            && definitions.Count == membershipPaths.Count
            && !localDiagnostics.HasErrors();

        cancellationToken.ThrowIfCancellationRequested();
        diagnosticReporter.CommitReporter(localDiagnostics);

        return new SolutionProjectGraphResult(
            [.. projects],
            valid ? dependencyFirstPaths : [],
            valid);
    }

    /// <summary>
    /// Resolves explicit references against the active solution's membership.
    /// </summary>
    private static IReadOnlyList<ReferenceEdge> ResolveReferences(
        string solutionRoot,
        string projectPath,
        ProjectDefinition project,
        IReadOnlySet<string> includedPaths,
        IDiagnosticReporter diagnosticReporter,
        CancellationToken cancellationToken)
    {
        if (project.References is null)
        {
            return [];
        }

        List<ReferenceEdge> edges = [];
        HashSet<string> seen = [with(PathComparer)];

        foreach (ProjectReferenceDeclaration declaration in project.References.Projects)
        {
            cancellationToken.ThrowIfCancellationRequested();

            string? resolvedPath = ResolveReferencePath(
                solutionRoot, projectPath, declaration, includedPaths, diagnosticReporter);

            if (resolvedPath is not null && seen.Add(resolvedPath))
            {
                edges.Add(new ReferenceEdge(resolvedPath, declaration.Span));
            }
        }

        return edges;
    }

    /// <summary>
    /// Converts one declared reference into a canonical member path.
    /// </summary>
    private static string? ResolveReferencePath(
        string solutionRoot,
        string projectPath,
        ProjectReferenceDeclaration declaration,
        IReadOnlySet<string> includedPaths,
        IDiagnosticReporter diagnosticReporter)
    {
        string value = declaration.Path;

        if (string.IsNullOrWhiteSpace(value)
            || value.Contains('\\', StringComparison.Ordinal)
            || value.IndexOfAny(['\0', '\r', '\n', '*', '?']) >= 0
            || IsForeignAbsolutePath(value))
        {
            ReportInvalidReference(diagnosticReporter, declaration, "Only nonempty literal paths using '/' separators are permitted.");
            return null;
        }

        string localPath = value.Replace('/', Path.DirectorySeparatorChar);

        if (Path.IsPathRooted(localPath) && !Path.IsPathFullyQualified(localPath))
        {
            ReportInvalidReference(diagnosticReporter, declaration, "The path is rooted but not fully qualified.");
            return null;
        }

        string candidate;

        try
        {
            string declaringDirectory = Path.GetDirectoryName(projectPath)
                ?? throw new InvalidOperationException("A project member has no containing directory.");

            candidate = Path.GetFullPath(Path.IsPathFullyQualified(localPath)
                ? localPath
                : Path.Combine(declaringDirectory, localPath));
        }
        catch (ArgumentException)
        {
            ReportInvalidReference(diagnosticReporter, declaration, "The path is not a valid filesystem path.");
            return null;
        }
        catch (NotSupportedException)
        {
            ReportInvalidReference(diagnosticReporter, declaration, "The path format is not supported.");
            return null;
        }
        catch (PathTooLongException)
        {
            ReportInvalidReference(diagnosticReporter, declaration, "The path exceeds the filesystem path-length limit.");
            return null;
        }

        if (!IsStrictDescendant(candidate, solutionRoot))
        {
            ReportInvalidReference(diagnosticReporter, declaration, "The normalized path must remain within the active solution root.");
            return null;
        }

        if (!Path.GetExtension(candidate).Equals(".susproj", StringComparison.OrdinalIgnoreCase))
        {
            ReportInvalidReference(diagnosticReporter, declaration, "A project reference must identify a .susproj file.");
            return null;
        }

        if (!File.Exists(candidate))
        {
            diagnosticReporter.GenerateErrorWithCustomMessage(
                ErrorType.TomlMissingProjectReference,
                $"Referenced project \"{value}\" does not exist.",
                declaration.Span);
            return null;
        }

        if (!includedPaths.Contains(candidate))
        {
            diagnosticReporter.GenerateErrorWithCustomMessage(
                ErrorType.TomlProjectReferenceOutsideSolution,
                $"Referenced project \"{value}\" is not a member of the active solution.",
                declaration.Span);
            return null;
        }

        return candidate;
    }

    /// <summary>
    /// Detects foreign host absolute-path spelling that could otherwise be
    /// misinterpreted as a relative path.
    /// </summary>
    private static bool IsForeignAbsolutePath(string value)
        => !OperatingSystem.IsWindows()
            && value.Length >= 2
            && char.IsAsciiLetter(value[0])
            && value[1] == ':';

    /// <summary>
    /// Tests containment using path components instead of a plain string prefix.
    /// </summary>
    private static bool IsStrictDescendant(string candidate, string root)
    {
        string relative = Path.GetRelativePath(root, candidate);

        return relative is not "." and not ".."
            && !relative.StartsWith($"..{Path.DirectorySeparatorChar}", PathComparison)
            && !Path.IsPathRooted(relative);
    }

    /// <summary>
    /// Produces deterministic dependency-first ordering and diagnoses cycles
    /// at the reference that closes each detected cycle.
    /// </summary>
    private static IReadOnlyList<string> OrderProjects(
        IReadOnlyDictionary<string, GraphNode> nodes,
        IDiagnosticReporter diagnosticReporter,
        CancellationToken cancellationToken)
    {
        Dictionary<string, byte> states = [with(PathComparer)];
        List<string> order = [];

        foreach (string path in nodes.Keys.OrderBy(path => path, StringComparer.Ordinal))
        {
            Visit(path);
        }

        return order;

        void Visit(string path)
        {
            cancellationToken.ThrowIfCancellationRequested();

            if (states.TryGetValue(path, out byte existingState) && existingState != 0)
            {
                return;
            }

            states[path] = 1;

            GraphNode node = nodes[path];

            foreach (ReferenceEdge edge in node.Edges.OrderBy(edge => edge.Target, StringComparer.Ordinal))
            {
                cancellationToken.ThrowIfCancellationRequested();

                if (!nodes.ContainsKey(edge.Target))
                {
                    continue;
                }

                if (states.TryGetValue(edge.Target, out byte targetState))
                {
                    if (targetState == 1)
                    {
                        diagnosticReporter.GenerateErrorWithCustomMessage(
                            ErrorType.TomlProjectReferenceCycle,
                            $"Project reference from \"{path}\" to \"{edge.Target}\" creates a dependency cycle.",
                            edge.Span);
                    }

                    if (targetState != 0)
                    {
                        continue;
                    }
                }

                Visit(edge.Target);
            }

            states[path] = 2;
            order.Add(path);
        }
    }

    /// <summary>
    /// Reports invalid reference spelling or root containment.
    /// </summary>
    private static void ReportInvalidReference(
        IDiagnosticReporter diagnosticReporter,
        ProjectReferenceDeclaration declaration,
        string reason)
        => diagnosticReporter.GenerateErrorWithCustomMessage(
            ErrorType.TomlInvalidProjectReference,
            $"Invalid project reference \"{declaration.Path}\": {reason}",
            declaration.Span);

    /// <summary>
    /// Reports a member project that cannot be read after membership discovery.
    /// </summary>
    private static void ReportProjectLoadFailure(
        SourceSnapshot solutionSnapshot,
        IDiagnosticReporter diagnosticReporter,
        string projectPath,
        string reason)
    {
        int end = solutionSnapshot.SourceLength;

        diagnosticReporter.GenerateErrorWithCustomMessage(
            ErrorType.TomlMissingSolutionProject,
            $"Unable to load solution project \"{projectPath}\": {reason}",
            new SourceSpan(solutionSnapshot, end, end));
    }
}
