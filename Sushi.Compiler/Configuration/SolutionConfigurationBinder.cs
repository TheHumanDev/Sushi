using System.Diagnostics.CodeAnalysis;
using Sushi.Compiler.Configuration.Toml;
using Sushi.Compiler.Diagnostics;
using Sushi.Core.Analysis;
using Sushi.Core.Diagnostics;
using Sushi.Core.Source;

namespace Sushi.Compiler.Configuration;

/// <summary>
/// Handles binding of solution configuration.
/// </summary>
public static class SolutionConfigurationBinder
{
    /// <summary>
    /// Binds the Toml source.
    /// </summary>
    /// <param name="snapshot">
    /// The source snapshot associated with the binding.
    /// </param>
    /// <param name="diagnosticReporter">
    /// The reporter used to accumulate diagnostics.
    /// </param>
    /// <param name="document">
    /// The Toml configuration table.
    /// </param>
    /// <param name="cancellationToken">
    /// The token used to cancel binding.
    /// </param>
    /// <returns>
    /// The new <see cref="ProjectConfigurationBindResult" />.
    /// </returns>
    public static SolutionConfigurationBindResult Bind(
        [NotNull] SourceSnapshot snapshot,
        [NotNull] IDiagnosticReporter diagnosticReporter,
        [NotNull] TomlConfigurationTable document,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(snapshot);
        ArgumentNullException.ThrowIfNull(diagnosticReporter);
        ArgumentNullException.ThrowIfNull(document);

        cancellationToken.ThrowIfCancellationRequested();

        IDiagnosticReporter localDiagnostics = new DiagnosticReporter();

        ValidateKnownKeys(document, localDiagnostics, string.Empty, cancellationToken, "name", "projects");

        string? name = BindName(document, localDiagnostics);
        IReadOnlyList<string>? projectPaths = BindProjectPaths(snapshot, document, localDiagnostics, cancellationToken);

        SolutionDefinition? solution = !localDiagnostics.HasErrors() && projectPaths is not null
            ? new SolutionDefinition(name, projectPaths)
            : null;

        diagnosticReporter.CommitReporter(localDiagnostics);

        return new SolutionConfigurationBindResult(solution);
    }

    /// <summary>
    /// Binds the optional display name.
    /// </summary>
    private static string? BindName(TomlConfigurationTable document, IDiagnosticReporter diagnosticReporter)
    {
        if (!document.TryGetProperty("name", out TomlConfigurationProperty property))
        {
            return null;
        }

        if (property.Value is TomlConfigurationInvalid)
        {
            return null;
        }

        if (property.Value is TomlConfigurationString value)
        {
            return value.Value;
        }

        ReportInvalidValueType(diagnosticReporter, "name", "string", property.Value.Span);
        return null;
    }

    /// <summary>
    /// Binds the required project membership declarations.
    /// </summary>
    private static IReadOnlyList<string>? BindProjectPaths(
        SourceSnapshot snapshot,
        TomlConfigurationTable document,
        IDiagnosticReporter diagnosticReporter,
        CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();

        if (!document.TryGetProperty("projects", out TomlConfigurationProperty projectsProperty))
        {
            ReportMissingRequiredKey(snapshot, diagnosticReporter, "projects");
            return null;
        }

        if (projectsProperty.Value is TomlConfigurationInvalid)
        {
            return null;
        }

        if (projectsProperty.Value is not TomlConfigurationTable projectsTable)
        {
            ReportInvalidValueType(diagnosticReporter, "projects", "table", projectsProperty.Value.Span);
            return null;
        }

        ValidateKnownKeys(projectsTable, diagnosticReporter, "projects", cancellationToken, "paths");

        if (!projectsTable.TryGetProperty("paths", out TomlConfigurationProperty pathsProperty))
        {
            ReportMissingRequiredKey(snapshot, diagnosticReporter, "projects.paths");
            return null;
        }

        if (pathsProperty.Value is TomlConfigurationInvalid)
        {
            return null;
        }

        if (pathsProperty.Value is not TomlConfigurationArray array)
        {
            ReportInvalidValueType(diagnosticReporter, "projects.paths", "string array", pathsProperty.Value.Span);
            return null;
        }

        if (array.Items.Count == 0)
        {
            diagnosticReporter.GenerateError(ErrorType.TomlEmptySolutionProjects, array.Span);
            return null;
        }

        List<string> paths = [];
        bool valid = true;

        foreach (TomlConfigurationValue item in array.Items)
        {
            cancellationToken.ThrowIfCancellationRequested();

            if (item is TomlConfigurationString value)
            {
                paths.Add(value.Value);
                continue;
            }

            if (item is not TomlConfigurationInvalid)
            {
                ReportInvalidValueType(diagnosticReporter, "projects.paths", "array of strings", item.Span);
            }

            valid = false;
        }

        return valid ? [.. paths] : null;
    }

    /// <summary>
    /// Validates the keys within the table are recognized by the schema,
    /// and rejects them if they are invalid.
    /// </summary>
    private static void ValidateKnownKeys(
        TomlConfigurationTable table,
        IDiagnosticReporter diagnosticReporter,
        string prefix,
        CancellationToken cancellationToken,
        params string[] knownKeys)
    {
        foreach (TomlConfigurationProperty property in table.Properties.Values)
        {
            cancellationToken.ThrowIfCancellationRequested();

            if (knownKeys.Contains(property.Name, StringComparer.Ordinal))
            {
                continue;
            }

            string qualifiedName = string.IsNullOrEmpty(prefix)
                ? property.Name
                : $"{prefix}.{property.Name}";

            diagnosticReporter.GenerateErrorWithCustomMessage(
                ErrorType.TomlUnknownConfigurationKey,
                $"Unknown solution configuration key \"{qualifiedName}\".",
                property.NameSpan);
        }
    }

    /// <summary>
    /// Reports a missing required key at the end of the configuration snapshot.
    /// </summary>
    private static void ReportMissingRequiredKey(
        SourceSnapshot snapshot,
        IDiagnosticReporter diagnosticReporter,
        string key)
    {
        int end = snapshot.SourceLength;

        diagnosticReporter.GenerateErrorWithCustomMessage(
            ErrorType.TomlMissingRequiredKey,
            $"Required solution configuration key \"{key}\" is missing.",
            new SourceSpan(snapshot, end, end));
    }

    /// <summary>
    /// Reports a schema type mismatch at the offending TOML value.
    /// </summary>
    private static void ReportInvalidValueType(
        IDiagnosticReporter diagnosticReporter,
        string key,
        string expectedType,
        SourceSpan span)
        => diagnosticReporter.GenerateErrorWithCustomMessage(
            ErrorType.TomlInvalidValueType,
            $"Solution configuration key \"{key}\" must be a {expectedType}.",
            span);
}
