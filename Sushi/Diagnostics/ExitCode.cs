namespace Sushi.Diagnostics;

/// <summary>
/// Represents a specific reason why the program has exited.
/// </summary>
internal enum ExitCode
{
    /// <summary>
    /// Successful program termination.
    /// </summary>
    Success,

    /// <summary>
    /// An exception was not handled.
    /// </summary>
    UnhandledException,

    /// <summary>
    /// A command line parameter was invalid.
    /// </summary>
    InvalidParameterSyntax,

    /// <summary>
    /// The path for the project or solution file or containing folder was invalid.
    /// </summary>
    InvalidPath,

    /// <summary>
    /// The compilation job failed with unrecoverable errors.
    /// </summary>
    CompilationFailed
}
