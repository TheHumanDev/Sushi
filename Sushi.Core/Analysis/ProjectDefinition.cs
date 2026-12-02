namespace Sushi.Core.Analysis;

/// <summary>
/// Represents a project with its defined configuration, loaded from source.
/// </summary>
/// <param name="Name">
/// The friendly name of the project.
/// </param>
/// <param name="Assembly">
/// The authoritative assembly identity declared by the project.
/// </param>
/// <param name="LanguageVersion">
/// The Sushi language version selected by the project.
/// </param>
/// <param name="Source">
/// Source-discovery and tooling configuration.
/// </param>
/// <param name="Build">
/// Build configuration and declared targets.
/// </param>
public sealed record ProjectDefinition(string Name, string Assembly, string LanguageVersion, ProjectSourceDefinition Source, ProjectBuildDefinition Build)
{
    /// <summary>
    /// Gets the explicitly declared project references.
    /// Null means the references.projects property is absent.
    /// An empty non-null definition means it was explicitly declared without entries.
    /// </summary>
    public ProjectReferenceDefinition? References { get; init; }
}
