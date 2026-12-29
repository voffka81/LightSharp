using Microsoft.Build.Locator;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.Completion;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;
using Microsoft.CodeAnalysis.Formatting;
using Microsoft.CodeAnalysis.FindSymbols;
using Microsoft.CodeAnalysis.MSBuild;
using Microsoft.CodeAnalysis.Text;
using System.Xml.Linq;

namespace LightSharp.Services;

public sealed class CSharpCompletionService : IDisposable
{
    private static readonly object RegistrationLock = new();
    private static bool _msBuildRegistered;

    private readonly SemaphoreSlim _workspaceLock = new(1, 1);
    private MSBuildWorkspace? _workspace;
    private readonly WorkspaceChangeQueue _changes = new();
    private readonly List<FileSystemWatcher> _watchers = [];
    public event Action? AnalysisInvalidated;
    private long _invalidationVersion;
    public long InvalidationVersion => Interlocked.Read(ref _invalidationVersion);

    private void NotifyInvalidation()
    {
        Interlocked.Increment(ref _invalidationVersion);
        AnalysisInvalidated?.Invoke();
    }

    public void InvalidateSession()
    {
        _changes.Invalidate();
        NotifyInvalidation();
    }

    private void RecordChange(string path, bool structural = false)
    {
        if (_changes.Record(path, structural)) NotifyInvalidation();
    }

    private void StopWatching()
    {
        foreach (var watcher in _watchers) watcher.Dispose();
        _watchers.Clear();
    }

    private void Watch(string directory)
    {
        if (_watchers.Any(w => PathComparer.Equals(w.Path, directory) || IsWithin(w.Path, directory))) return;
        var watcher = new FileSystemWatcher(directory)
        {
            IncludeSubdirectories = true,
            NotifyFilter = NotifyFilters.FileName | NotifyFilters.DirectoryName |
                NotifyFilters.LastWrite | NotifyFilters.Size
        };
        watcher.Changed += (_, e) => RecordChange(e.FullPath);
        watcher.Created += (_, e) => RecordChange(e.FullPath, true);
        watcher.Deleted += (_, e) => RecordChange(e.FullPath, true);
        watcher.Renamed += (_, e) => { RecordChange(e.OldFullPath, true); RecordChange(e.FullPath, true); };
        watcher.Error += (_, _) => InvalidateSession();
        _watchers.Add(watcher);
        watcher.EnableRaisingEvents = true;
    }
    private string? _projectPath;
    private Solution? _diskSolution;
    private Solution? _overlaySolution;
    private volatile bool _disposed;
    private HashSet<DocumentId> _overlaid = [];
    private long _generation;
    private static readonly StringComparer PathComparer = OperatingSystem.IsWindows()
        ? StringComparer.OrdinalIgnoreCase : StringComparer.Ordinal;
    public Func<IReadOnlyDictionary<string, string>>? CaptureBuffers { get; set; }
    public long Generation => Interlocked.Read(ref _generation);

    public async Task<IReadOnlyList<CSharpCompletionCandidate>> GetSuggestionsAsync(
        string projectPath,
        string filePath,
        string source,
        int position,
        char? triggerCharacter,
        CancellationToken cancellationToken)
    {
        var document = await GetDocumentAsync(projectPath, filePath, cancellationToken);
        if (document is null) return [];

        var currentDocument = await WithSourceAsync(document, source, cancellationToken);
        var completionService = CompletionService.GetService(currentDocument);
        if (completionService is null) return [];

        var trigger = triggerCharacter is char character
            ? CompletionTrigger.CreateInsertionTrigger(character)
            : CompletionTrigger.Invoke;
        var list = await completionService.GetCompletionsAsync(
            currentDocument,
            position,
            trigger,
            cancellationToken: cancellationToken);
        if (list is null) return [];

        return list.ItemsList
            .Take(120)
            .Select(item => new CSharpCompletionCandidate(
                item.DisplayText,
                item.FilterText,
                item.InlineDescription,
                currentDocument,
                completionService,
                item,
                source))
            .ToArray();
    }

    public async Task<IReadOnlyList<Diagnostic>> GetDiagnosticsAsync(
        string projectPath,
        string filePath,
        string source,
        CancellationToken cancellationToken)
    {
        var document = await GetDocumentAsync(projectPath, filePath, cancellationToken);
        if (document is null) return [];

        var currentDocument = await WithSourceAsync(document, source, cancellationToken);
        var semanticModel = await currentDocument.GetSemanticModelAsync(cancellationToken);
        return semanticModel is null
            ? []
            : semanticModel.GetDiagnostics(cancellationToken: cancellationToken);
    }

    public async Task<IReadOnlyList<(int Start, int Length, string Kind)>> GetSemanticHighlightsAsync(
        string projectPath,
        string filePath,
        string source,
        CancellationToken cancellationToken)
    {
        var document = await GetDocumentAsync(projectPath, filePath, cancellationToken);
        if (document is null) return [];
        var currentDocument = await WithSourceAsync(document, source, cancellationToken);
        var model = await currentDocument.GetSemanticModelAsync(cancellationToken);
        var root = await currentDocument.GetSyntaxRootAsync(cancellationToken);
        if (model is null || root is null) return [];

        var spans = new Dictionary<(int Start, int Length), string>();
        void Add(Microsoft.CodeAnalysis.Text.TextSpan span, ISymbol? symbol)
        {
            var color = symbol switch
            {
                INamespaceSymbol => "Namespace",
                INamedTypeSymbol or ITypeParameterSymbol => "Type",
                IMethodSymbol => "Method",
                IPropertySymbol or IEventSymbol => "Property",
                _ => null
            };
            if (color is not null && span.Length > 0)
                spans[(span.Start, span.Length)] = color;
        }

        foreach (var name in root.DescendantNodes().OfType<SimpleNameSyntax>())
        {
            var symbolInfo = model.GetSymbolInfo(name, cancellationToken);
            var symbol = symbolInfo.Symbol ?? symbolInfo.CandidateSymbols.FirstOrDefault();
            Add(name.Identifier.Span, symbol);
        }

        foreach (var declaration in root.DescendantNodes().OfType<BaseTypeDeclarationSyntax>())
            Add(declaration.Identifier.Span, model.GetDeclaredSymbol(declaration, cancellationToken));
        foreach (var declaration in root.DescendantNodes().OfType<DelegateDeclarationSyntax>())
            Add(declaration.Identifier.Span, model.GetDeclaredSymbol(declaration, cancellationToken));
        foreach (var declaration in root.DescendantNodes().OfType<MethodDeclarationSyntax>())
            Add(declaration.Identifier.Span, model.GetDeclaredSymbol(declaration, cancellationToken));
        foreach (var declaration in root.DescendantNodes().OfType<PropertyDeclarationSyntax>())
            Add(declaration.Identifier.Span, model.GetDeclaredSymbol(declaration, cancellationToken));

        return spans.Select(item => (item.Key.Start, item.Key.Length, item.Value)).ToArray();
    }

    public async Task<string> FormatAsync(
        string? projectPath,
        string filePath,
        string source,
        Microsoft.CodeAnalysis.Text.TextSpan? span,
        CancellationToken cancellationToken)
    {
        Document? document = null;
        if (projectPath is not null)
            document = await GetDocumentAsync(projectPath, filePath, cancellationToken);

        using var standaloneWorkspace = document is null ? new AdhocWorkspace() : null;
        if (document is null)
        {
            var project = standaloneWorkspace!.AddProject(Path.GetFileNameWithoutExtension(filePath), LanguageNames.CSharp);
            document = standaloneWorkspace.AddDocument(project.Id, Path.GetFileName(filePath), SourceText.From(source));
        }
        else
        {
            document = await WithSourceAsync(document, source, cancellationToken);
        }

        var formattedDocument = span is Microsoft.CodeAnalysis.Text.TextSpan selection
            ? await Formatter.FormatAsync(document, selection, cancellationToken: cancellationToken)
            : await Formatter.FormatAsync(document, cancellationToken: cancellationToken);
        return (await formattedDocument.GetTextAsync(cancellationToken)).ToString();
    }

    public async Task<string?> GetQuickInfoAsync(
        string projectPath,
        string filePath,
        string source,
        int offset,
        CancellationToken cancellationToken)
    {
        var document = await GetDocumentAsync(projectPath, filePath, cancellationToken);
        if (document is null) return null;
        var currentDocument = await WithSourceAsync(document, source, cancellationToken);
        var model = await currentDocument.GetSemanticModelAsync(cancellationToken);
        var root = await currentDocument.GetSyntaxRootAsync(cancellationToken);
        if (model is null || root is null || source.Length == 0) return null;

        var token = root.FindToken(Math.Clamp(offset, 0, source.Length - 1));
        var node = token.Parent;
        if (node is null) return null;
        var symbolInfo = model.GetSymbolInfo(node, cancellationToken);
        var symbol = symbolInfo.Symbol ?? symbolInfo.CandidateSymbols.FirstOrDefault()
                     ?? model.GetMemberGroup(node, cancellationToken).FirstOrDefault()
                     ?? model.GetDeclaredSymbol(node, cancellationToken);
        if (symbol is null) return null;

        var signature = symbol.ToDisplayString(SymbolDisplayFormat.MinimallyQualifiedFormat);
        if (symbol.ContainingType is not null)
            signature = $"{symbol.ContainingType.ToDisplayString(SymbolDisplayFormat.MinimallyQualifiedFormat)}.{signature}";

        var xml = symbol.GetDocumentationCommentXml(cancellationToken: cancellationToken);
        var summary = string.Empty;
        if (!string.IsNullOrWhiteSpace(xml))
        {
            try
            {
                summary = XDocument.Parse(xml).Descendants("summary").FirstOrDefault()?.Value;
                if (!string.IsNullOrWhiteSpace(summary))
                    summary = string.Join(" ", summary.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries));
            }
            catch (System.Xml.XmlException) { }
        }
        return string.IsNullOrWhiteSpace(summary) ? signature : $"{signature}{Environment.NewLine}{summary}";
    }

    public async Task<string?> GetExpectedTypeNameAsync(
        string projectPath,
        string filePath,
        string source,
        int offset,
        CancellationToken cancellationToken)
    {
        var document = await GetDocumentAsync(projectPath, filePath, cancellationToken);
        if (document is null || source.Length == 0) return null;
        var currentDocument = await WithSourceAsync(document, source, cancellationToken);
        var model = await currentDocument.GetSemanticModelAsync(cancellationToken);
        var root = await currentDocument.GetSyntaxRootAsync(cancellationToken);
        if (model is null || root is null) return null;

        var probe = Math.Clamp(offset > 0 ? offset - 1 : offset, 0, source.Length - 1);
        var assignment = root.FindToken(probe).Parent?.AncestorsAndSelf()
            .OfType<AssignmentExpressionSyntax>()
            .FirstOrDefault();
        return assignment is null ? null : model.GetTypeInfo(assignment.Left, cancellationToken).Type?.Name;
    }

    public async Task<IReadOnlyList<string>> GetMissingUsingSuggestionsAsync(
        string projectPath,
        string filePath,
        string source,
        int offset,
        CancellationToken cancellationToken)
    {
        var document = await GetDocumentAsync(projectPath, filePath, cancellationToken);
        if (document is null) return [];
        var currentDocument = await WithSourceAsync(document, source, cancellationToken);
        var model = await currentDocument.GetSemanticModelAsync(cancellationToken);
        var root = await currentDocument.GetSyntaxRootAsync(cancellationToken) as CompilationUnitSyntax;
        if (model is null || root is null || source.Length == 0) return [];

        var token = root.FindToken(Math.Clamp(offset, 0, source.Length - 1));
        if (token.Parent is null || !token.IsKind(SyntaxKind.IdentifierToken) ||
            model.GetSymbolInfo(token.Parent!, cancellationToken).Symbol is not null)
            return [];

        var existingUsings = root.Usings
            .Select(directive => directive.Name?.ToString())
            .Where(name => name is not null)
            .ToHashSet(StringComparer.Ordinal);
        return model.Compilation.GetSymbolsWithName(token.ValueText, SymbolFilter.Type, cancellationToken)
            .OfType<INamedTypeSymbol>()
            .Select(type => type.ContainingNamespace)
            .Where(@namespace => !@namespace.IsGlobalNamespace)
            .Select(@namespace => @namespace.ToDisplayString())
            .Where(name => !existingUsings.Contains(name))
            .Distinct(StringComparer.Ordinal)
            .OrderBy(name => name, StringComparer.Ordinal)
            .ToArray();
    }

    public async Task<string?> AddUsingAsync(
        string projectPath,
        string filePath,
        string source,
        string namespaceName,
        CancellationToken cancellationToken)
    {
        var document = await GetDocumentAsync(projectPath, filePath, cancellationToken);
        if (document is null) return null;
        var currentDocument = await WithSourceAsync(document, source, cancellationToken);
        var root = await currentDocument.GetSyntaxRootAsync(cancellationToken) as CompilationUnitSyntax;
        if (root is null || root.Usings.Any(directive => directive.Name?.ToString() == namespaceName)) return null;

        var newRoot = root.AddUsings(SyntaxFactory.UsingDirective(SyntaxFactory.ParseName(namespaceName)));
        var formattedDocument = await Formatter.FormatAsync(
            currentDocument.WithSyntaxRoot(newRoot), cancellationToken: cancellationToken);
        return (await formattedDocument.GetTextAsync(cancellationToken)).ToString();
    }

    public async Task<CodeDefinitionLocation?> FindDefinitionAsync(
        string projectPath, string filePath, string source, int offset,
        CancellationToken cancellationToken)
    {
        var document = await GetDocumentAsync(projectPath, filePath, cancellationToken);
        if (document is null) return null;
        return await CodeNavigationService.FindDefinitionAsync(
            await WithSourceAsync(document, source, cancellationToken), offset, cancellationToken);
    }

    public async Task<IReadOnlyList<CodeReferenceLocation>> FindReferencesAsync(
        string projectPath, string filePath, string source, int offset,
        CancellationToken cancellationToken)
    {
        var document = await GetDocumentAsync(projectPath, filePath, cancellationToken);
        if (document is null) return [];
        var current = await WithSourceAsync(document, source, cancellationToken);
        var root = await current.GetSyntaxRootAsync(cancellationToken);
        var model = await current.GetSemanticModelAsync(cancellationToken);
        if (root is null || model is null || root.FullSpan.IsEmpty) return [];
        var position = Math.Clamp(offset, 0, root.FullSpan.End - 1);
        var token = root.FindToken(position);
        if (!token.IsKind(SyntaxKind.IdentifierToken) && position > 0)
            token = root.FindToken(position - 1);
        if (!token.IsKind(SyntaxKind.IdentifierToken)) return [];
        var node = token.Parent;
        if (node is null) return [];
        var symbol = model.GetSymbolInfo(node, cancellationToken).Symbol
            ?? model.GetDeclaredSymbol(node, cancellationToken)
            ?? node.Ancestors().Select(parent => model.GetDeclaredSymbol(parent, cancellationToken))
                .FirstOrDefault(candidate => candidate is not null);
        if (symbol is null) return [];
        var references = await SymbolFinder.FindReferencesAsync(
            symbol, current.Project.Solution, cancellationToken: cancellationToken);
        var hits = new List<CodeReferenceLocation>();
        foreach (var reference in references)
        foreach (var location in reference.Locations)
        {
            cancellationToken.ThrowIfCancellationRequested();
            if (location.Document.FilePath is not { } path) continue;
            var line = location.Location.GetLineSpan().StartLinePosition;
            hits.Add(new CodeReferenceLocation(path, line.Line + 1, line.Character + 1,
                location.Location.SourceSpan.Length));
        }
        return hits.Distinct().OrderBy(hit => hit.FilePath, StringComparer.OrdinalIgnoreCase)
            .ThenBy(hit => hit.Line).ThenBy(hit => hit.Column).ToArray();
    }

    private void ReleaseWorkspace()
    {
        StopWatching();
        _diskSolution = null;
        _overlaySolution = null;
        _overlaid.Clear();
        _loadDiagnostics.Clear();
        Interlocked.Exchange(ref _loadDiagnosticCount, 0);
        _projectPath = null;
        _workspace?.Dispose();
        _workspace = null;
        _changes.Drain();
    }

    public async Task ReleaseWorkspaceAsync(CancellationToken cancellationToken = default)
    {
        await _workspaceLock.WaitAsync(cancellationToken);
        try
        {
            ObjectDisposedException.ThrowIf(_disposed, this);
            ReleaseWorkspace();
            Interlocked.Increment(ref _generation);
            NotifyInvalidation();
        }
        finally { _workspaceLock.Release(); }
    }

    public void Dispose()
    {
        _disposed = true;
        CaptureBuffers = null;
        AnalysisInvalidated = null;
        // A load may still own the gate. Release resources only after it finishes.
        if (_workspaceLock.Wait(0))
        {
            try { ReleaseWorkspace(); }
            finally { _workspaceLock.Release(); }
        }
    }

    public async Task RefreshAsync(CancellationToken cancellationToken = default)
    {
        await _workspaceLock.WaitAsync(cancellationToken);
        try { _projectPath = null; Interlocked.Increment(ref _generation); }
        finally { _workspaceLock.Release(); }
    }

    private async Task<Document?> GetDocumentAsync(
        string projectPath, string filePath, CancellationToken cancellationToken)
        => (await CaptureDocumentAsync(projectPath, filePath, true, cancellationToken)).Document;

    public async Task<WorkspaceDocumentSnapshot> CaptureDocumentAsync(
        string projectPath, string filePath, bool includeEditorBuffers,
        CancellationToken cancellationToken, string? contextProjectPath = null, Guid? contextProjectId = null)
    {
        var normalizedProjectPath = Path.GetFullPath(projectPath);
        var normalizedFilePath = Path.GetFullPath(filePath);
        var buffers = includeEditorBuffers ? CaptureBuffers?.Invoke() : null;
        var requestedInvalidation = InvalidationVersion;
        await _workspaceLock.WaitAsync(cancellationToken);
        try
        {
            ObjectDisposedException.ThrowIf(_disposed, this);
            var invalidation = InvalidationVersion;
            if (requestedInvalidation != invalidation)
                return new(new WorkspaceSnapshotIdentity(_sessionId, Generation, requestedInvalidation, includeEditorBuffers),
                    WorkspaceDocumentStatus.Stale, null, []);
            var changes = _changes.Drain();
            if (changes.Reload || !PathComparer.Equals(_projectPath, normalizedProjectPath))
            {
                ReleaseWorkspace();
                try
                {
                    RegisterMsBuild();
                    _workspace = MSBuildWorkspace.Create();
                    _workspace.RegisterWorkspaceFailedHandler(diagnostic =>
                        RecordLoadDiagnostic(diagnostic.Diagnostic.Kind.ToString(), diagnostic.Diagnostic.Message));
                    Watch(Path.GetDirectoryName(normalizedProjectPath)!);
                    var extension = Path.GetExtension(normalizedProjectPath);
                    _diskSolution = extension.Equals(".sln", StringComparison.OrdinalIgnoreCase) ||
                        extension.Equals(".slnx", StringComparison.OrdinalIgnoreCase)
                        ? await _workspace.OpenSolutionAsync(normalizedProjectPath, cancellationToken: CancellationToken.None)
                        : (await _workspace.OpenProjectAsync(normalizedProjectPath, cancellationToken: CancellationToken.None)).Solution;
                    foreach (var project in _diskSolution.Projects)
                    {
                        if (project.FilePath is { } projectFile) Watch(Path.GetDirectoryName(projectFile)!);
                        foreach (var document in project.Documents)
                            if (document.FilePath is { } documentFile &&
                                !_watchers.Any(w => IsWithin(w.Path, documentFile)))
                                Watch(Path.GetDirectoryName(documentFile)!);
                    }
                    _overlaySolution = _diskSolution;
                    _overlaid.Clear();
                    _projectPath = normalizedProjectPath;
                    Interlocked.Increment(ref _generation);
                }
                catch (Exception ex) when (ex is not OperationCanceledException)
                {
                    RecordLoadDiagnostic("Failure", ex.Message);
                    var diagnostics = _loadDiagnostics.ToArray();
                    ReleaseWorkspace();
                    return new(new WorkspaceSnapshotIdentity(_sessionId, Generation, invalidation, includeEditorBuffers),
                        WorkspaceDocumentStatus.Failed, null, []) { LoadDiagnostics = diagnostics };
                }
            }
            else if (changes.Paths.Length > 0)
            {
                try
                {
                    var diskUpdate = _diskSolution!;
                    var overlayUpdate = _overlaySolution!;
                    foreach (var path in changes.Paths)
                    {
                        var ids = diskUpdate.GetDocumentIdsWithFilePath(path);
                        if (ids.Length == 0) continue;
                        var text = SourceText.From(await File.ReadAllTextAsync(path, cancellationToken));
                        foreach (var id in ids)
                        {
                            diskUpdate = diskUpdate.WithDocumentText(id, text);
                            if (!_overlaid.Contains(id)) overlayUpdate = overlayUpdate.WithDocumentText(id, text);
                        }
                    }
                    _diskSolution = diskUpdate;
                    _overlaySolution = overlayUpdate;
                    Interlocked.Increment(ref _generation);
                }
                catch
                {
                    _changes.Invalidate();
                    throw;
                }
            }
            cancellationToken.ThrowIfCancellationRequested();
            ObjectDisposedException.ThrowIf(_disposed, this);
            if (!includeEditorBuffers)
                return CreateSnapshot(_diskSolution!, normalizedFilePath, contextProjectPath, contextProjectId, false, invalidation);
            var next = _overlaySolution!;
            var disk = _diskSolution!;
            var activeOverlays = new HashSet<DocumentId>();
            if (buffers is not null)
            {
                foreach (var (path, buffer) in buffers)
                {
                    cancellationToken.ThrowIfCancellationRequested();
                    foreach (var id in disk.GetDocumentIdsWithFilePath(path))
                    {
                        activeOverlays.Add(id);
                        var current = next.GetDocument(id)!;
                        var currentText = await current.GetTextAsync(cancellationToken);
                        if (TextMatches(currentText, buffer))
                            continue;
                        next = next.WithDocumentText(id, SourceText.From(buffer));
                    }
                }
            }
            foreach (var id in _overlaid)
            {
                if (activeOverlays.Contains(id)) continue;
                var original = disk.GetDocument(id);
                if (original is null) continue;
                var desired = await original.GetTextAsync(cancellationToken);
                var current = await next.GetDocument(id)!.GetTextAsync(cancellationToken);
                if (!current.ContentEquals(desired))
                    next = next.WithDocumentText(id, desired);
            }
            _overlaid = activeOverlays;
            if (!ReferenceEquals(next, _overlaySolution))
            {
                _overlaySolution = next;
                Interlocked.Increment(ref _generation);
            }
            return CreateSnapshot(next, normalizedFilePath, contextProjectPath, contextProjectId, true, invalidation);
        }
        finally
        {
            if (_disposed) { ReleaseWorkspace(); }
            _workspaceLock.Release();
        }
    }

    private WorkspaceDocumentSnapshot CreateSnapshot(Solution solution, string filePath,
        string? contextProjectPath, Guid? contextProjectId, bool overlay, long invalidation)
    {
        var matches = solution.GetDocumentIdsWithFilePath(filePath)
            .Select(id => solution.GetDocument(id)!)
            .Where(document => contextProjectId is null || document.Project.Id.Id == contextProjectId)
            .Where(document => contextProjectPath is null || (document.Project.FilePath is { } p &&
                PathComparer.Equals(Path.GetFullPath(p), Path.GetFullPath(contextProjectPath))))
            .ToArray();
        var diagnostics = _loadDiagnostics.ToArray();
        var status = invalidation != InvalidationVersion ? WorkspaceDocumentStatus.Stale :
            diagnostics.Any(d => d.Severity == "Failure") ? WorkspaceDocumentStatus.Partial :
            matches.Length == 0 ? WorkspaceDocumentStatus.Missing :
            matches.Length > 1 ? WorkspaceDocumentStatus.Ambiguous : WorkspaceDocumentStatus.Available;
        return new(new WorkspaceSnapshotIdentity(_sessionId, Generation, invalidation, overlay),
            status, (status == WorkspaceDocumentStatus.Available || status == WorkspaceDocumentStatus.Partial) && matches.Length == 1 ? matches[0] : null,
            matches.Select(d => new WorkspaceProjectContext(d.Project.Id.Id, d.Project.Name,
                d.Project.FilePath)).ToArray()) { LoadDiagnostics = diagnostics };
    }

    private readonly System.Collections.Concurrent.ConcurrentQueue<WorkspaceLoadDiagnostic> _loadDiagnostics = new();
    private int _loadDiagnosticCount;

    private void RecordLoadDiagnostic(string severity, string message)
    {
        if (Interlocked.Increment(ref _loadDiagnosticCount) <= 64)
            _loadDiagnostics.Enqueue(new(severity, message.Length > 2048 ? message[..2048] : message));
    }

    internal static async Task<Document> WithSourceAsync(Document document, string source, CancellationToken cancellationToken)
    {
        var text = await document.GetTextAsync(cancellationToken);
        return TextMatches(text, source) ? document : document.WithText(SourceText.From(source));
    }

    private static bool TextMatches(SourceText text, string buffer)
    {
        if (text.Length != buffer.Length) return false;
        for (var i = 0; i < buffer.Length; i++)
            if (text[i] != buffer[i]) return false;
        return true;
    }

    private readonly Guid _sessionId = Guid.NewGuid();

    private static bool IsWithin(string directory, string path)
    {
        var relative = Path.GetRelativePath(directory, path);
        return !Path.IsPathRooted(relative) && relative != ".." &&
            !relative.StartsWith(".." + Path.DirectorySeparatorChar, StringComparison.Ordinal);
    }

    private static void RegisterMsBuild()
    {
        if (_msBuildRegistered) return;
        lock (RegistrationLock)
        {
            if (_msBuildRegistered) return;
            if (!MSBuildLocator.IsRegistered) MSBuildLocator.RegisterDefaults();
            _msBuildRegistered = true;
        }
    }
}

public sealed record CSharpCompletionCandidate(
    string DisplayText,
    string FilterText,
    string? Description,
    Document Document,
    CompletionService CompletionService,
    CompletionItem Item,
    string SourceSnapshot);
