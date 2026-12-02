namespace Sushi.Core.Diagnostics;

/// <summary>
/// Represents a type of error in Sushi.
/// </summary>
#pragma warning disable CA1008 // Enums should have zero value
public enum ErrorType
#pragma warning restore CA1008 // Enums should have zero value
{
    #region Core Errors
    InvalidUtf8 = 1,
    #endregion Core Errors

    #region Toml Errors
    TomlSyntaxError = 100,
    TomlMissingRequiredKey = 101,
    TomlInvalidValueType = 102,
    TomlEmptyProjectName = 103,
    TomlMissingBuildTargets = 104,
    TomlUnknownDefaultBuildTarget = 105,
    TomlEmptySolutionProjects = 106,
    TomlUnknownConfigurationKey = 107,
    TomlInvalidSolutionProjectPath = 108,
    TomlMissingSolutionProject = 109,
    TomlInvalidSolutionProjectLayout = 110,
    TomlNoResolvedSolutionProjects = 111,
    TomlInvalidProjectReference = 112,
    TomlMissingProjectReference = 113,
    TomlProjectReferenceOutsideSolution = 114,
    TomlProjectReferenceCycle = 115,
    TomlProjectReferencesRequireSolution = 116,
    #endregion Toml Errors

    #region Syntax Errors
    UnterminatedBlockComment = 201,
    ExpectedSyntax = 202,
    MissingLexicalSeparation = 203,
    RequiredSyntacticAdjacency = 204,
    #endregion Syntax Errors

    #region Semantic Errors
    MissingRootActivity = 300,
    DuplicateRootActivity = 301,
    MissingActivityEntry = 302,
    DuplicateActivityEntry = 303,
    UnsupportedMultipleActivityStopMethods = 304,
    InvalidRootEntryParameters = 305,
    InvalidRootEntryReturnType = 306,
    InvalidActivityStopReturnType = 307,
    UnsupportedRootLifecycleParameters = 308,
    MissingReturnPath = 309,
    UnsupportedExpression = 310,
    MissingPackageDeclaration = 311,
    DuplicatePackageDeclaration = 312,
    MissingNamespaceDeclaration = 313,
    DuplicateNamespaceDeclaration = 314,
    DuplicateParameter = 315,
    #endregion Semantic Errors
}
