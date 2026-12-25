# Third-party software

LightSharp's MIT license applies to its own code, not third-party components.

## Preliminary inventory

The following upstream license families are expected; exact package versions and all transitive dependencies must be verified against their distributed license files before a public binary release.

| Component | Expected license | Upstream |
| --- | --- | --- |
| Avalonia, desktop, Fluent theme | MIT | https://github.com/AvaloniaUI/Avalonia |
| AvaloniaEdit | MIT | https://github.com/AvaloniaUI/AvaloniaEdit |
| Inter font | SIL OFL 1.1 | https://github.com/rsms/inter |
| Roslyn | MIT | https://github.com/dotnet/roslyn |
| MSBuild and locator | MIT | https://github.com/dotnet/msbuild and https://github.com/microsoft/MSBuildLocator |
| Dock | MIT | https://github.com/wieslawsoltes/Dock |
| SkiaSharp | MIT plus native third-party notices | https://github.com/mono/SkiaSharp |
| .NET runtime | MIT plus third-party notices | https://github.com/dotnet/runtime |

## Release gate

This inventory is not a substitute for the original copyright and license texts. Before distributing binaries, restore each target RID, enumerate resolved dependencies from project.assets.json, inspect package license expressions/files and upstream notices, include all required copyright and license texts (including native libraries, fonts and bundled runtime) with the distribution, and record any unresolved license as a release blocker. Do not remove notices merely to achieve single-file packaging. Notices may accompany the executable in the outer distribution archive.

No claim of completed transitive license clearance is made here.
