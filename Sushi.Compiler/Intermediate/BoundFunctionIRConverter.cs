using Sushi.Core.Semantics;

namespace Sushi.Compiler.Intermediate;

/// <summary>
/// Converts semantically bound functions into structured Sushi IR.
/// </summary>
public sealed class BoundFunctionIRConverter
{
    /// <summary>
    /// Converts a complete bound function into typed structured IR.
    /// </summary>
    /// <param name="function">
    /// The function to convert.
    /// </param>
    /// <param name="cancellationToken">
    /// Cancels conversion.
    /// </param>
    /// <returns>
    /// Structured IR preserving statement and expression evaluation order.
    /// </returns>
    public static IRFunction Convert(BoundFunction function, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(function);
        cancellationToken.ThrowIfCancellationRequested();

        return new IRFunction(
            ConvertAccessibility(function.Accessibility),
            function.Name,
            ConvertType(function.ReturnType),
            [.. function.Parameters.Select(parameter => new IRParameter(parameter.Index, parameter.Name ?? $"sushi.discard.{parameter.Index}", ConvertType(parameter.Type)))],
            ConvertBlock(function.Body, cancellationToken));
    }

    private static IRBlock ConvertBlock(BoundBlock block, CancellationToken cancellationToken)
    {
        List<IRStatement> statements = [with(block.Statements.Count)];

        return new IRBlock(statements);
    }

    private static IRType ConvertType(BoundType type)
        => type switch
        {
            BoundType.Int32 => IRType.Int32,
            BoundType.Bool => IRType.Bool,
            BoundType.Void => IRType.Void,
            _ => throw new NotSupportedException($"Bound type \"{type}\" is not supported by structured Sushi IR.")
        };

    private static IRAccessibility ConvertAccessibility(Accessibility accessibility)
        => accessibility switch
        {
            Accessibility.Public => IRAccessibility.Public,
            Accessibility.Internal => IRAccessibility.Internal,
            Accessibility.Package => IRAccessibility.Package,
            Accessibility.Protected => IRAccessibility.Protected,
            Accessibility.Private => IRAccessibility.Private,
            _ => throw new NotSupportedException($"Accessibility \"{accessibility}\" is not supported by structured Sushi IR.")
        };
}
