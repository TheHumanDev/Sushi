using System.Diagnostics.CodeAnalysis;
using Sushi.Compiler.Configuration;
using Sushi.Compiler.Diagnostics;
using Sushi.Core.Analysis;
using Sushi.Core.Diagnostics;
using Sushi.Core.Source;

namespace Sushi.Compiler.Analysis;

/// <summary>
/// Performs analysis of Sushi solution snapshots.
/// </summary>
public sealed class SolutionAnalyzer : Analyzer
{
    /// <inheritdoc />
    public override Task<AnalysisResult> Analyze(
        [NotNull] SourceSnapshot snapshot,
        [NotNull] IDiagnosticReporter diagnosticReporter,
        CancellationToken cancellationToken)
        => Task.FromResult<AnalysisResult>(AnalyzeCore(snapshot, diagnosticReporter, resolveMembership: false, cancellationToken));

    /// <summary>
    /// Analyzes a solution configuration and resolves its member projects
    /// against the filesystem containing the solution.
    /// </summary>
    /// <param name="snapshot">
    /// The authoritative solution configuration snapshot.
    /// </param>
    /// <param name="diagnosticReporter">
    /// The reporter used to accumulate diagnostics.
    /// </param>
    /// <param name="cancellationToken">
    /// Token used to cancel analysis.
    /// </param>
    /// <returns>
    /// An analysis containing resolved membership when schema binding succeeds.
    /// The membership may retain valid projects after unrelated resolution errors.
    /// </returns>
    public static Task<SolutionAnalysisResult> AnalyzeWithMembership(
        SourceSnapshot snapshot,
        IDiagnosticReporter diagnosticReporter,
        CancellationToken cancellationToken)
        => Task.FromResult(AnalyzeCore(snapshot, diagnosticReporter, resolveMembership: true, cancellationToken));

    /// <summary>
    /// Performs shared parsing and binding, optionally including filesystem resolution.
    /// </summary>
    private static SolutionAnalysisResult AnalyzeCore(
        SourceSnapshot snapshot,
        IDiagnosticReporter diagnosticReporter,
        bool resolveMembership,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(snapshot);
        ArgumentNullException.ThrowIfNull(diagnosticReporter);
        cancellationToken.ThrowIfCancellationRequested();

        IDiagnosticReporter localDiagnostics = new DiagnosticReporter();

        if (!snapshot.IsValidUTF8)
        {
            AccumulateEncodingDiagnostics(localDiagnostics, snapshot);
            diagnosticReporter.CommitReporter(localDiagnostics);
            return new SolutionAnalysisResult(snapshot, null);
        }

        TomlConfigurationParseResult parseResult = TomlConfigurationParser.Parse(snapshot, localDiagnostics, cancellationToken);
        cancellationToken.ThrowIfCancellationRequested();

        SolutionConfigurationBindResult bindResult = SolutionConfigurationBinder.Bind(snapshot, localDiagnostics, parseResult.Document, cancellationToken);
        cancellationToken.ThrowIfCancellationRequested();

        SolutionDefinition? solution = localDiagnostics.HasErrors() ? null : bindResult.Solution;

        SolutionMembershipResolutionResult? membership = resolveMembership && solution is not null
            ? SolutionMembershipResolver.Resolve(snapshot, parseResult.Document, localDiagnostics, cancellationToken)
            : null;

        cancellationToken.ThrowIfCancellationRequested();
        diagnosticReporter.CommitReporter(localDiagnostics);

        return new SolutionAnalysisResult(snapshot, solution)
        {
            Membership = membership
        };
    }
}
