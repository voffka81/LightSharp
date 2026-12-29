namespace LightSharp.Services;

/// <summary>Thread-safe event queue drained on demand; no polling or background MSBuild loads.</summary>
public sealed class WorkspaceChangeQueue
{
    private readonly object _gate = new();
    private readonly HashSet<string> _paths = new(OperatingSystem.IsWindows()
        ? StringComparer.OrdinalIgnoreCase : StringComparer.Ordinal);
    public const int MaxPendingPaths = 1024;
    private bool _reload;
    public bool Record(string path, bool structural = false)
    {
        var extension = Path.GetExtension(path);
        if (path.Split(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar)
            .Any(part => part.Equals("obj", StringComparison.OrdinalIgnoreCase) ||
                         part.Equals("bin", StringComparison.OrdinalIgnoreCase) ||
                         part.Equals(".git", StringComparison.OrdinalIgnoreCase))) return false;
        lock (_gate)
        {
            if (extension.Equals(".cs", StringComparison.OrdinalIgnoreCase))
            {
                if (structural || _reload)
                {
                    _reload = true;
                    _paths.Clear();
                }
                else
                {
                    _paths.Add(Path.GetFullPath(path));
                    if (_paths.Count > MaxPendingPaths)
                    {
                        _reload = true;
                        _paths.Clear();
                    }
                }
                return true;
            }
            else if (new[] { ".csproj", ".props", ".targets", ".sln", ".slnx" }
                .Contains(extension, StringComparer.OrdinalIgnoreCase) ||
                Path.GetFileName(path).Equals("global.json", StringComparison.OrdinalIgnoreCase))
            { _reload = true; _paths.Clear(); return true; }
            else if (structural && string.IsNullOrEmpty(extension)) { _reload = true; _paths.Clear(); return true; }
            return false;
        }
    }
    public void Invalidate() { lock (_gate) { _reload = true; _paths.Clear(); } }
    public (bool Reload, string[] Paths) Drain()
    {
        lock (_gate)
        {
            var result = (_reload, _paths.ToArray());
            _reload = false;
            _paths.Clear();
            return result;
        }
    }
}
