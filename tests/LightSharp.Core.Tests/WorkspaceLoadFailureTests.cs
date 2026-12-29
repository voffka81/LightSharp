using LightSharp.Core.Analysis;
using LightSharp.Services;
using Xunit;

namespace LightSharp.Core.Tests;

public sealed class WorkspaceLoadFailureTests
{
    [Fact]
    public async Task MissingProjectReportsFailureAndCanRecover()
    {
        var root = Path.Combine(Path.GetTempPath(), "LightSharpFailure-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(root);
        try
        {
            var project = Path.Combine(root, "Sample.csproj");
            var file = Path.Combine(root, "Sample.cs");
            using var service = new CSharpCompletionService();
            var failed = await service.CaptureDocumentAsync(project, file, false, CancellationToken.None);
            Assert.Equal(WorkspaceDocumentStatus.Failed, failed.Status);
            Assert.Null(failed.Document);
            Assert.NotEmpty(failed.LoadDiagnostics);
            var navigation = new SymbolNavigation(service);
            var response = await navigation.FindDefinitionAsync(new ProjectContext(project, "request"),
                file, "", 0, CancellationToken.None);
            Assert.Equal(AnalysisStatus.Failed, response.Status);
            Assert.NotEmpty(response.LoadDiagnostics);
            Assert.NotNull(response.WorkspaceIdentity);
            await File.WriteAllTextAsync(project, "<Project Sdk=\"Microsoft.NET.Sdk\"><PropertyGroup><TargetFramework>net10.0</TargetFramework></PropertyGroup></Project>");
            await File.WriteAllTextAsync(file, "class Sample {}");
            var recovered = await service.CaptureDocumentAsync(project, file, false, CancellationToken.None);
            Assert.Equal(WorkspaceDocumentStatus.Available, recovered.Status);
            Assert.NotNull(recovered.Document);
        }
        finally { Directory.Delete(root, recursive: true); }
    }
}
