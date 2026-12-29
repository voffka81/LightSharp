using LightSharp.Services;
using Xunit;

namespace LightSharp.Core.Tests;

public sealed class AnalysisInvalidationTests
{
    [Fact]
    public void SessionInvalidationAdvancesVersionAndNotifies()
    {
        using var service = new CSharpCompletionService();
        var notifications = 0;
        service.AnalysisInvalidated += () => notifications++;
        var before = service.InvalidationVersion;
        service.InvalidateSession();
        Assert.Equal(before + 1, service.InvalidationVersion);
        Assert.Equal(1, notifications);
    }

    [Fact]
    public void OnlyRelevantEventsInvalidate()
    {
        var queue = new WorkspaceChangeQueue();
        var root = Path.GetTempPath();
        Assert.False(queue.Record(Path.Combine(root, "obj", "Generated.cs")));
        Assert.False(queue.Record(Path.Combine(root, "notes.txt")));
        Assert.True(queue.Record(Path.Combine(root, "Source.cs")));
        Assert.True(queue.Record(Path.Combine(root, "Directory.Build.props")));
    }
}
