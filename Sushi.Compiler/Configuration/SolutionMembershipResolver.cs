using System.Text;
using System.Text.RegularExpressions;
using Sushi.Compiler.Configuration.Toml;
using Sushi.Compiler.Diagnostics;
using Sushi.Core.Analysis;
using Sushi.Core.Diagnostics;
using Sushi.Core.Source;

namespace Sushi.Compiler.Configuration;

/// <summary>
/// Resolves the filesystem membership of a schema-valid Sushi solution.
/// Resolution does not parse member projects or establish dependency edges.
/// </summary>
public static class SolutionMembershipResolver
{
    private sealed record MemberCandidate(string Path, SourceSpan DeclarationSpan);

    private sealed record FileInventory(IReadOnlyList<string> Projects, IReadOnlyList<string> Solutions);

    /// <summary>
    /// Resolves project membership declarations within the directory containing
    /// the solution. Valid members survive errors in unrelated declarations.
    /// </summary>
    /// <param name="snapshot">
    /// The authoritative solution configuration snapshot.
    /// </param>
    /// <param name="document">
    /// The schema-validated TOML document.
    /// </param>
    /// <param name="diagnosticReporter">
    /// Receives membership errors and warnings.
    /// </param>
    /// <param name="cancellationToken">
    /// Cancels filesystem discovery and validation.
    /// </param>
    /// <returns>
    /// Deduplicated absolute member paths and their validity status.
    /// </returns>
    public static SolutionMembershipResolutionResult Resolve(
        SourceSnapshot snapshot,
        TomlConfigurationTable document,
        IDiagnosticReporter diagnosticReporter,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(snapshot);
        ArgumentNullException.ThrowIfNull(document);
        ArgumentNullException.ThrowIfNull(diagnosticReporter);
        cancellationToken.ThrowIfCancellationRequested();

        TomlConfigurationArray declarations = GetProjectPathDeclarations(document);
        IDiagnosticReporter localDiagnostics = new DiagnosticReporter();

        string? root = GetSolutionRoot(snapshot, localDiagnostics);

        if (root is null)
        {
            diagnosticReporter.CommitReporter(localDiagnostics);
            return new SolutionMembershipResolutionResult([], false);
        }

        FileInventory inventory = DiscoverSolutionFiles(root, declarations.Span, localDiagnostics, cancellationToken);

        foreach (string solutionPath in inventory.Solutions)
        {
            cancellationToken.ThrowIfCancellationRequested();

            if (PathsEqual(solutionPath, snapshot.Uri.LocalPath))
            {
                continue;
            }

            localDiagnostics.GenerateErrorWithCustomMessage(
                ErrorType.TomlInvalidSolutionProjectLayout,
                $"Nested solution \"{solutionPath}\" is not permitted within a Sushi solution.",
                declarations.Span);
        }

        List<MemberCandidate> candidates = [];
        HashSet<string> seen = [with(PathComparer)];

        foreach (TomlConfigurationValue declaration in declarations.Items)
        {
            cancellationToken.ThrowIfCancellationRequested();

            if (declaration is not TomlConfigurationString pathValue)
            {
                throw new InvalidOperationException("Solution membership resolution requires a schema-valid string array.");
            }

            string? relativePath = NormalizeMembershipPath(root, pathValue.Value, out bool isGlob, out string? error);

            if (relativePath is null)
            {
                localDiagnostics.GenerateErrorWithCustomMessage(
                    ErrorType.TomlInvalidSolutionProjectPath,
                    $"Invalid solution project path \"{pathValue.Value}\": {error}",
                    declaration.Span);
                continue;
            }

            if (isGlob)
            {
                ResolveGlob(root, relativePath, declaration.Span, inventory, candidates, seen, localDiagnostics, cancellationToken);
            }
            else
            {
                string fullPath = Path.GetFullPath(Path.Combine(root, relativePath.Replace('/', Path.DirectorySeparatorChar)));
                IncludeProject(root, fullPath, declaration.Span, candidates, seen, localDiagnostics, cancellationToken);
            }
        }

        IReadOnlyList<string> projects = RemoveNestedProjects(candidates, localDiagnostics, cancellationToken);

        if (projects.Count == 0)
        {
            localDiagnostics.GenerateError(ErrorType.TomlNoResolvedSolutionProjects, declarations.Span);
        }

        SolutionMembershipResolutionResult result = new(projects, !localDiagnostics.HasErrors());
        diagnosticReporter.CommitReporter(localDiagnostics);
        return result;
    }

    /// <summary>
    /// Obtains the original source-backed membership declarations after schema validation.
    /// </summary>
    private static TomlConfigurationArray GetProjectPathDeclarations(TomlConfigurationTable document)
    {
        if (!document.TryGetProperty("projects", out TomlConfigurationProperty projectsProperty)
            || projectsProperty.Value is not TomlConfigurationTable projects
            || !projects.TryGetProperty("paths", out TomlConfigurationProperty pathsProperty)
            || pathsProperty.Value is not TomlConfigurationArray paths)
        {
            throw new ArgumentException("Solution membership resolution requires a schema-valid projects.paths array.", nameof(document));
        }

        return paths;
    }

    /// <summary>
    /// Obtains the directory defining the solution's filesystem boundary.
    /// </summary>
    private static string? GetSolutionRoot(SourceSnapshot snapshot, IDiagnosticReporter diagnosticReporter)
    {
        if (!snapshot.Uri.IsFile)
        {
            diagnosticReporter.GenerateErrorWithCustomMessage(
                ErrorType.TomlInvalidSolutionProjectPath,
                "Solution membership resolution requires a local file URI.",
                new SourceSpan(snapshot, snapshot.SourceLength, snapshot.SourceLength));
            return null;
        }

        string? directory = Path.GetDirectoryName(snapshot.Uri.LocalPath);

        if (string.IsNullOrWhiteSpace(directory) || !Directory.Exists(directory))
        {
            diagnosticReporter.GenerateErrorWithCustomMessage(
                ErrorType.TomlInvalidSolutionProjectPath,
                "The containing directory of the Sushi solution does not exist.",
                new SourceSpan(snapshot, snapshot.SourceLength, snapshot.SourceLength));
            return null;
        }

        return Path.GetFullPath(directory);
    }

    /// <summary>
    /// Discovers project and nested-solution files without traversing symbolic links,
    /// junctions, or other filesystem reparse points.
    /// </summary>
    private static FileInventory DiscoverSolutionFiles(
        string root,
        SourceSpan sourceSpan,
        IDiagnosticReporter diagnosticReporter,
        CancellationToken cancellationToken)
    {
        List<string> projects = [];
        List<string> solutions = [];
        Stack<string> directories = new();
        directories.Push(root);

        while (directories.Count > 0)
        {
            cancellationToken.ThrowIfCancellationRequested();

            string directory = directories.Pop();
            string[] entries;

            try
            {
                entries = [.. Directory.EnumerateFileSystemEntries(directory).OrderBy(path => path, StringComparer.Ordinal)];
            }
            catch (IOException exception)
            {
                ReportDiscoveryFailure(diagnosticReporter, directory, exception.Message, sourceSpan);
                continue;
            }
            catch (UnauthorizedAccessException exception)
            {
                ReportDiscoveryFailure(diagnosticReporter, directory, exception.Message, sourceSpan);
                continue;
            }

            foreach (string entry in entries)
            {
                cancellationToken.ThrowIfCancellationRequested();

                FileAttributes attributes;

                try
                {
                    attributes = File.GetAttributes(entry);
                }
                catch (IOException exception)
                {
                    ReportDiscoveryFailure(diagnosticReporter, entry, exception.Message, sourceSpan);
                    continue;
                }
                catch (UnauthorizedAccessException exception)
                {
                    ReportDiscoveryFailure(diagnosticReporter, entry, exception.Message, sourceSpan);
                    continue;
                }

                if ((attributes & FileAttributes.ReparsePoint) != 0)
                {
                    continue;
                }

                if ((attributes & FileAttributes.Directory) != 0)
                {
                    directories.Push(entry);
                    continue;
                }

                if (HasExtension(entry, ".susproj"))
                {
                    projects.Add(entry);
                }
                else if (HasExtension(entry, ".susln"))
                {
                    solutions.Add(entry);
                }
            }
        }

        projects.Sort(StringComparer.Ordinal);
        solutions.Sort(StringComparer.Ordinal);

        return new FileInventory(projects, solutions);
    }

    /// <summary>
    /// Expands a supported glob against known project files in deterministic order.
    /// </summary>
    private static void ResolveGlob(
        string root,
        string pattern,
        SourceSpan declarationSpan,
        FileInventory inventory,
        List<MemberCandidate> candidates,
        HashSet<string> seen,
        IDiagnosticReporter diagnosticReporter,
        CancellationToken cancellationToken)
    {
        Regex matcher = CreateGlobMatcher(pattern);
        int matches = 0;

        foreach (string projectPath in inventory.Projects)
        {
            cancellationToken.ThrowIfCancellationRequested();

            string relativePath = Path.GetRelativePath(root, projectPath).Replace('\\', '/');

            if (!matcher.IsMatch(relativePath))
            {
                continue;
            }

            matches++;
            IncludeProject(root, projectPath, declarationSpan, candidates, seen, diagnosticReporter, cancellationToken);
        }

        if (matches == 0)
        {
            diagnosticReporter.GenerateWarningWithCustomMessage(
                WarningType.TomlUnmatchedSolutionProjectGlob,
                $"Solution project glob \"{pattern}\" matched no projects.",
                declarationSpan);
        }
    }

    /// <summary>
    /// Validates one selected project and records it once.
    /// </summary>
    private static void IncludeProject(
        string root,
        string path,
        SourceSpan declarationSpan,
        List<MemberCandidate> candidates,
        HashSet<string> seen,
        IDiagnosticReporter diagnosticReporter,
        CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();

        if (!HasExtension(path, ".susproj"))
        {
            diagnosticReporter.GenerateErrorWithCustomMessage(
                ErrorType.TomlInvalidSolutionProjectPath,
                $"Solution member \"{path}\" must be a .susproj file.",
                declarationSpan);
            return;
        }

        if (!File.Exists(path))
        {
            diagnosticReporter.GenerateErrorWithCustomMessage(
                ErrorType.TomlMissingSolutionProject,
                $"Solution project \"{path}\" does not exist.",
                declarationSpan);
            return;
        }

        try
        {
            if (ContainsReparsePoint(root, path))
            {
                diagnosticReporter.GenerateErrorWithCustomMessage(
                    ErrorType.TomlInvalidSolutionProjectPath,
                    $"Solution project \"{path}\" traverses a symbolic link or filesystem reparse point.",
                    declarationSpan);
                return;
            }
        }
        catch (IOException exception)
        {
            ReportDiscoveryFailure(diagnosticReporter, path, exception.Message, declarationSpan);
            return;
        }
        catch (UnauthorizedAccessException exception)
        {
            ReportDiscoveryFailure(diagnosticReporter, path, exception.Message, declarationSpan);
            return;
        }

        string directory = Path.GetDirectoryName(path)!;

        if (PathsEqual(directory, root))
        {
            diagnosticReporter.GenerateErrorWithCustomMessage(
                ErrorType.TomlInvalidSolutionProjectLayout,
                $"Solution project \"{path}\" must occupy a descendant directory, not the solution root.",
                declarationSpan);
            return;
        }

        if (!seen.Add(path))
        {
            diagnosticReporter.GenerateWarningWithCustomMessage(
                WarningType.TomlRedundantSolutionProject,
                $"Solution project \"{path}\" is included more than once.",
                declarationSpan);
            return;
        }

        candidates.Add(new MemberCandidate(path, declarationSpan));
    }

    /// <summary>
    /// Rejects nested selected projects and duplicate project directories.
    /// The outer project remains available for independent project validation.
    /// </summary>
    private static IReadOnlyList<string> RemoveNestedProjects(
        IReadOnlyList<MemberCandidate> candidates,
        IDiagnosticReporter diagnosticReporter,
        CancellationToken cancellationToken)
    {
        List<string> accepted = [];
        HashSet<string> directories = new(PathComparer);

        foreach (MemberCandidate candidate in candidates)
        {
            cancellationToken.ThrowIfCancellationRequested();

            string directory = Path.GetDirectoryName(candidate.Path)!;

            if (candidates.Any(other =>
                !PathsEqual(other.Path, candidate.Path)
                && IsStrictDescendant(directory, Path.GetDirectoryName(other.Path)!)))
            {
                diagnosticReporter.GenerateErrorWithCustomMessage(
                    ErrorType.TomlInvalidSolutionProjectLayout,
                    $"Solution project \"{candidate.Path}\" is nested inside another member project.",
                    candidate.DeclarationSpan);
                continue;
            }

            if (!directories.Add(directory))
            {
                diagnosticReporter.GenerateErrorWithCustomMessage(
                    ErrorType.TomlInvalidSolutionProjectLayout,
                    $"More than one solution member project occupies directory \"{directory}\".",
                    candidate.DeclarationSpan);
                continue;
            }

            accepted.Add(candidate.Path);
        }

        return accepted;
    }

    /// <summary>
    /// Checks all filesystem components between the solution root and a member.
    /// </summary>
    private static bool ContainsReparsePoint(string root, string path)
    {
        string relative = Path.GetRelativePath(root, path);
        string current = root;

        foreach (string segment in relative.Split(Path.DirectorySeparatorChar, StringSplitOptions.RemoveEmptyEntries))
        {
            current = Path.Combine(current, segment);

            if ((File.GetAttributes(current) & FileAttributes.ReparsePoint) != 0)
            {
                return true;
            }
        }

        return false;
    }

    /// <summary>
    /// Converts a declaration into a normalized, solution-relative path or glob.
    /// </summary>
    private static string? NormalizeMembershipPath(
        string root,
        string value,
        out bool isGlob,
        out string? error)
    {
        isGlob = false;
        error = null;

        if (string.IsNullOrWhiteSpace(value))
        {
            error = "A project path cannot be empty.";
            return null;
        }

        if (value.Contains('\\', StringComparison.Ordinal))
        {
            error = "Configuration paths must use '/' separators.";
            return null;
        }

        if (value.Contains('\0', StringComparison.Ordinal) || value.Contains('\r', StringComparison.Ordinal) || value.Contains('\n', StringComparison.Ordinal))
        {
            error = "The path contains invalid control characters.";
            return null;
        }

        if (!OperatingSystem.IsWindows() && value.Length >= 3
            && char.IsAsciiLetter(value[0]) && value[1] == ':' && value[2] == '/')
        {
            error = "The path uses an absolute-path format from another host platform.";
            return null;
        }

        string hostPath = value.Replace('/', Path.DirectorySeparatorChar);
        bool absolute = Path.IsPathFullyQualified(hostPath);

        if (Path.IsPathRooted(hostPath) && !absolute)
        {
            error = "The path is rooted but not fully qualified.";
            return null;
        }

        string? normalized = NormalizePathSegments(hostPath, absolute);

        if (normalized is null)
        {
            error = "The path traverses outside its permitted root.";
            return null;
        }

        if (absolute)
        {
            string normalizedRoot = NormalizeFullPath(root);
            string prefix = normalizedRoot.EndsWith('/', StringComparison.Ordinal) ? normalizedRoot : $"{normalizedRoot}/";

            if (!normalized.StartsWith(prefix, PathComparison))
            {
                error = "An absolute project path must remain inside the solution root.";
                return null;
            }

            normalized = normalized[prefix.Length..];
        }

        if (normalized.Length == 0)
        {
            error = "The path must identify a project below the solution root.";
            return null;
        }

        isGlob = normalized.Contains('*', StringComparison.Ordinal) || normalized.Contains('?', StringComparison.Ordinal);

        if (isGlob && UsesUnsupportedGlobSyntax(normalized))
        {
            error = "The pattern uses unsupported glob syntax.";
            return null;
        }

        return normalized;
    }

    /// <summary>
    /// Collapses dot segments without interpreting wildcard spelling as filesystem syntax.
    /// </summary>
    private static string? NormalizePathSegments(string path, bool absolute)
    {
        string? root = absolute ? Path.GetPathRoot(path) : null;
        string remainder = root is null ? path : path[root.Length..];

        List<string> segments = [];

        foreach (string segment in remainder.Replace('\\', '/').Split('/'))
        {
            if (segment.Length == 0 || segment == ".")
            {
                continue;
            }

            if (segment == "..")
            {
                if (segments.Count == 0)
                {
                    return null;
                }

                segments.RemoveAt(segments.Count - 1);
                continue;
            }

            segments.Add(segment);
        }

        string normalized = string.Join('/', segments);

        if (!absolute)
        {
            return normalized;
        }

        return $"{root!.Replace('\\', '/').TrimEnd('/')}/{normalized}";
    }

    /// <summary>
    /// Compiles the portable Sushi glob dialect without using shell-specific extensions.
    /// </summary>
    private static Regex CreateGlobMatcher(string pattern)
    {
        StringBuilder expression = new("^");

        for (int index = 0; index < pattern.Length; index++)
        {
            char character = pattern[index];

            if (character == '*')
            {
                if (index + 1 < pattern.Length && pattern[index + 1] == '*')
                {
                    if (index + 2 < pattern.Length && pattern[index + 2] == '/')
                    {
                        expression.Append("(?:.*/)?");
                        index += 2;
                    }
                    else
                    {
                        expression.Append(".*");
                        index++;
                    }
                }
                else
                {
                    expression.Append("[^/]*");
                }
            }
            else if (character == '?')
            {
                expression.Append("[^/]");
            }
            else
            {
                expression.Append(Regex.Escape(character.ToString()));
            }
        }

        expression.Append('$');

        RegexOptions options = RegexOptions.CultureInvariant | RegexOptions.NonBacktracking;

        if (OperatingSystem.IsWindows())
        {
            options |= RegexOptions.IgnoreCase;
        }

        return new Regex(expression.ToString(), options);
    }

    /// <summary>
    /// Excludes shell glob extensions not defined by the Sushi specification.
    /// </summary>
    private static bool UsesUnsupportedGlobSyntax(string pattern)
        => pattern.StartsWith('!', StringComparison.Ordinal)
            || pattern.IndexOfAny(['[', ']', '{', '}']) >= 0
            || pattern.Contains("@(", StringComparison.Ordinal)
            || pattern.Contains("+(", StringComparison.Ordinal)
            || pattern.Contains("!(", StringComparison.Ordinal)
            || pattern.Contains("?(", StringComparison.Ordinal)
            || pattern.Contains("*(", StringComparison.Ordinal);

    /// <summary>
    /// Reports filesystem discovery failures through the shared diagnostic system.
    /// </summary>
    private static void ReportDiscoveryFailure(
        IDiagnosticReporter diagnosticReporter,
        string path,
        string reason,
        SourceSpan sourceSpan)
        => diagnosticReporter.GenerateErrorWithCustomMessage(
            ErrorType.TomlInvalidSolutionProjectPath,
            $"Unable to inspect solution member path \"{path}\": {reason}",
            sourceSpan);

    private static bool HasExtension(string path, string extension)
        => Path.GetExtension(path).Equals(extension, StringComparison.OrdinalIgnoreCase);

    private static bool PathsEqual(string first, string second)
        => string.Equals(Path.GetFullPath(first), Path.GetFullPath(second), PathComparison);

    private static bool IsStrictDescendant(string candidate, string parent)
    {
        string prefix = Path.TrimEndingDirectorySeparator(parent) + Path.DirectorySeparatorChar;
        return candidate.StartsWith(prefix, PathComparison);
    }

    private static string NormalizeFullPath(string path)
    {
        string normalized = Path.GetFullPath(path).Replace('\\', '/');
        return normalized.Length > 1 ? normalized.TrimEnd('/') : normalized;
    }

    private static StringComparison PathComparison => OperatingSystem.IsWindows()
        ? StringComparison.OrdinalIgnoreCase
        : StringComparison.Ordinal;

    private static StringComparer PathComparer => OperatingSystem.IsWindows()
        ? StringComparer.OrdinalIgnoreCase
        : StringComparer.Ordinal;
}
