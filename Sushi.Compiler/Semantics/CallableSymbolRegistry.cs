using System.Diagnostics.CodeAnalysis;
using Sushi.Core.Analysis;
using Sushi.Core.Semantics;

namespace Sushi.Compiler.Semantics;

/// <inheritdoc cref="ICallableSymbolRegistry"/>
public sealed class CallableSymbolRegistry : ICallableSymbolRegistry
{
    /// <inheritdoc />
    public bool BelongsToSameScope([NotNull] SourceAnalysisResult sourceA, [NotNull] SourceAnalysisResult sourceB) => throw new NotImplementedException();

    /// <inheritdoc />
    public IReadOnlyList<PackageFunctionSymbol> SelectVisible([NotNull] SourceAnalysisResult source, CancellationToken cancellationToken) => throw new NotImplementedException();
}
