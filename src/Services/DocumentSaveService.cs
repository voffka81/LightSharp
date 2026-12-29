using LightSharp.Models;

namespace LightSharp.Services;

public enum DocumentSaveChoice { Cancel, Reload, Overwrite }
public enum DocumentSaveResult { NotSaved, Saved, Reloaded }

/// <summary>Coordinates saves on the editor thread; never marks newer edits as persisted.</summary>
public sealed class DocumentSaveService
{
    private readonly Func<string, Task<string>> _read;
    private readonly Func<string, string, string, Task> _write;
    private readonly HashSet<string> _saving = new(OperatingSystem.IsWindows()
        ? StringComparer.OrdinalIgnoreCase : StringComparer.Ordinal);

    public DocumentSaveService(Func<string, Task<string>>? read = null,
        Func<string, string, string, Task>? write = null)
    {
        _read = read ?? (path => File.ReadAllTextAsync(path));
        _write = write ?? ((path, text, expected) =>
            AtomicDocumentWriter.WriteAsync(path, text, expectedDiskText: expected));
    }

    public async Task<DocumentSaveResult> SaveAsync(EditorDocument document,
        Func<Task<DocumentSaveChoice>> resolveConflict)
    {
        var path = Path.GetFullPath(document.FullPath);
        if (!_saving.Add(path)) return DocumentSaveResult.NotSaved;
        try
        {
            var text = document.Text;
            var version = document.Version;
            var expected = document.SavedText;
            // Missing/renamed files fail closed: never recreate an old path silently.
            var disk = await _read(path);
            if (disk != expected)
            {
                var choice = await resolveConflict();
                if (choice == DocumentSaveChoice.Cancel) return DocumentSaveResult.NotSaved;
                if (await _read(path) != disk || document.Version != version)
                    return DocumentSaveResult.NotSaved;
                if (choice == DocumentSaveChoice.Reload)
                {
                    document.Text = disk;
                    document.MarkSaved();
                    return DocumentSaveResult.Reloaded;
                }
                if (choice != DocumentSaveChoice.Overwrite) return DocumentSaveResult.NotSaved;
            }
            await _write(path, text, disk);
            document.MarkSaved(text, version);
            return document.IsDirty ? DocumentSaveResult.NotSaved : DocumentSaveResult.Saved;
        }
        finally { _saving.Remove(path); }
    }
}
