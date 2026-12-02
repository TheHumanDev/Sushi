using Sushi.Core.Source;

namespace Sushi.Core.Analysis;

/// <summary>
/// Represents the compiler solution analysis produced for a specific source snapshot.
/// </summary>
/// <param name="Snapshot">
/// The snapshot that was analyzed.
/// </param>
/// <param name="Solution">
/// The solution definition produced by the analysis, or null when syntax or schema validation fails.
/// </param>
public record SolutionAnalysisResult(SourceSnapshot Snapshot, SolutionDefinition? Solution) : AnalysisResult(Snapshot)
{
    /// <summary>
    /// Gets filesystem-backed project membership when that analysis was requested.
    /// A non-null result can retain valid members even when its IsValid flag is false.
    /// </summary>
    public SolutionMembershipResolutionResult? Membership { get; init; }
}
