using LightSharp.Services;
using Xunit;

namespace LightSharp.Core.Tests;

public sealed class HeadlessCoreTests
{
    [Fact]
    public void CoreHasNoDesktopAssemblyReferences()
    {
        var assembly = typeof(CSharpCompletionService).Assembly;
        Assert.Equal("LightSharp.Core", assembly.GetName().Name);
        Assert.DoesNotContain(assembly.GetReferencedAssemblies(), reference =>
            reference.Name!.StartsWith("Avalonia", StringComparison.Ordinal) ||
            reference.Name.StartsWith("Dock", StringComparison.Ordinal) ||
            reference.Name == "LightSharp");
    }

    [Fact]
    public async Task HeadlessProjectNavigationAndGitStatus()
    {
        var directory = Path.Combine(Path.GetTempPath(), "LightSharpCore-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(directory);
        try
        {
            var project = Path.Combine(directory, "Sample.csproj");
            var declaration = Path.Combine(directory, "Target.cs");
            var caller = Path.Combine(directory, "Caller.cs");
            const string source = "public class Caller { public Target Value = new Target(); }";
            await File.WriteAllTextAsync(project, "<Project Sdk=\"Microsoft.NET.Sdk\"><PropertyGroup><TargetFramework>net10.0</TargetFramework></PropertyGroup></Project>");
            await File.WriteAllTextAsync(declaration, "public class Target {}");
            await File.WriteAllTextAsync(caller, source);
            using (var service = new CSharpCompletionService())
            {
                var result = await service.FindDefinitionAsync(project, caller, source,
                    source.IndexOf("Target", StringComparison.Ordinal), CancellationToken.None);
                Assert.NotNull(result);
                Assert.Equal(declaration, result.FilePath, ignoreCase: OperatingSystem.IsWindows());
            }
            var git = new GitService();
            await git.InitializeAsync(directory);
            var status = await git.GetStatusAsync(directory);
            Assert.Contains(status.Changes, change => change.Path == "Target.cs");
        }
        finally { Directory.Delete(directory, recursive: true); }
    }
}
