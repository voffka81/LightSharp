using LightSharp.Services;
using Xunit;

namespace LightSharp.Core.Tests;

public sealed class SolutionWorkspaceTests
{
    [Fact]
    public async Task SolutionResolvesUnsavedSymbolInAnotherProject()
    {
        var root = Path.Combine(Path.GetTempPath(), "LightSharpSolution-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(root);
        try
        {
            foreach (var name in new[] { "A", "B", "C" })
            {
                Directory.CreateDirectory(Path.Combine(root, name));
                var reference = name == "A" ? "<ItemGroup><ProjectReference Include=\"../B/B.csproj\" /></ItemGroup>" : "";
                await File.WriteAllTextAsync(Path.Combine(root, name, name + ".csproj"),
                    "<Project Sdk=\"Microsoft.NET.Sdk\"><PropertyGroup><TargetFramework>net10.0</TargetFramework></PropertyGroup>" + reference + "</Project>");
            }
            var solution = Path.Combine(root, "Sample.slnx");
            await File.WriteAllTextAsync(solution, "<Solution><Project Path=\"A/A.csproj\" /><Project Path=\"B/B.csproj\" /><Project Path=\"C/C.csproj\" /></Solution>");
            var caller = Path.Combine(root, "A", "Caller.cs");
            var target = Path.Combine(root, "B", "Target.cs");
            await File.WriteAllTextAsync(caller, "public class Caller {}");
            await File.WriteAllTextAsync(target, "public class Original {}");
            const string source = "public class Caller { public Updated Value = new Updated(); }";
            var buffers = new Dictionary<string, string>(OperatingSystem.IsWindows() ? StringComparer.OrdinalIgnoreCase : StringComparer.Ordinal)
            {
                [caller] = source,
                [target] = "public class Updated {}"
            };
            using var service = new CSharpCompletionService { CaptureBuffers = () => buffers };
            var result = await service.FindDefinitionAsync(solution, caller, source,
                source.IndexOf("Updated", StringComparison.Ordinal), CancellationToken.None);
            Assert.NotNull(result);
            Assert.Equal(target, result.FilePath, ignoreCase: OperatingSystem.IsWindows());
            var generation = service.Generation;
            await service.FindDefinitionAsync(solution, caller, source,
                source.IndexOf("Updated", StringComparison.Ordinal), CancellationToken.None);
            Assert.Equal(generation, service.Generation);
            Assert.Equal("public class Original {}", await File.ReadAllTextAsync(target));
            var disk = await service.CaptureDocumentAsync(solution, target, false, CancellationToken.None);
            var overlay = await service.CaptureDocumentAsync(solution, target, true, CancellationToken.None);
            Assert.Equal(WorkspaceDocumentStatus.Available, disk.Status);
            Assert.Equal(WorkspaceDocumentStatus.Available, overlay.Status);
            Assert.Equal("public class Original {}", (await disk.Document!.GetTextAsync()).ToString());
            Assert.Equal("public class Updated {}", (await overlay.Document!.GetTextAsync()).ToString());
            Assert.False(disk.Identity.IncludesEditorBuffers);
            Assert.True(overlay.Identity.IncludesEditorBuffers);
            Assert.Equal(disk.Identity.SessionId, overlay.Identity.SessionId);
            var missing = await service.CaptureDocumentAsync(solution, Path.Combine(root, "Missing.cs"),
                false, CancellationToken.None);
            Assert.Equal(WorkspaceDocumentStatus.Missing, missing.Status);
            Assert.Null(missing.Document);
            buffers.Remove(target);
            var reverted = await service.CaptureDocumentAsync(solution, target, true, CancellationToken.None);
            Assert.Equal("public class Original {}", (await reverted.Document!.GetTextAsync()).ToString());
            var stableGeneration = service.Generation;
            await service.CaptureDocumentAsync(solution, target, true, CancellationToken.None);
            Assert.Equal(stableGeneration, service.Generation);
            var beforeRelease = service.Generation;
            await service.ReleaseWorkspaceAsync();
            Assert.True(service.Generation > beforeRelease);
            var reopened = await service.CaptureDocumentAsync(solution, target, false, CancellationToken.None);
            Assert.Equal(WorkspaceDocumentStatus.Available, reopened.Status);
            Assert.Equal("public class Original {}", (await reopened.Document!.GetTextAsync()).ToString());
            Assert.True(reopened.Identity.Generation > beforeRelease);
        }
        finally { Directory.Delete(root, recursive: true); }
    }
}
