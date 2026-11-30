using Sushi.Core.Parsing.Syntax;
using Sushi.Core.Semantics;
using Sushi.Core.Source;

namespace Sushi.Core.Analysis;

/// <summary>
/// Represents an analysis produced for a specific source snapshot.
/// </summary>
/// <param name="Snapshot">
/// The snapshot that was analyzed.
/// </param>
/// <param name="Tree">
/// The concrete syntax tree produced from the analyzed source.
/// </param>
/// <param name="Package">
/// The semantic identity of the declared package when the declaration can be bound reliably.
/// </param>
/// <param name="Namespace">
/// The semantic identity of the declared namespace when the declaration can be bound reliably.
/// </param>
/// <param name="Functions">
/// The bound functions.
/// </param>
public record SourceAnalysisResult(SourceSnapshot Snapshot, IConcreteSyntaxTree Tree, PackageIdentity? Package, NamespaceIdentity? Namespace, IReadOnlyList<BoundFunction> Functions) : AnalysisResult(Snapshot)
{
    /// <summary>
    /// The project containing this source file when membership is unambiguous.
    /// Null indicates standalone source, invalid project configuration, or
    /// membership in multiple projects.
    /// </summary>
    public Uri? ProjectUri { get; init; }

    /// <summary>
    /// Gets the successfully bound activity declarations in this source file.
    /// </summary>
    public IReadOnlyList<BoundActivity> Activities { get; init; } = [];
}
