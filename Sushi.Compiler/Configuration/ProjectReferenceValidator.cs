using Sushi.Core.Analysis;
using Sushi.Core.Diagnostics;

namespace Sushi.Compiler.Configuration;

/// <summary>
/// Validates project-reference rules that depend on the active compilation context.
/// </summary>
public static class ProjectReferenceValidator
{
    /// <summary>
    /// Rejects explicit project-reference declarations when a project is
    /// compiled without an active solution.
    /// </summary>
    /// <param name="project">
    /// The successfully bound project definition.
    /// </param>
    /// <param name="diagnosticReporter">
    /// Receives the context-specific configuration diagnostic.
    /// </param>
    public static void ValidateStandalone(ProjectDefinition project, IDiagnosticReporter diagnosticReporter)
    {
        ArgumentNullException.ThrowIfNull(project);
        ArgumentNullException.ThrowIfNull(diagnosticReporter);

        if (project.References is null)
        {
            return;
        }

        diagnosticReporter.GenerateErrorWithCustomMessage(
            ErrorType.TomlProjectReferencesRequireSolution,
            "Project references require an active .susln. Compile this project through a solution or remove references.projects.",
            project.References.Span);
    }
}
