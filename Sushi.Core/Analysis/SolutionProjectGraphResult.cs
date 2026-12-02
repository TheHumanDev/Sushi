namespace Sushi.Core.Analysis;

/// <summary>
/// Represents the resolved project graph for one solution.
/// </summary>
/// <param name="Projects">
/// Successfully analyzed member projects in the solution's resolved membership order.
/// Invalid project files do not prevent other projects from being retained.
/// </param>
/// <param name="DependencyFirstProjectPaths">
/// A deterministic dependency-first ordering. Empty when graph validation fails.
/// </param>
/// <param name="IsValid">
/// Whether all selected projects and their dependency relationships are valid.
/// </param>
public sealed record SolutionProjectGraphResult(
    IReadOnlyList<ResolvedSolutionProject> Projects,
    IReadOnlyList<string> DependencyFirstProjectPaths,
    bool IsValid);
