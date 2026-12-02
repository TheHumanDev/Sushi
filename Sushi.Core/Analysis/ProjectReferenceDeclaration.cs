using Sushi.Core.Source;

namespace Sushi.Core.Analysis;

/// <summary>
/// Represents one declared project reference before filesystem resolution.
/// </summary>
/// <param name="Path">
/// The decoded configuration path, relative to the declaring project unless absolute.
/// </param>
/// <param name="Span">
/// The exact source range of the reference value, used for diagnostics and navigation.
/// </param>
public sealed record ProjectReferenceDeclaration(string Path, SourceSpan Span);
