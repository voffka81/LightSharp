using LightSharp.Models;
using LightSharp.Services;
using Xunit;

namespace LightSharp.Tests;

public sealed class DocumentSaveServiceTests
{
    [Fact]
    public async Task NewerEditDuringWriteRemainsDirty()
    {
        var document = new EditorDocument("file.cs", "original") { Text = "first" };
        var started = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var finish = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        string? persisted = null;
        var service = new DocumentSaveService(_ => Task.FromResult("original"), async (_, text, _) =>
        {
            started.SetResult();
            await finish.Task;
            persisted = text;
        });
        var saving = service.SaveAsync(document, () => Task.FromResult(DocumentSaveChoice.Cancel));
        await started.Task;
        document.Text = "second";
        finish.SetResult();
        Assert.Equal(DocumentSaveResult.NotSaved, await saving);
        Assert.Equal("first", persisted);
        Assert.Equal("first", document.SavedText);
        Assert.Equal("second", document.Text);
        Assert.True(document.IsDirty);
    }

    [Theory]
    [InlineData(DocumentSaveChoice.Overwrite)]
    [InlineData(DocumentSaveChoice.Reload)]
    public async Task ChangedDiskDuringDialogPreservesBothVersions(DocumentSaveChoice choice)
    {
        var document = new EditorDocument("file.cs", "original") { Text = "draft" };
        var disk = "external";
        var service = new DocumentSaveService(_ => Task.FromResult(disk), (_, _, _) =>
            throw new InvalidOperationException("Must not write"));
        var result = await service.SaveAsync(document, () =>
        {
            disk = "new external";
            return Task.FromResult(choice);
        });
        Assert.Equal(DocumentSaveResult.NotSaved, result);
        Assert.Equal("new external", disk);
        Assert.Equal("draft", document.Text);
        Assert.True(document.IsDirty);
    }

    [Fact]
    public async Task CancelPreservesDraft()
    {
        var document = new EditorDocument("file.cs", "original") { Text = "draft" };
        var service = new DocumentSaveService(_ => Task.FromResult("external"), (_, _, _) =>
            throw new InvalidOperationException("Must not write"));
        Assert.Equal(DocumentSaveResult.NotSaved, await service.SaveAsync(document,
            () => Task.FromResult(DocumentSaveChoice.Cancel)));
        Assert.True(document.IsDirty);
        Assert.Equal("original", document.SavedText);
    }

    [Fact]
    public async Task FailedWritePreservesDraft()
    {
        var document = new EditorDocument("file.cs", "original") { Text = "draft" };
        var service = new DocumentSaveService(_ => Task.FromResult("original"), (_, _, _) =>
            Task.FromException(new IOException("write failed")));
        await Assert.ThrowsAsync<IOException>(() => service.SaveAsync(document,
            () => Task.FromResult(DocumentSaveChoice.Cancel)));
        Assert.True(document.IsDirty);
        Assert.Equal("original", document.SavedText);
    }

    [Fact]
    public async Task DeletedFileIsNotRecreated()
    {
        var path = Path.Combine(Path.GetTempPath(), Guid.NewGuid() + ".cs");
        var document = new EditorDocument(path, "original") { Text = "draft" };
        await Assert.ThrowsAsync<FileNotFoundException>(() => new DocumentSaveService().SaveAsync(document,
            () => Task.FromResult(DocumentSaveChoice.Overwrite)));
        Assert.False(File.Exists(path));
        Assert.True(document.IsDirty);
    }

    [Fact]
    public async Task AtomicWriterRejectsChangedDisk()
    {
        var path = Path.GetTempFileName();
        try
        {
            await File.WriteAllTextAsync(path, "external");
            await Assert.ThrowsAsync<IOException>(() =>
                AtomicDocumentWriter.WriteAsync(path, "draft", expectedDiskText: "original"));
            Assert.Equal("external", await File.ReadAllTextAsync(path));
        }
        finally { File.Delete(path); }
    }
}
