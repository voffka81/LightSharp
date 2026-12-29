using Microsoft.CodeAnalysis;

namespace LightSharp.Services;

public enum WorkspaceDocumentStatus { Available, Missing, Ambiguous, Stale, Failed, Partial }

public sealed record WorkspaceSnapshotIdentity(Guid SessionId, long Generation,
    long InvalidationVersion, bool IncludesEditorBuffers);

public sealed record WorkspaceProjectContext(Guid ProjectId, string Name, string? ProjectPath);

public sealed record WorkspaceLoadDiagnostic(string Severity, string Message);

public sealed record WorkspaceDocumentSnapshot(WorkspaceSnapshotIdentity Identity,
    WorkspaceDocumentStatus Status, Document? Document,
    IReadOnlyList<WorkspaceProjectContext> Contexts)
{
    public IReadOnlyList<WorkspaceLoadDiagnostic> LoadDiagnostics { get; init; } = [];
}
