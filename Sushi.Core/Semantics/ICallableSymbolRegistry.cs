using System.Diagnostics.CodeAnalysis;
using Sushi.Core.Analysis;

namespace Sushi.Core.Semantics;

/// <summary>
/// Handles registration of callable symbols and visibility.
/// </summary>
public interface ICallableSymbolRegistry
{
    /// <summary>
    /// Selects symbols based on their package, namespace, and accessibility given the specified scope.
    /// </summary>
    /// <param name="source">
    /// The <see cref="SourceAnalysisResult" /> that represents the scope.
    /// </param>
    /// <param name="cancellationToken">
    /// The token used to cancel selection.
    /// </param>
    /// <returns>
    /// The list of visible <see cref="PackageFunctionSymbol"/> objects in the scope.
    /// </returns>
    public IReadOnlyList<PackageFunctionSymbol> SelectVisible([NotNull] SourceAnalysisResult source, CancellationToken cancellationToken);

    /// <summary>
    /// Tests the established package and namespace boundary shared by compilation consumers.
    /// </summary>
    /// <param name="sourceA">
    /// The first <see cref="SourceAnalysisResult" /> to compare.
    /// </param>
    /// <param name="sourceB">
    /// The second <see cref="SourceAnalysisResult" /> to compare.
    /// </param>
    /// <returns>
    /// True if the two <see cref="SourceAnalysisResult" /> objects are of the same scope. False otherwise.
    /// </returns>
    public bool BelongsToSameScope([NotNull] SourceAnalysisResult sourceA, [NotNull] SourceAnalysisResult sourceB);
}
