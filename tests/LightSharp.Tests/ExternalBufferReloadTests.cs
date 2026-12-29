using LightSharp.Models;
using LightSharp.Services;
using Xunit;

namespace LightSharp.Tests;

public sealed class ExternalBufferReloadTests
{
    [Fact]
    public void CleanBufferReloadsAndUpdatesSavedBaseline()
    {
        var document = new EditorDocument("Sample.cs", "old");
        Assert.True(ExternalBufferReload.TryApply(document, document.Version, "external"));
        Assert.Equal("external", document.Text);
        Assert.Equal("external", document.SavedText);
        Assert.False(document.IsDirty);
    }

    [Fact]
    public void DirtyBufferIsNeverReplaced()
    {
        var document = new EditorDocument("Sample.cs", "old");
        document.Text = "draft";
        Assert.False(ExternalBufferReload.TryApply(document, document.Version, "external"));
        Assert.Equal("draft", document.Text);
        Assert.Equal("old", document.SavedText);
        Assert.True(document.IsDirty);
    }

    [Fact]
    public void NewerVersionRejectsDelayedReadEvenIfSaved()
    {
        var document = new EditorDocument("Sample.cs", "old");
        var version = document.Version;
        document.Text = "new";
        document.MarkSaved();
        Assert.False(ExternalBufferReload.TryApply(document, version, "external"));
        Assert.Equal("new", document.Text);
    }
}
