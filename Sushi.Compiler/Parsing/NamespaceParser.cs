using System.Diagnostics.CodeAnalysis;
using Sushi.Compiler.Diagnostics;
using Sushi.Compiler.Parsing.Syntax;
using Sushi.Core.Diagnostics;
using Sushi.Core.Lexing.Tokenization;
using Sushi.Core.Parsing.Syntax;

namespace Sushi.Compiler.Parsing;

/// <summary>
/// Parses namespace declarations.
/// </summary>
public sealed class NamespaceParser : IParser<NamespaceDeclarationSyntax>
{
    /// <inheritdoc />
    public bool CanStart([NotNull] ParsingContext context)
        => context.Cursor.TryPeek(out LexToken token)
            && token.Type is LexTokenType.Keyword
            && context.Cursor.TokenTextEquals(token, "namespace"u8);

    /// <inheritdoc />
    public async Task<NamespaceDeclarationSyntax> Parse([NotNull] ParsingContext context, [NotNull] IDiagnosticReporter diagnosticReporter, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(diagnosticReporter);
        cancellationToken.ThrowIfCancellationRequested();

        IDiagnosticReporter localDiagnostics = new DiagnosticReporter();

        SyntaxToken namespaceKeyword = context.Cursor.ParseKeyword("namespace"u8, SyntaxType.NamespaceKeyword, "Expected \"namespace\" keyword.", localDiagnostics);
        QualifiedNameSyntax name = await context.QualifiedNameParser.Parse(context, localDiagnostics, cancellationToken);
        SyntaxToken semicolonToken = context.Cursor.ParsePunctuation((byte)';', SyntaxType.SemicolonToken, "Expected \";\" after namespace declaration.", localDiagnostics);

        diagnosticReporter.CommitReporter(localDiagnostics);
        return new NamespaceDeclarationSyntax(namespaceKeyword, name, semicolonToken);
    }
}
