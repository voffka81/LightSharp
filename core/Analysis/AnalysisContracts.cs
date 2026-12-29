using LightSharp.Services;

namespace LightSharp.Core.Analysis;

/// <summary>Caller-supplied identity; coherent workspace snapshots are implemented in #57.</summary>
public sealed record ProjectContext(string ProjectPath, string SnapshotId);

public sealed record AnalysisDiagnostic(string Id, string Severity, string Message,
    string? FilePath, int? Line, int? Column);

public enum AnalysisStatus { Success, NotFound, Failed, Partial, Ambiguous, Stale }

public sealed record AnalysisResult<T>(string SnapshotId, AnalysisStatus Status,
    T? Value, string? Error = null)
{
    public WorkspaceSnapshotIdentity? WorkspaceIdentity { get; init; }
    public IReadOnlyList<WorkspaceLoadDiagnostic> LoadDiagnostics { get; init; } = [];
}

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
            var snapshot = await service.CaptureDocumentAsync(context.ProjectPath, filePath, true, cancellationToken);
            var status = snapshot.Status switch
            {
                WorkspaceDocumentStatus.Available => AnalysisStatus.Success,
                WorkspaceDocumentStatus.Missing => AnalysisStatus.NotFound,
                WorkspaceDocumentStatus.Ambiguous => AnalysisStatus.Ambiguous,
                WorkspaceDocumentStatus.Partial => AnalysisStatus.Partial,
                WorkspaceDocumentStatus.Stale => AnalysisStatus.Stale,
                _ => AnalysisStatus.Failed
            };
            CodeDefinitionLocation? result = null;
            if (snapshot.Document is { } document)
                result = await CodeNavigationService.FindDefinitionAsync(
                    await CSharpCompletionService.WithSourceAsync(document, source, cancellationToken), offset, cancellationToken);
            cancellationToken.ThrowIfCancellationRequested();
            if (snapshot.Identity.InvalidationVersion != service.InvalidationVersion ||
                snapshot.Identity.Generation != service.Generation)
            {
                status = AnalysisStatus.Stale;
                result = null;
            }
            else if (status == AnalysisStatus.Success && result is null)
                status = AnalysisStatus.NotFound;
            return new(context.SnapshotId, status, result)
            {
                WorkspaceIdentity = snapshot.Identity,
                LoadDiagnostics = snapshot.LoadDiagnostics
            };
        }
        catch (OperationCanceledException) { throw; }
        catch (Exception ex)
        {
            return new(context.SnapshotId, AnalysisStatus.Failed, null, ex.Message);
        }
    }
}
