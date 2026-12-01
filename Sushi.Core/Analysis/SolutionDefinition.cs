namespace Sushi.Core.Analysis;

/// <summary>
/// Represents a solution with its defined configuration, loaded from source.
/// This represents the literal definition before reference resolution.
/// </summary>
/// <param name="Name">
/// The optional human-readable solution name. This does not establish solution identity,
/// and is merely a display name.
/// </param>
/// <param name="ProjectPaths">
/// The project paths or glob patterns declared by the solution, in source order.
/// These paths have not yet been resolved against the filesystem.
/// </param>
public record SolutionDefinition(string? Name, IReadOnlyList<string> ProjectPaths);
