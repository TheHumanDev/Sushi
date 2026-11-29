using System.Diagnostics.CodeAnalysis;
using Sushi.Compiler.Diagnostics;
using Sushi.Core.Diagnostics;
using Sushi.Core.Lexing;
using Sushi.Core.Lexing.Tokenization;
using Sushi.Core.Parsing.Syntax;

namespace Sushi.Compiler.Parsing;

public sealed class FunctionParser(IKeywordProvider keywordProvider) : IParser<FunctionDeclarationSyntax>
{
    /// <inheritdoc />
    public bool CanStart([NotNull] ParsingContext context)
    {
        if (!context.Cursor.TryPeek(out LexToken accessModifier) || !keywordProvider.IsAccessModifier(accessModifier, context.Cursor.Snapshot))
        {
            return false;
        }

        if (!context.Cursor.TryPeek(out LexToken returnType, lookahead: 1) || !IsSupportedReturnType(context, returnType))
        {
            return false;
        }

        if (!context.Cursor.TryPeek(out LexToken name, lookahead: 2) || name.Type is not LexTokenType.Identifier and not LexTokenType.EscapedIdentifier)
        {
            return false;
        }

        if (!context.Cursor.TryPeek(out LexToken openParenthesis, lookahead: 3) || !context.Cursor.IsPunctuation(openParenthesis, (byte)'('))
        {
            return false;
        }

        return true;
    }

    /// <inheritdoc />
    public async Task<FunctionDeclarationSyntax> Parse([NotNull] ParsingContext context, [NotNull] IDiagnosticReporter diagnosticReporter, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(context);
        ArgumentNullException.ThrowIfNull(diagnosticReporter);
        cancellationToken.ThrowIfCancellationRequested();

        IDiagnosticReporter localDiagnostics = new DiagnosticReporter();

        SyntaxToken accessModifier = context.Cursor.ParseAccessModifier(localDiagnostics);
        SyntaxToken returnType = ParseReturnType(context, localDiagnostics);
        SyntaxToken name = ParseNameComponent(context, localDiagnostics, "Expected function name.", skipUnknown: false);
        SyntaxToken openParenthesis = context.Cursor.ParsePunctuation((byte)'(', SyntaxType.OpenParenthesisToken, "Expected \"(\" after function name.", localDiagnostics);
        (IReadOnlyList<ParameterSyntax> parameters, IReadOnlyList<SyntaxToken> separators) = await ParseParameters(context, localDiagnostics, cancellationToken);
        SyntaxToken closeParenthesis = context.Cursor.ParsePunctuation((byte)')', SyntaxType.CloseParenthesisToken, "Expected \")\" after function parameter list.", localDiagnostics);
        BlockSyntax body = await context.BlockParser.Parse(context, localDiagnostics, cancellationToken);

        diagnosticReporter.CommitReporter(localDiagnostics);
        return new FunctionDeclarationSyntax(accessModifier, returnType, name, openParenthesis, parameters, separators, closeParenthesis, body);
    }

    private static bool IsSupportedReturnType(ParsingContext context, LexToken token)
    => token.Type is LexTokenType.Identifier or LexTokenType.EscapedIdentifier
        || (token.Type is LexTokenType.Keyword && context.Cursor.TokenTextEquals(token, "void"u8));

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

    private static Task<(IReadOnlyList<ParameterSyntax> Parameters, IReadOnlyList<SyntaxToken> Separators)> ParseParameters(ParsingContext context, IDiagnosticReporter diagnosticReporter, CancellationToken cancellationToken)
    {
        List<ParameterSyntax> parameters = [];
        List<SyntaxToken> separators = [];

        if (!context.Cursor.TryPeek(out LexToken next) || context.Cursor.IsPunctuation(next, (byte)')') || context.Cursor.IsPunctuation(next, (byte)'{'))
        {
            return Task.FromResult<(IReadOnlyList<ParameterSyntax>, IReadOnlyList<SyntaxToken>)>((parameters, separators));
        }

        while (true)
        {
            cancellationToken.ThrowIfCancellationRequested();

            SyntaxToken type = ParseParameterType(context, diagnosticReporter);
            SyntaxToken name = ParseParameterName(context, diagnosticReporter);
            parameters.Add(new ParameterSyntax(type, name));

            if (context.Cursor.TryConsumePunctuation((byte)',', out LexToken comma))
            {
                separators.Add(new SyntaxToken(SyntaxType.CommaToken, comma));

                if (!context.Cursor.TryPeek(out next) || context.Cursor.IsPunctuation(next, (byte)')') || context.Cursor.IsPunctuation(next, (byte)'{'))
                {
                    int position = context.Cursor.Position;
                    context.Cursor.AccumulateExpectedDiagnostic("Expected parameter declaration after comma.", position, diagnosticReporter);

                    SyntaxToken missingType = SyntaxToken.Missing(SyntaxType.IdentifierToken, context.Cursor.Snapshot, position);
                    SyntaxToken missingName = SyntaxToken.Missing(SyntaxType.IdentifierToken, context.Cursor.Snapshot, position);

                    parameters.Add(new ParameterSyntax(missingType, missingName));
                    break;
                }

                continue;
            }

            if (!context.Cursor.TryPeek(out next) || context.Cursor.IsPunctuation(next, (byte)')') || context.Cursor.IsPunctuation(next, (byte)'{'))
            {
                break;
            }

            if (next.Type is not (LexTokenType.Identifier or LexTokenType.EscapedIdentifier))
            {
                break;
            }

            int missingCommaPosition = context.Cursor.Position;
            context.Cursor.AccumulateExpectedDiagnostic("Expected comma between parameters.", missingCommaPosition, diagnosticReporter);
            separators.Add(SyntaxToken.Missing(SyntaxType.CommaToken, context.Cursor.Snapshot, missingCommaPosition));
        }

        return Task.FromResult<(IReadOnlyList<ParameterSyntax>, IReadOnlyList<SyntaxToken>)>((parameters, separators));
    }

    private static SyntaxToken ParseParameterName(ParsingContext context, IDiagnosticReporter diagnosticReporter)
    {
        if (context.Cursor.TryPeek(out LexToken token)
            && token.Type is LexTokenType.Unknown
            && IsDiscardSpelling(context, token))
        {
            context.Cursor.TryAdvance(out LexToken discard);
            return new SyntaxToken(SyntaxType.IdentifierToken, discard);
        }

        return ParseNameComponent(context, diagnosticReporter, "Expected parameter name.", skipUnknown: false);
    }

    private static bool IsDiscardSpelling(ParsingContext context, LexToken token)
    => context.Cursor.Snapshot.Bytes.Span[token.Span.Start..token.Span.End].SequenceEqual("_"u8);

    private static SyntaxToken ParseParameterType(ParsingContext context, IDiagnosticReporter diagnosticReporter)
    {
        if (context.Cursor.TryConsumeIdentifier(out LexToken token))
        {
            SyntaxType type = token.Type is LexTokenType.EscapedIdentifier ? SyntaxType.EscapedIdentifierToken : SyntaxType.IdentifierToken;
            return new SyntaxToken(type, token);
        }

        int position = context.Cursor.Position;
        context.Cursor.AccumulateExpectedDiagnostic("Expected parameter type.", position, diagnosticReporter);
        return SyntaxToken.Missing(SyntaxType.IdentifierToken, context.Cursor.Snapshot, position);
    }

    private static SyntaxToken ParseReturnType(ParsingContext context, IDiagnosticReporter diagnosticReporter)
    {
        ArgumentNullException.ThrowIfNull(diagnosticReporter);

        if (context.Cursor.TryPeek(out LexToken token))
        {
            SyntaxType type = token.Type switch
            {
                LexTokenType.Identifier => SyntaxType.IdentifierToken,
                LexTokenType.EscapedIdentifier => SyntaxType.EscapedIdentifierToken,
                LexTokenType.Keyword when context.Cursor.TokenTextEquals(token, "void"u8) => SyntaxType.VoidKeyword,
                _ => default
            };

            if (type != default)
            {
                context.Cursor.TryAdvance(out _);
                return new SyntaxToken(type, token);
            }
        }

        int position = context.Cursor.Position;
        context.Cursor.AccumulateExpectedDiagnostic("Expected function return type.", position, diagnosticReporter);
        return SyntaxToken.Missing(SyntaxType.IdentifierToken, context.Cursor.Snapshot, position);
    }
}
