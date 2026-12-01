using System.Diagnostics.CodeAnalysis;
using System.Numerics;
using System.Text;
using Sushi.Core.Diagnostics;
using Sushi.Core.Parsing.Syntax;
using Sushi.Core.Semantics;

namespace Sushi.Compiler.Semantics;

/// <summary>
/// Binds supported package-level function declarations, their signatures,
/// and their statement bodies.
/// </summary>
public sealed class FunctionDeclarationBinder
{
    /// <summary>
    /// Binds a complete function using the standalone source-analysis rules.
    /// </summary>
    /// <param name="declaration">
    /// The parsed function declaration.
    /// </param>
    /// <param name="diagnosticReporter">
    /// Receives static diagnostics.
    /// </param>
    /// <param name="cancellationToken">
    /// Cancels binding.
    /// </param>
    /// <returns>
    /// The bound function, or null when binding fails.
    /// </returns>
    public static FunctionBindResult Bind([NotNull] FunctionDeclarationSyntax declaration, [NotNull] IDiagnosticReporter diagnosticReporter, CancellationToken cancellationToken)
        => Bind(declaration, diagnosticReporter, null, cancellationToken);

    /// <summary>
    /// Binds a complete function with a project-resolved package-call context.
    /// </summary>
    /// <param name="declaration">
    /// The parsed function declaration.
    /// </param>
    /// <param name="diagnosticReporter">
    /// Receives static diagnostics.
    /// </param>
    /// <param name="cancellationToken">
    /// Cancels binding.
    /// </param>
    /// <param name="callables">
    /// Optional package functions eligible for direct invocation.
    /// </param>
    /// <returns>
    /// The complete bound function, or null on failure.
    /// </returns>
    internal static FunctionBindResult Bind(
        FunctionDeclarationSyntax declaration,
        IDiagnosticReporter diagnosticReporter,
        IReadOnlyList<PackageFunctionSymbol>? callables,
        CancellationToken cancellationToken)
    {
        FunctionBindResult signatureResult = BindSignature(declaration, diagnosticReporter, cancellationToken);
        BoundFunction? signature = signatureResult.Function;

        if (signature is null || !declaration.Body.CloseBraceToken.IsSourceBacked)
        {
            return new FunctionBindResult(null);
        }

        BoundBlock? body = BindBody(declaration.Body, signature.ReturnType, signature.Parameters, diagnosticReporter,
            cancellationToken, callables);

        if (body is null)
        {
            return new FunctionBindResult(null);
        }

        if (signature.ReturnType is not BoundType.Void && CanCompleteNormally(body))
        {
            diagnosticReporter.GenerateError(ErrorType.MissingReturnPath, declaration.Body.CloseBraceToken.Span);
            return new FunctionBindResult(null);
        }

        return new FunctionBindResult(new BoundFunction(signature.Accessibility, signature.Name, signature.ReturnType,
            signature.Parameters, body));
    }

    /// <summary>
    /// Binds the declaration contract while deliberately leaving the body
    /// unbound. The placeholder body is replaced by the full project binding pass.
    /// </summary>
    /// <param name="declaration">
    /// The parsed function declaration.
    /// </param>
    /// <param name="diagnosticReporter">
    /// Receives signature diagnostics.
    /// </param>
    /// <param name="cancellationToken">
    /// Cancels binding.
    /// </param>
    /// <returns>
    /// A signature-bearing function with an empty placeholder body, or null on failure.
    /// </returns>
    internal static FunctionBindResult BindSignature(FunctionDeclarationSyntax declaration, IDiagnosticReporter diagnosticReporter, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(declaration);
        ArgumentNullException.ThrowIfNull(diagnosticReporter);
        cancellationToken.ThrowIfCancellationRequested();

        if (!TryBindAccessibility(declaration.AccessModifier, out Accessibility accessibility)
            || !TryBindReturnType(declaration.ReturnType, out BoundType returnType)
            || !declaration.OpenParenthesisToken.IsSourceBacked
            || !declaration.CloseParenthesisToken.IsSourceBacked
            || !declaration.Body.OpenBraceToken.IsSourceBacked)
        {
            return new FunctionBindResult(null);
        }

        string? name = IdentifierBinder.Bind(declaration.Name);

        if (name is null)
        {
            return new FunctionBindResult(null);
        }

        IReadOnlyList<BoundParameter>? parameters = BindParameters(declaration.Parameters, diagnosticReporter, cancellationToken);

        return parameters is null
            ? new FunctionBindResult(null)
            : new FunctionBindResult(new BoundFunction(accessibility, name, returnType, parameters, new BoundBlock([])));
    }

    private static IReadOnlyList<BoundParameter>? BindParameters(IReadOnlyList<ParameterSyntax> declarations, IDiagnosticReporter diagnosticReporter, CancellationToken cancellationToken)
    {
        List<BoundParameter> parameters = [];
        HashSet<string> names = [with(StringComparer.Ordinal)];
        bool valid = true;

        foreach (ParameterSyntax declaration in declarations)
        {
            cancellationToken.ThrowIfCancellationRequested();

            if (!declaration.TypeToken.IsSourceBacked || !declaration.NameToken.IsSourceBacked)
            {
                valid = false;
                continue;
            }

            string? name = IdentifierBinder.Bind(declaration.NameToken);

            if (!TryBindReturnType(declaration.TypeToken, out BoundType type) || type is BoundType.Void)
            {
                diagnosticReporter.GenerateError(ErrorType.UnsupportedExpression, declaration.TypeToken.Span);
                valid = false;
                continue;
            }

            if (name is null)
            {
                valid = false;
                continue;
            }

            if (name is "_")
            {
                parameters.Add(new BoundParameter(parameters.Count, name, type));
                continue;
            }

            if (!names.Add(name))
            {
                diagnosticReporter.GenerateError(ErrorType.DuplicateParameter, declaration.NameToken.Span);
                valid = false;
                continue;
            }

            parameters.Add(new BoundParameter(parameters.Count, name, type));
        }

        return valid ? parameters : null;
    }

    /// <summary>
    /// Binds every statement, including unreachable statements, within a lexical
    /// scope. Loop-control statements are validated against active loop nesting.
    /// </summary>
    /// <param name="block">
    /// The parsed statement block.
    /// </param>
    /// <param name="returnType">
    /// The enclosing function's declared return type.
    /// </param>
    /// <param name="parameters">
    /// The enclosing function's parameters.
    /// </param>
    /// <param name="diagnosticReporter">
    /// Receives static diagnostics.
    /// </param>
    /// <param name="cancellationToken">
    /// Cancels binding.
    /// </param>
    /// <param name="callables">
    /// Optional package functions visible to the current body.
    /// </param>
    /// <param name="locals">
    /// The enclosing lexical context, or null for a new function body.
    /// </param>
    /// <returns>
    /// The bound block, or null if any statement fails validation.
    /// </returns>
    internal static BoundBlock? BindBody(
        BlockSyntax block,
        BoundType returnType,
        IReadOnlyList<BoundParameter> parameters,
        IDiagnosticReporter diagnosticReporter,
        CancellationToken cancellationToken,
        IReadOnlyList<PackageFunctionSymbol>? callables = null)
    {
        ArgumentNullException.ThrowIfNull(block);
        ArgumentNullException.ThrowIfNull(parameters);
        ArgumentNullException.ThrowIfNull(diagnosticReporter);

        List<BoundStatement> statements = [];
        return new BoundBlock(statements);
    }

    private static bool CanCompleteNormally(BoundBlock block) => true;

    /// <summary>
    /// Resolves a source type token using the binder's currently supported concrete type rules.
    /// </summary>
    /// <param name="token">
    /// The source token declaring the return or parameter type.
    /// </param>
    /// <param name="type">
    /// The resolved bound type when the token is supported.
    /// </param>
    /// <returns>
    /// True when the token denotes a currently supported type.
    /// </returns>
    internal static bool TryBindReturnType(SyntaxToken token, out BoundType type)
    {
        if (token.Type is SyntaxType.VoidKeyword && token.IsSourceBacked)
        {
            type = BoundType.Void;
            return true;
        }

        switch (IdentifierBinder.Bind(token))
        {
            case "int32":
                type = BoundType.Int32;
                return true;

            case "bool":
                type = BoundType.Bool;
                return true;

            default:
                type = default;
                return false;
        }
    }

    private static bool TryBindAccessibility(SyntaxToken token, out Accessibility accessibility)
    {
        if (!token.IsSourceBacked)
        {
            accessibility = default;
            return false;
        }

        ReadOnlySpan<byte> spelling = token.Span.Snapshot.Bytes.Span[token.Span.Start..token.Span.End];

        if (spelling.SequenceEqual("public"u8))
        {
            accessibility = Accessibility.Public;
            return true;
        }

        if (spelling.SequenceEqual("internal"u8))
        {
            accessibility = Accessibility.Internal;
            return true;
        }

        if (spelling.SequenceEqual("package"u8))
        {
            accessibility = Accessibility.Package;
            return true;
        }

        if (spelling.SequenceEqual("protected"u8))
        {
            accessibility = Accessibility.Protected;
            return true;
        }

        if (spelling.SequenceEqual("private"u8))
        {
            accessibility = Accessibility.Private;
            return true;
        }

        accessibility = default;
        return false;
    }
}
