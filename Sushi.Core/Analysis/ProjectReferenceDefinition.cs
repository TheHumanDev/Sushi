using Sushi.Core.Source;

namespace Sushi.Core.Analysis;

/// <summary>
/// Represents an explicitly declared project-reference configuration.
/// Its presence is significant even when the reference array is empty,
/// because standalone projects cannot declare project references.
/// </summary>
/// <param name="Projects">
/// The declared project references in source order.
/// </param>
/// <param name="Span">
/// The source range of the references.projects value.
/// </param>
public sealed record ProjectReferenceDefinition(IReadOnlyList<ProjectReferenceDeclaration> Projects, SourceSpan Span);
