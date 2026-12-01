using System.Collections.ObjectModel;
using System.Diagnostics.CodeAnalysis;
using Sushi.Compiler.Parsing.Syntax;
using Sushi.Core.Analysis;
using Sushi.Core.Diagnostics;
using Sushi.Core.Parsing.Syntax;
using Sushi.Core.Semantics;

namespace Sushi.Compiler.Semantics;

/// <inheritdoc cref="ICallableSymbolRegistry"/>
public sealed class CallableSymbolRegistry : ICallableSymbolRegistry
{
    private readonly List<CallableSymbol> registry = [];

    /// <inheritdoc />
    public Task RegisterSymbols([NotNull] IEnumerable<SourceAnalysisResult> sources, [NotNull] IDiagnosticReporter diagnosticReporter, CancellationToken cancellationToken)
    {
        foreach (SourceAnalysisResult source in sources)
        {
            cancellationToken.ThrowIfCancellationRequested();

            SourceFileSyntax syntax = (SourceFileSyntax)source.Tree.Root;

            if (source.Functions.Count != syntax.FunctionDeclarations.Count)
            {
                diagnosticReporter.GenerateErrorWithCustomMessage(
                    ErrorType.UnsupportedExpression,
                    "A project function has a signature unsupported by the current executable subset.",
                    syntax.Span);

                continue;
            }

            for (int i = 0; i < syntax.FunctionDeclarations.Count; i++)
            {
                cancellationToken.ThrowIfCancellationRequested();

                BoundFunction signature = source.Functions[i];
                FunctionDeclarationSyntax declaration = syntax.FunctionDeclarations[i];
                string symbol = $"__sushi_package_function_{this.registry.Count}";

                PackageFunctionSymbol callable = new(signature, symbol) { Declaration = declaration };
                this.registry.Add(new CallableSymbol(source, declaration, callable));
            }
        }

        return Task.CompletedTask;
    }

    /// <inheritdoc />
    public Task<IReadOnlyList<PackageFunctionSymbol>> SelectVisible([NotNull] SourceAnalysisResult source, CancellationToken cancellationToken)
    {
        List<PackageFunctionSymbol> visible = [];
        foreach (CallableSymbol item in this.registry)
        {
            cancellationToken.ThrowIfCancellationRequested();
            if (this.BelongsToSameScope(item.Source, source)
                && item.Callable.Function.Accessibility is not (Accessibility.Private or Accessibility.Protected))
            {
                visible.Add(item.Callable);
            }
        }

        IReadOnlyList<PackageFunctionSymbol> result = new ReadOnlyCollection<PackageFunctionSymbol>([..visible]);

        return Task.FromResult(result);
    }

    /// <inheritdoc />
    public bool BelongsToSameScope([NotNull] SourceAnalysisResult sourceA, [NotNull] SourceAnalysisResult sourceB)
        => sourceA.Package is not null
            && sourceB.Package is not null
            && sourceA.Namespace is not null
            && sourceB.Namespace is not null
            && sourceA.Package.QualifiedName.Equals(sourceB.Package.QualifiedName, StringComparison.Ordinal)
            && sourceA.Namespace.QualifiedName.Equals(sourceB.Namespace.QualifiedName, StringComparison.Ordinal);

    /// <inheritdoc />
    public Task<IReadOnlyList<CallableSymbol>> SelectAll() => Task.FromResult<IReadOnlyList<CallableSymbol>>(new ReadOnlyCollection<CallableSymbol>([..this.registry]));
}
