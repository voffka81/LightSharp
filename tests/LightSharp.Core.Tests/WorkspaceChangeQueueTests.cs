using LightSharp.Services;
using Xunit;

namespace LightSharp.Core.Tests;

public sealed class WorkspaceChangeQueueTests
{
    [Fact]
    public void RepeatedChangesCoalesceAndDrain()
    {
        var queue = new WorkspaceChangeQueue();
        var path = Path.Combine(Path.GetTempPath(), "Sample.cs");
        queue.Record(path);
        queue.Record(path);
        queue.Record(Path.Combine(Path.GetTempPath(), "obj", "Generated.cs"));
        var batch = queue.Drain();
        Assert.False(batch.Reload);
        Assert.Equal(path, Assert.Single(batch.Paths));
        Assert.Empty(queue.Drain().Paths);
    }

    [Theory]
    [InlineData("Sample.csproj")]
    [InlineData("Directory.Build.props")]
    [InlineData("Sample.slnx")]
    public void ProjectChangesRequireReload(string name)
    {
        var queue = new WorkspaceChangeQueue();
        queue.Record(Path.Combine(Path.GetTempPath(), name));
        Assert.True(queue.Drain().Reload);
        Assert.False(queue.Drain().Reload);
    }

    [Fact]
    public void StructuralChangesAndOverflowRequireReload()
    {
        var queue = new WorkspaceChangeQueue();
        queue.Record(Path.Combine(Path.GetTempPath(), "New.cs"), true);
        Assert.True(queue.Drain().Reload);
        queue.Invalidate();
        Assert.True(queue.Drain().Reload);
    }
    [Fact]
    public void LargeBurstFallsBackToBoundedReload()
    {
        var queue = new WorkspaceChangeQueue();
        for (var i = 0; i <= WorkspaceChangeQueue.MaxPendingPaths + 10; i++)
            queue.Record(Path.Combine(Path.GetTempPath(), $"File{i}.cs"));
        var batch = queue.Drain();
        Assert.True(batch.Reload);
        Assert.Empty(batch.Paths);
        queue.Record(Path.Combine(Path.GetTempPath(), "After.cs"));
        Assert.Single(queue.Drain().Paths);
    }
}
