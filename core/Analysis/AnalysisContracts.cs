namespace LightSharp.Core.Analysis;

/// <summary>Caller-supplied identity; coherent workspace snapshots are implemented in #57.</summary>
public sealed record ProjectContext(string ProjectPath, string SnapshotId);

public sealed record AnalysisDiagnostic(string Id, string Severity, string Message,
    string? FilePath, int? Line, int? Column);

public enum AnalysisStatus { Success, NotFound, Failed }

public sealed record AnalysisResult<T>(string SnapshotId, AnalysisStatus Status,
    T? Value, string? Error = null);

public interface ISymbolNavigation
{
    Task<AnalysisResult<LightSharp.Services.CodeDefinitionLocation>> FindDefinitionAsync(
        ProjectContext context, string filePath, string source, int offset,
        CancellationToken cancellationToken);
}

/// <summary>Transport-neutral adapter over the existing Roslyn implementation.</summary>
public sealed class SymbolNavigation(LightSharp.Services.CSharpCompletionService service) : ISymbolNavigation
{
    public async Task<AnalysisResult<LightSharp.Services.CodeDefinitionLocation>> FindDefinitionAsync(
        ProjectContext context, string filePath, string source, int offset,
        CancellationToken cancellationToken)
    {
        try
        {
            cancellationToken.ThrowIfCancellationRequested();
            var result = await service.FindDefinitionAsync(context.ProjectPath, filePath, source, offset, cancellationToken);
            cancellationToken.ThrowIfCancellationRequested();
            return new(context.SnapshotId, result is null ? AnalysisStatus.NotFound : AnalysisStatus.Success, result);
        }
        catch (OperationCanceledException) { throw; }
        catch (Exception ex)
        {
            return new(context.SnapshotId, AnalysisStatus.Failed, null, ex.Message);
        }
    }
}
