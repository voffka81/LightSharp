using System.ComponentModel;
using System.Runtime.CompilerServices;

namespace LightSharp.Models;

public sealed class EditorDocument : INotifyPropertyChanged
{
    private string _text;
    private string _savedText;
    private bool _isDirty;
    private bool _isActive;
    public long Version { get; private set; }

    public EditorDocument(string fullPath, string text)
    {
        FullPath = fullPath;
        _text = text;
        _savedText = text;
    }

    public event PropertyChangedEventHandler? PropertyChanged;

    public string FullPath { get; }
    public string Name => Path.GetFileName(FullPath);
    public string TabTitle => IsDirty ? $"{Name} *" : Name;

    public string Text
    {
        get => _text;
        set
        {
            if (_text == value) return;
            _text = value;
            Version++;
            OnPropertyChanged();
            IsDirty = true;
        }
    }

    public bool IsDirty
    {
        get => _isDirty;
        private set
        {
            if (_isDirty == value) return;
            _isDirty = value;
            OnPropertyChanged();
            OnPropertyChanged(nameof(TabTitle));
        }
    }

    public bool IsActive
    {
        get => _isActive;
        set
        {
            if (_isActive == value) return;
            _isActive = value;
            OnPropertyChanged();
        }
    }

    public string SavedText => _savedText;

    public void MarkSaved()
    {
        MarkSaved(_text, Version);
    }

    public void MarkSaved(string persistedText, long persistedVersion)
    {
        _savedText = persistedText;
        IsDirty = Version != persistedVersion || _text != persistedText;
    }

    private void OnPropertyChanged([CallerMemberName] string? propertyName = null) =>
        PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(propertyName));
}
