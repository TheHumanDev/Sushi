using System.Collections.ObjectModel;
using Sushi.Core.Diagnostics;
using Sushi.Core.Source;

namespace Sushi.Compiler.Diagnostics;

/// <inheritdoc />
public sealed class DiagnosticReporter : IDiagnosticReporter
{
    private readonly List<SushiDiagnostic> diagnostics = [];

    private static readonly Dictionary<ErrorType, string> errorMessages = new()
    {
        [ErrorType.InvalidUtf8] = "Malformed UTF-8 source sequence.",
        [ErrorType.UnterminatedBlockComment] = "Unterminated block comment.",
        [ErrorType.TomlSyntaxError] = "Syntax error in Toml source.",
        [ErrorType.TomlMissingRequiredKey] = "Required configuration key is missing.",
        [ErrorType.TomlInvalidValueType] = "Configuration key has an invalid value type.",
        [ErrorType.TomlEmptyProjectName] = "Required project name is empty.",
        [ErrorType.TomlMissingBuildTargets] = "Project configuration must define at least one build target.",
        [ErrorType.TomlUnknownDefaultBuildTarget] = "Default build target is not declared in \"build.targets\".",
        [ErrorType.TomlEmptySolutionProjects] = "A Sushi solution must declare at least one project membership path.",
        [ErrorType.TomlUnknownConfigurationKey] = "Configuration contains an unrecognized key.",
        [ErrorType.TomlInvalidSolutionProjectPath] = "Solution project membership contains an invalid path or glob.",
        [ErrorType.TomlMissingSolutionProject] = "A declared solution project does not exist.",
        [ErrorType.TomlInvalidSolutionProjectLayout] = "Solution project membership violates the required directory layout.",
        [ErrorType.TomlNoResolvedSolutionProjects] = "A Sushi solution must resolve at least one project.",
        [ErrorType.TomlInvalidProjectReference] = "A project reference contains an invalid path.",
        [ErrorType.TomlMissingProjectReference] = "A referenced project does not exist.",
        [ErrorType.TomlProjectReferenceOutsideSolution] = "A referenced project is not included in the active solution.",
        [ErrorType.TomlProjectReferenceCycle] = "The project-reference graph contains a dependency cycle.",
        [ErrorType.TomlProjectReferencesRequireSolution] = "Project references cannot be used without an active solution.",
        [ErrorType.ExpectedSyntax] = "Syntax expected.",
        [ErrorType.MissingLexicalSeparation] = "Separation is required between adjacent lexical elements.",
        [ErrorType.RequiredSyntacticAdjacency] = "Syntactic adjacency is required for certain lexical elements.",
        [ErrorType.MissingRootActivity] = "An executable Sushi project must declare exactly one root activity in its own assembly.",
        [ErrorType.DuplicateRootActivity] = "An executable Sushi project cannot declare multiple root activities.",
        [ErrorType.MissingActivityEntry] = "Every concrete activity must declare exactly one entry method.",
        [ErrorType.DuplicateActivityEntry] = "An activity cannot declare multiple entry methods.",
        [ErrorType.UnsupportedMultipleActivityStopMethods] = "The current compiler subset supports at most one stop method per activity.",
        [ErrorType.InvalidRootEntryParameters] = "A root activity entry method must be parameterless.",
        [ErrorType.InvalidRootEntryReturnType] = "A root activity entry method must return void.",
        [ErrorType.InvalidActivityStopReturnType] = "An activity stop method must return void.",
        [ErrorType.UnsupportedRootLifecycleParameters] = "The current native bootstrap requires parameterless root lifecycle methods.",
        [ErrorType.MissingReturnPath] = "A reachable path through a value-returning function can complete without returning a value.",
        [ErrorType.UnsupportedExpression] = "The executable does not yet support this expression form.",
        [ErrorType.MissingPackageDeclaration] = "A Sushi source file must declare exactly one package.",
        [ErrorType.DuplicatePackageDeclaration] = "A Sushi source file may declare only one package.",
        [ErrorType.MissingNamespaceDeclaration] = "A Sushi source file must declare exactly one namespace.",
        [ErrorType.DuplicateNamespaceDeclaration] = "A Sushi source file may declare only one namespace.",
        [ErrorType.DuplicateParameter] = "A function cannot declare multiple parameters with the same semantic name.",
    };

    private static readonly Dictionary<WarningType, string> warningMessages = new()
    {
        [WarningType.TomlSyntaxWarning] = "Syntax warning in Toml source.",
        [WarningType.PlaceholderParameterName] = "Parameter name appears to be a placeholder. Consider a more descriptive identifier.",
        [WarningType.TomlUnmatchedSolutionProjectGlob] = "A solution project membership glob matched no projects.",
        [WarningType.TomlRedundantSolutionProject] = "A project was included more than once in the solution."
    };

    /// <inheritdoc />
    public bool HasErrors() => this.diagnostics.Any(diagnostic => diagnostic.Severity == DiagnosticSeverity.Error);

    /// <inheritdoc />
    public bool HasWarnings() => this.diagnostics.Any(diagnostic => diagnostic.Severity == DiagnosticSeverity.Warning);

    /// <inheritdoc />
    public bool HasDiagnostics() => this.diagnostics.Count != 0;

    /// <inheritdoc />
    public IReadOnlyList<SushiDiagnostic> ReportDiagnostics() => new ReadOnlyCollection<SushiDiagnostic>([.. this.diagnostics]);

    /// <inheritdoc />
    public void GenerateError(ErrorType type, SourceSpan sourceSpan)
    {
        if (!errorMessages.TryGetValue(type, out string? message))
        {
            throw new InvalidOperationException($"ErrorType \"{Enum.GetName(type)}\" does not have an associated error message.");
        }

        this.GenerateErrorWithCustomMessage(type, message, sourceSpan);
    }

    /// <inheritdoc />
    public void GenerateErrorWithCustomMessage(ErrorType type, string message, SourceSpan sourceSpan)
    {
        if (!Enum.IsDefined(type))
        {
            throw new ArgumentException($"Type value {(int)type} is invalid for enum ErrorType.");
        }

        this.diagnostics.Add(new SushiDiagnostic((int)type, message, DiagnosticSeverity.Error, sourceSpan));
    }

    /// <inheritdoc />
    public void GenerateWarning(WarningType type, SourceSpan sourceSpan)
    {
        if (!warningMessages.TryGetValue(type, out string? message))
        {
            throw new InvalidOperationException($"WarningType \"{Enum.GetName(type)}\" does not have an associated warning message.");
        }

        this.GenerateWarningWithCustomMessage(type, message, sourceSpan);
    }

    /// <inheritdoc />
    public void GenerateWarningWithCustomMessage(WarningType type, string message, SourceSpan sourceSpan)
    {
        if (!Enum.IsDefined(type))
        {
            throw new ArgumentException($"Type value {(int)type} is invalid for enum WarningType.");
        }

        this.diagnostics.Add(new SushiDiagnostic((int)type, message, DiagnosticSeverity.Warning, sourceSpan));
    }

    /// <inheritdoc />
    public void CommitReporter(IDiagnosticReporter diagnosticReporter)
    {
        ArgumentNullException.ThrowIfNull(diagnosticReporter);

        foreach (SushiDiagnostic diagnostic in diagnosticReporter.ReportDiagnostics())
        {
            this.diagnostics.Add(diagnostic);
        }
    }
}
