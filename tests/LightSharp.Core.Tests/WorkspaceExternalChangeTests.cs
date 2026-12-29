using LightSharp.Services;
using Xunit;

namespace LightSharp.Core.Tests;

public sealed class WorkspaceExternalChangeTests
{
    [Fact]
    public async Task ExternalEditUpdatesDiskWithoutReplacingDraft()
    {
        var root = Path.Combine(Path.GetTempPath(), "LightSharpExternal-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(root);
        try
        {
            var project = Path.Combine(root, "Sample.csproj");
            var file = Path.Combine(root, "Sample.cs");
            await File.WriteAllTextAsync(project, "<Project Sdk=\"Microsoft.NET.Sdk\"><PropertyGroup><TargetFramework>net10.0</TargetFramework></PropertyGroup></Project>");
            await File.WriteAllTextAsync(file, "class Original {}");
            using var service = new CSharpCompletionService
            {
                CaptureBuffers = () => new Dictionary<string, string> { [file] = "class Draft {}" }
            };
            var initial = await service.CaptureDocumentAsync(project, file, true, CancellationToken.None);
            Assert.Equal(WorkspaceDocumentStatus.Available, initial.Status);
            var changed = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
            service.AnalysisInvalidated += () => changed.TrySetResult();
            await File.WriteAllTextAsync(file, "class External {}");
            await changed.Task.WaitAsync(TimeSpan.FromSeconds(15));
            using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(20));
            while (true)
            {
                var disk = await service.CaptureDocumentAsync(project, file, false, timeout.Token);
                if (disk.Document is not null && (await disk.Document.GetTextAsync(timeout.Token)).ToString() == "class External {}")
                    break;
                await Task.Delay(50, timeout.Token);
            }
            var draft = await service.CaptureDocumentAsync(project, file, true, timeout.Token);
            Assert.Equal("class Draft {}", (await draft.Document!.GetTextAsync(timeout.Token)).ToString());
            Assert.Equal("class External {}", await File.ReadAllTextAsync(file));
        }
        finally { Directory.Delete(root, recursive: true); }
    }

    [Fact]
    public async Task LinkedSourceRequiresExplicitProjectContext()
    {
        var root = Path.Combine(Path.GetTempPath(), "LightSharpLinked-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(root);
        try
        {
            var shared = Path.Combine(root, "Shared.cs");
            await File.WriteAllTextAsync(shared, "public class Shared {}");
            foreach (var name in new[] { "A", "B" })
            {
                Directory.CreateDirectory(Path.Combine(root, name));
                await File.WriteAllTextAsync(Path.Combine(root, name, name + ".csproj"),
                    "<Project Sdk=\"Microsoft.NET.Sdk\"><PropertyGroup><TargetFramework>net10.0</TargetFramework></PropertyGroup><ItemGroup><Compile Include=\"../Shared.cs\" Link=\"Shared.cs\" /></ItemGroup></Project>");
            }
            var solution = Path.Combine(root, "Sample.slnx");
            await File.WriteAllTextAsync(solution, "<Solution><Project Path=\"A/A.csproj\" /><Project Path=\"B/B.csproj\" /></Solution>");
            using var service = new CSharpCompletionService();
            var ambiguous = await service.CaptureDocumentAsync(solution, shared, false, CancellationToken.None);
            Assert.Equal(WorkspaceDocumentStatus.Ambiguous, ambiguous.Status);
            Assert.Equal(2, ambiguous.Contexts.Count);
            foreach (var context in ambiguous.Contexts)
            {
                var selected = await service.CaptureDocumentAsync(solution, shared, false,
                    CancellationToken.None, contextProjectId: context.ProjectId);
                Assert.Equal(WorkspaceDocumentStatus.Available, selected.Status);
                Assert.Equal(context.ProjectId, selected.Document!.Project.Id.Id);
            }
        }
        finally { Directory.Delete(root, recursive: true); }
    }

    [Fact]
    public async Task ProjectMembershipChangesWithoutRestart()
    {
        var root = Path.Combine(Path.GetTempPath(), "LightSharpMembership-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(root);
        try
        {
            var project = Path.Combine(root, "Sample.csproj");
            var file = Path.Combine(root, "Sample.cs");
            const string prefix = "<Project Sdk=\"Microsoft.NET.Sdk\"><PropertyGroup><TargetFramework>net10.0</TargetFramework></PropertyGroup>";
            await File.WriteAllTextAsync(project, prefix + "</Project>");
            await File.WriteAllTextAsync(file, "class Sample {}");
            using var service = new CSharpCompletionService();
            var initial = await service.CaptureDocumentAsync(project, file, false, CancellationToken.None);
            Assert.Equal(WorkspaceDocumentStatus.Available, initial.Status);
            var changed = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
            service.AnalysisInvalidated += () => changed.TrySetResult();
            await File.WriteAllTextAsync(project, prefix + "<ItemGroup><Compile Remove=\"Sample.cs\" /></ItemGroup></Project>");
            await changed.Task.WaitAsync(TimeSpan.FromSeconds(15));
            using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(30));
            while (true)
            {
                var snapshot = await service.CaptureDocumentAsync(project, file, false, timeout.Token);
                if (snapshot.Status == WorkspaceDocumentStatus.Missing)
                {
                    Assert.True(snapshot.Identity.Generation > initial.Identity.Generation);
                    break;
                }
                await Task.Delay(100, timeout.Token);
            }
            Assert.True(File.Exists(file));
        }
        finally { Directory.Delete(root, recursive: true); }
    }

    [Fact]
    public async Task MultiTargetProjectExposesDistinctEvaluatedContexts()
    {
        var root = Path.Combine(Path.GetTempPath(), "LightSharpTargets-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(root);
        try
        {
            var project = Path.Combine(root, "Sample.csproj");
            var file = Path.Combine(root, "Sample.cs");
            await File.WriteAllTextAsync(project,
                "<Project Sdk=\"Microsoft.NET.Sdk\"><PropertyGroup><TargetFrameworks>net10.0;net10.0-windows</TargetFrameworks></PropertyGroup></Project>");
            await File.WriteAllTextAsync(file, "class Sample {}");
            using var service = new CSharpCompletionService();
            var snapshot = await service.CaptureDocumentAsync(project, file, false, CancellationToken.None);
            Assert.Equal(WorkspaceDocumentStatus.Ambiguous, snapshot.Status);
            Assert.Equal(2, snapshot.Contexts.Count);
            Assert.Equal(2, snapshot.Contexts.Select(c => c.ProjectId).Distinct().Count());
            foreach (var context in snapshot.Contexts)
            {
                var selected = await service.CaptureDocumentAsync(project, file, false,
                    CancellationToken.None, contextProjectId: context.ProjectId);
                Assert.Equal(WorkspaceDocumentStatus.Available, selected.Status);
                Assert.Equal(context.ProjectId, selected.Document!.Project.Id.Id);
            }
        }
        finally { Directory.Delete(root, recursive: true); }
    }
}
