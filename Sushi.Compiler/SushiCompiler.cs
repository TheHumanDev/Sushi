using System.Diagnostics.CodeAnalysis;
using Sushi.Compiler.Analysis;
using Sushi.Compiler.Backend.Native;
using Sushi.Compiler.Configuration;
using Sushi.Compiler.Diagnostics;
using Sushi.Compiler.Intermediate;
using Sushi.Compiler.Intermediate.Lowering;
using Sushi.Compiler.Parsing;
using Sushi.Compiler.Semantics;
using Sushi.Core;
using Sushi.Core.Analysis;
using Sushi.Core.Configuration;
using Sushi.Core.Diagnostics;
using Sushi.Core.Semantics;
using Sushi.Core.Source;

namespace Sushi.Compiler;

/// <inheritdoc cref="ISushiCompiler"/>
public sealed class SushiCompiler([NotNull] ISushiContext<ParsingContext> context, [NotNull] ExecutableBuilder executableBuilder, [NotNull] IProjectSourceLoader sourceLoader) : ISushiCompiler
{
    /// <inheritdoc />
    public async Task<CompilationResult> CompileJob([NotNull] string path, CancellationToken cancellationToken)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(path);

#pragma warning disable CA1031 // Do not catch general exception types
        try
        {
            cancellationToken.ThrowIfCancellationRequested();

            string projectPath = await sourceLoader.ResolveProjectPath(path, cancellationToken);

            string? projectDirectory = Path.GetDirectoryName(projectPath);

            if (string.IsNullOrWhiteSpace(projectDirectory))
            {
                IDiagnosticReporter diagnosticReporter = new DiagnosticReporter();
                diagnosticReporter.GenerateErrorWithCustomMessage(ErrorType.ExpectedSyntax, $"Project \"{path}\" has no containing directory.", new SourceSpan());
                return CompilationResult.FromFailure(diagnosticReporter.ReportDiagnostics());
            }

            return await this.CompileAsync(projectPath, cancellationToken);
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            throw;
        }
        catch (Exception exception)
        {
            IDiagnosticReporter diagnosticReporter = new DiagnosticReporter();
            diagnosticReporter.GenerateErrorWithCustomMessage(ErrorType.ExpectedSyntax, exception.Message, new SourceSpan());
            return CompilationResult.FromFailure(diagnosticReporter.ReportDiagnostics());
        }
#pragma warning restore CA1031 // Do not catch general exception types
    }

    /// <summary>
    /// Compiles a standalone project at the specified path.
    /// </summary>
    /// <param name="path">
    /// The resolved .susproj path.
    /// </param>
    /// <param name="cancellationToken">
    /// The token used to cancel compilation.
    /// </param>
    /// <returns>
    /// The compilation result and associated diagnostics.
    /// </returns>
    private async Task<CompilationResult> CompileAsync([NotNull] string path, CancellationToken cancellationToken)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(path);

        cancellationToken.ThrowIfCancellationRequested();

        IDiagnosticReporter diagnosticReporter = new DiagnosticReporter();

        SourceSnapshot projectSnapshot = await sourceLoader.LoadSnapshot(path, cancellationToken);

        ProjectAnalysisResult projectResult = (ProjectAnalysisResult)await new ProjectAnalyzer().Analyze(projectSnapshot, diagnosticReporter, cancellationToken);

        if (diagnosticReporter.HasErrors())
        {
            return CompilationResult.FromFailure(diagnosticReporter.ReportDiagnostics());
        }

        ProjectDefinition project = projectResult.Project ?? throw new InvalidOperationException("Project analysis succeeded without producing a project definition.");

        ProjectReferenceValidator.ValidateStandalone(project, diagnosticReporter);

        if (diagnosticReporter.HasErrors())
        {
            return CompilationResult.FromFailure(diagnosticReporter.ReportDiagnostics());
        }

        string projectDirectory = Path.GetDirectoryName(path) ?? throw new InvalidOperationException("Project path has no containing directory.");

        IReadOnlyList<string> sourcePaths = sourceLoader.DiscoverSourcePaths(projectDirectory, project, cancellationToken);

        if (sourcePaths.Count == 0)
        {
            throw new InvalidOperationException($"Project \"{project.Name}\" did not select any Sushi source files.");
        }

        List<SourceAnalysisResult> sources = [];

        foreach (string sourcePath in sourcePaths)
        {
            cancellationToken.ThrowIfCancellationRequested();

            SourceSnapshot snapshot = await sourceLoader.LoadSnapshot(sourcePath, cancellationToken);
            SourceAnalysisResult source = (SourceAnalysisResult)await new SourceAnalyzer(context).AnalyzeDeclarations(snapshot, diagnosticReporter, cancellationToken);

            sources.Add(source);
        }

        if (diagnosticReporter.HasErrors())
        {
            return CompilationResult.FromFailure(diagnosticReporter.ReportDiagnostics());
        }

        BoundActivity? root = RootActivityAnalyzer.SelectRoot(sources, projectSnapshot, diagnosticReporter, cancellationToken);

        if (diagnosticReporter.HasErrors() || root is null)
        {
            return CompilationResult.FromFailure(diagnosticReporter.ReportDiagnostics());
        }

        await context.SymbolRegistry.RegisterSymbols(sources, diagnosticReporter, cancellationToken);

        if (diagnosticReporter.HasErrors())
        {
            return CompilationResult.FromFailure(diagnosticReporter.ReportDiagnostics());
        }

        SourceAnalysisResult rootSource = sources.Single(source => ReferenceEquals(source.Snapshot, root.Declaration.Span.Snapshot));
        IReadOnlyList<PackageFunctionSymbol> rootCallables = await context.SymbolRegistry.SelectVisible(rootSource, cancellationToken);

        LoweredFunction? entry = BindAndLowerRootLifecycleMethod(
            root.Entry, "__sushi_root_entry", rootCallables, diagnosticReporter, cancellationToken);

        LoweredFunction? stop = root.Stop is null
            ? null
            : BindAndLowerRootLifecycleMethod(root.Stop, "__sushi_root_stop", rootCallables, diagnosticReporter, cancellationToken);

        List<LoweredFunction> packageFunctions = [];

        foreach (CallableSymbol item in await context.SymbolRegistry.SelectAll())
        {
            cancellationToken.ThrowIfCancellationRequested();

            IReadOnlyList<PackageFunctionSymbol> visible = await context.SymbolRegistry.SelectVisible(item.Source, cancellationToken);
            FunctionBindResult result = FunctionDeclarationBinder.Bind(item.Declaration, diagnosticReporter, visible, cancellationToken);

            if (result.Function is null)
            {
                continue;
            }

            if (!context.SymbolRegistry.BelongsToSameScope(item.Source, rootSource) || item.Callable.Function.Accessibility is Accessibility.Private or Accessibility.Protected)
            {
                continue;
            }

            BoundFunction function = result.Function;
            BoundFunction nativeFunction = new(function.Accessibility, item.Callable.Symbol, function.ReturnType, function.Parameters, function.Body);
            IRFunction structured = BoundFunctionIRConverter.Convert(nativeFunction, cancellationToken);

            packageFunctions.Add(IRFunctionLowerer.Lower(structured, cancellationToken));
        }

        if (diagnosticReporter.HasErrors() || entry is null || (root.Stop is not null && stop is null))
        {
            return CompilationResult.FromFailure(diagnosticReporter.ReportDiagnostics());
        }

        string outputPath = GetOutputPath(projectDirectory, project);

        // TODO: Eventually project configuration will determine what builder to use.
        CompiledArtifact artifact = await executableBuilder.BuildAsync(entry, stop, packageFunctions, outputPath, cancellationToken);

        return CompilationResult.FromSuccess(diagnosticReporter.ReportDiagnostics(), artifact);
    }

    /// <summary>
    /// Determines the output location for the selected standalone build target.
    /// </summary>
    private static string GetOutputPath(string projectDirectory, ProjectDefinition project)
    {
        string target = project.Build.DefaultTarget
            ?? throw new InvalidOperationException("The analyzed project does not have a default build target.");

        return Path.Combine(projectDirectory, "bin", target, project.Assembly);
    }

    /// <summary>
    /// Binds one supported root lifecycle body with the project-level callables
    /// visible in its source package and namespace.
    /// </summary>
    /// <param name="method">
    /// The validated lifecycle method declaration.
    /// </param>
    /// <param name="symbol">
    /// The compiler-owned native symbol.
    /// </param>
    /// <param name="callables">
    /// The visible package callable signatures.
    /// </param>
    /// <param name="diagnosticReporter">
    /// Receives static diagnostics.
    /// </param>
    /// <param name="cancellationToken">
    /// Cancels binding and lowering.
    /// </param>
    /// <returns>
    /// A lowered lifecycle method, or null on failure.
    /// </returns>
    private static LoweredFunction? BindAndLowerRootLifecycleMethod(
        BoundActivityMethod method,
        string symbol,
        IReadOnlyList<PackageFunctionSymbol> callables,
        IDiagnosticReporter diagnosticReporter,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(method);
        ArgumentNullException.ThrowIfNull(callables);
        ArgumentNullException.ThrowIfNull(diagnosticReporter);
        cancellationToken.ThrowIfCancellationRequested();

        if (method.Declaration.Parameters.Count != 0)
        {
            diagnosticReporter.GenerateError(ErrorType.UnsupportedRootLifecycleParameters, method.Declaration.OpenParenthesisToken.Span);
            return null;
        }

        BoundBlock? body = FunctionDeclarationBinder.BindBody(
            method.Declaration.Body,
            BoundType.Void,
            [],
            diagnosticReporter,
            cancellationToken,
            callables);

        if (body is null)
        {
            return null;
        }

        BoundFunction function = new(method.Accessibility, symbol, BoundType.Void, body);
        IRFunction structured = BoundFunctionIRConverter.Convert(function, cancellationToken);

        return IRFunctionLowerer.Lower(structured, cancellationToken);
    }
}
