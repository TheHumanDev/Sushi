namespace Sushi.Core.Analysis;

/// <summary>
/// Represents filesystem-backed membership resolution for a Sushi solution.
/// Invalid declarations do not discard other successfully resolved members.
/// </summary>
/// <param name="ResolvedProjectPaths">
/// The deduplicated, absolute paths of accepted member projects, in deterministic order.
/// </param>
/// <param name="IsValid">
/// Whether membership resolution completed without semantic errors.
/// Warnings do not invalidate membership.
/// </param>
public sealed record SolutionMembershipResolutionResult(IReadOnlyList<string> ResolvedProjectPaths, bool IsValid);
