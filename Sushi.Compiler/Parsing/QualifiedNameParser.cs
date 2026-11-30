using System.Diagnostics.CodeAnalysis;
using Sushi.Compiler.Diagnostics;
using Sushi.Compiler.Parsing.Syntax;
using Sushi.Core.Diagnostics;
using Sushi.Core.Lexing.Tokenization;
using Sushi.Core.Parsing.Syntax;
using Sushi.Core.Source;

namespace Sushi.Compiler.Parsing;

/// <summary>
/// Parses qualified names such as namespace names.
/// </summary>
public sealed class QualifiedNameParser : IParser<QualifiedNameSyntax>
{
    /// <inheritdoc />
    public bool CanStart([NotNull] ParsingContext context) => true;

    /// <inheritdoc />
    public Task<QualifiedNameSyntax> Parse([NotNull] ParsingContext context, [NotNull] IDiagnosticReporter diagnosticReporter, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(diagnosticReporter);

        List<SyntaxToken> segments = [ParseNameComponent(context, diagnosticReporter, $"Expected qualified name.", skipUnknown: false)];
        List<SyntaxToken> separators = [];

        while (context.Cursor.TryConsumePunctuation((byte)'.', out LexToken dot, skipUnknown: true))
        {
            SyntaxToken separator = new(SyntaxType.DotToken, dot);

            RequireSyntacticAdjacency(context, segments[^1], separator, $"\".\" must immediately follow the preceding qualified name component.", diagnosticReporter);

            SyntaxToken segment = ParseNameComponent(context, diagnosticReporter, $"Expected identifier after \".\" in qualified name.", skipUnknown: true);

            RequireSyntacticAdjacency(context, separator, segment, $"A qualified name component must immediately follow \".\".", diagnosticReporter);

            separators.Add(separator);
            segments.Add(segment);
        }

        return Task.FromResult(new QualifiedNameSyntax(segments, separators));
    }

    private static SyntaxToken ParseNameComponent([NotNull] ParsingContext context, [NotNull] IDiagnosticReporter diagnosticReporter, string diagnosticMessage, bool skipUnknown)
    {
        ArgumentNullException.ThrowIfNull(context);
        ArgumentNullException.ThrowIfNull(diagnosticReporter);

        if (context.Cursor.TryConsumeIdentifier(out LexToken token, skipUnknown))
        {
            SyntaxType type = token.Type is LexTokenType.EscapedIdentifier
                ? SyntaxType.EscapedIdentifierToken
                : SyntaxType.IdentifierToken;

            return new SyntaxToken(type, token);
        }

        int position = context.Cursor.Position;
        context.Cursor.AccumulateExpectedDiagnostic(diagnosticMessage, position, diagnosticReporter);
        return SyntaxToken.Missing(SyntaxType.IdentifierToken, context.Cursor.Snapshot, position);
    }

    /// <summary>
    /// Diagnoses source-backed material separating components whose grammar requires adjacency.
    /// Missing components have their own diagnostics and do not generate adjacency errors.
    /// </summary>
    /// <param name="context">
    /// The parsing context.
    /// </param>
    /// <param name="left">
    /// The preceding syntax token.
    /// </param>
    /// <param name="right">
    /// The following syntax token.
    /// </param>
    /// <param name="message">
    /// The diagnostic message when tokens are separated.
    /// </param>
    /// <param name="diagnosticReporter">
    /// The reporter receiving diagnostics.
    /// </param>
    private static void RequireSyntacticAdjacency([NotNull] ParsingContext context, SyntaxToken left, SyntaxToken right, string message, IDiagnosticReporter diagnosticReporter)
    {
        ArgumentNullException.ThrowIfNull(diagnosticReporter);

        if (!left.IsSourceBacked || !right.IsSourceBacked)
        {
            return;
        }

        SourceSpan leftSpan = left.Span;
        SourceSpan rightSpan = right.Span;

        if (leftSpan.End == rightSpan.Start)
        {
            return;
        }

        if (leftSpan.End > rightSpan.Start)
        {
            throw new InvalidOperationException("Adjacency participants must occur in source order without overlapping.");
        }

        diagnosticReporter.GenerateErrorWithCustomMessage(
            ErrorType.RequiredSyntacticAdjacency,
            message,
            new SourceSpan(context.Cursor.Snapshot, leftSpan.End, rightSpan.Start));
    }
}
