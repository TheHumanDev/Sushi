using Sushi.Core.Analysis;
using Sushi.Core.Parsing.Syntax;

namespace Sushi.Core.Semantics;

/// <summary>
/// Connects a compiler-owned callable identity to its exact defining source declaration.
/// </summary>
/// <param name="Source">
/// The source analysis result that this callable identity.
/// </param>
/// <param name="Declaration">
/// The declaration of the callable.
/// </param>
/// <param name="Callable">
/// The callable.
/// </param>
public sealed record CallableSymbol(SourceAnalysisResult Source, FunctionDeclarationSyntax Declaration, PackageFunctionSymbol Callable);
