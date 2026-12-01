using Sushi.Core.Analysis;

namespace Sushi.Compiler.Configuration;

/// <summary>
/// Represents the result of binding a Sushi solution configuration.
/// </summary>
/// <param name="Solution">
/// The parsed solution definition, or null when the configuration schema is invalid.
/// </param>
public sealed record SolutionConfigurationBindResult(SolutionDefinition? Solution);
