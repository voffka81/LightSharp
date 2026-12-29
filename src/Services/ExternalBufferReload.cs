using LightSharp.Models;

namespace LightSharp.Services;

public static class ExternalBufferReload
{
    public static bool TryApply(EditorDocument document, long expectedVersion, string diskText)
    {
        if (document.IsDirty || document.Version != expectedVersion || document.Text == diskText)
            return false;
        document.Text = diskText;
        document.MarkSaved();
        return true;
    }
}
