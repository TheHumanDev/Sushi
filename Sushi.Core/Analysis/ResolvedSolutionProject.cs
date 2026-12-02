namespace Sushi.Core.Analysis;

/// <summary>
/// Represents a valid member project and its resolved dependency edges
/// within one active solution.
/// </summary>
/// <param name="Path">
/// The canonical absolute path of the member's .susproj file.
/// </param>
/// <param name="Project">
/// The successfully analyzed project configuration.
/// </param>
/// <param name="Dependencies">
/// Canonical absolute paths of directly referenced member projects.
/// Duplicate references are removed.
/// </param>
public sealed record ResolvedSolutionProject(string Path, ProjectDefinition Project, IReadOnlyList<string> Dependencies);
