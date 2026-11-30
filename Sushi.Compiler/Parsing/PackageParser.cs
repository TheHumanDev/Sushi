using System.Diagnostics.CodeAnalysis;
using Sushi.Compiler.Diagnostics;
using Sushi.Compiler.Parsing.Syntax;
using Sushi.Core.Diagnostics;
using Sushi.Core.Lexing.Tokenization;
using Sushi.Core.Parsing.Syntax;

namespace Sushi.Compiler.Parsing;

/// <summary>
/// Parses package declarations.
/// </summary>
public sealed class PackageParser : IParser<PackageDeclarationSyntax>
{
    /// <inheritdoc />
    public bool CanStart([NotNull] ParsingContext context)
        => context.Cursor.TryPeek(out LexToken token)
            && token.Type is LexTokenType.Keyword
            && context.Cursor.TokenTextEquals(token, "package"u8);

    /// <inheritdoc />
    public async Task<PackageDeclarationSyntax> Parse([NotNull] ParsingContext context, [NotNull] IDiagnosticReporter diagnosticReporter, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(diagnosticReporter);
        cancellationToken.ThrowIfCancellationRequested();

        IDiagnosticReporter localDiagnostics = new DiagnosticReporter();

        SyntaxToken packageKeyword = context.Cursor.ParseKeyword("package"u8, SyntaxType.PackageKeyword, "Expected \"package\" keyword.", localDiagnostics);
        QualifiedNameSyntax name = await context.QualifiedNameParser.Parse(context, localDiagnostics, cancellationToken);
        SyntaxToken semicolonToken = context.Cursor.ParsePunctuation((byte)';', SyntaxType.SemicolonToken, "Expected \";\" after package declaration.", localDiagnostics);

        diagnosticReporter.CommitReporter(localDiagnostics);
        return new PackageDeclarationSyntax(packageKeyword, name, semicolonToken);
    }
}
