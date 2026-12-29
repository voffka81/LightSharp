# LightSharp

<img src="src/Assets/LightSharp.png" alt="LightSharp application icon" width="96">

**A lightweight, cross-platform C# and .NET desktop IDE.**

[![CI](https://github.com/voffka81/LightSharp/actions/workflows/ci.yml/badge.svg)](https://github.com/voffka81/LightSharp/actions/workflows/ci.yml)
[![License: MIT](https://img.shields.io/badge/License-MIT-blue.svg)](LICENSE)
[![.NET 10](https://img.shields.io/badge/.NET-10-512BD4)](https://dotnet.microsoft.com/)
[![Avalonia](https://img.shields.io/badge/UI-Avalonia-purple)](https://avaloniaui.net/)

LightSharp brings a Visual Studio-inspired workflow to a focused desktop IDE built in C# with Avalonia and Roslyn, without Electron, Node.js or an extension host.

**Project status:** early development. Core editing and project workflows are available; advanced IDE features are still evolving. See the preliminary performance measurements below.

[Screenshots](#screenshots) · [Features](#features) · [Performance](#performance) · [Quick start](#quick-start) · [Roadmap](#roadmap) · [Contributing](#contributing)

## Screenshots

These screenshots show LightSharp on Windows with the TrailPlanner demo solution.

### Editor overview

![C# editor with Solution Explorer, Properties, and the docked Output panel](docs/screenshots/overview.png)

### IntelliSense

![Roslyn code completion suggesting LINQ methods in the C# editor](docs/screenshots/intellisense.png)

### Build output and diagnostics

![Build output reporting a C# type mismatch also underlined in the editor](docs/screenshots/build-diagnostics.png)

## Features

| Area | Capabilities |
| --- | --- |
| Workspace | Open .sln, .slnx and folders; browse projects and files; create projects and files |
| Editor | Tabs, unsaved-change indicators, syntax highlighting, semantic coloring |
| C# language services | Roslyn completion, method information, diagnostics, missing-using actions and formatting |
| Build tools | Build, run, test and stop .NET commands; Problems, Output and Tests panels |
| Git | Initialize repositories, inspect changes, stage all and commit |
| Desktop UI | Dockable panels and Visual Studio-style shortcuts |

## Performance

**147.5 MiB private memory — 90.8% lower than VS Code in an initial Windows benchmark.**

Private memory (median; bars normalized to VS Code):

| Editor | Relative memory | Private memory |
| --- | --- | ---: |
| LightSharp | `██░░░░░░░░░░░░░░░░░░` | **147.5 MiB** |
| VS Code | `████████████████████` | 1,603.4 MiB |

| Metric | LightSharp | VS Code |
| --- | ---: | ---: |
| Private memory | **147.5 MiB** | 1,603.4 MiB |
| Working set | **226.4 MiB** | 2,299.7 MiB |
| Observed process count | **1** | 19 |
| Time to first window | 3.84 s | **0.61 s** |

*Preliminary results, 25 December 2026: medians of three completed runs per editor on Windows, using the LightSharp solution and the initial benchmark harness. Memory values are averages within each run, then medians across runs. First-window time does not measure language-service readiness. The planned five-run session ended early due to a VS Code launcher detection error. Hardware, exact editor/extension versions and equivalent language-service readiness were not independently verified. Process-tree sampling may miss detached processes; summed working sets may double-count shared pages. These results describe this test only, not general IDE performance.*

[Raw measurements and methodology](docs/benchmarks/2026-12-25-windows.md) · [Run the benchmark](tools/benchmarks/README.md)

## Quick start

Automatic CI currently runs on Windows only. Linux and macOS are not currently validated by CI.

### Preview packages

See [preview package instructions](docs/preview-packages.md) for manually generated CI artifacts. These are development previews, not stable releases. Check the [Actions page](https://github.com/voffka81/LightSharp/actions) for available artifacts.

| Platform | Target | Runtime validation |
| --- | --- | --- |
| Windows | x64 | Owner testing planned |
| Linux | x64 | Manual verification pending |
| macOS | ARM64 | Manual verification pending |

Install the .NET 10 SDK for project tooling and Git for Git integration. Linux requires a supported graphical desktop and native UI dependencies.

### Build from source

```bash
git clone https://github.com/voffka81/LightSharp.git
cd LightSharp
dotnet restore LightSharp.slnx
dotnet run --project src/LightSharp.csproj
```

Build and test:

```bash
dotnet build LightSharp.slnx --configuration Release --no-restore
dotnet test LightSharp.slnx --configuration Release --no-build
```

## Architecture

LightSharp uses .NET 10, Avalonia 12, AvaloniaEdit, Roslyn and Dock.Avalonia. The IDE shell coordinates workspace, editor, language, build and Git services.

Design goals include asynchronous filesystem and process operations, incremental and cancellable language analysis, avoiding workspace polling, and keeping UI styles in separate resources.

## Roadmap

- [Document safety](https://github.com/voffka81/LightSharp/issues/1)
- [Code navigation](https://github.com/voffka81/LightSharp/issues/2) and [refactoring](https://github.com/voffka81/LightSharp/issues/3)
- [Search and replace](https://github.com/voffka81/LightSharp/issues/4)
- [Integrated debugger](https://github.com/voffka81/LightSharp/issues/5)
- [Richer Git workflows](https://github.com/voffka81/LightSharp/issues/6)
- [Editor settings](https://github.com/voffka81/LightSharp/issues/7) and [keymaps](https://github.com/voffka81/LightSharp/issues/9)
- [Reproducible performance benchmarks](https://github.com/voffka81/LightSharp/issues/43)

See [open issues](https://github.com/voffka81/LightSharp/issues) for current status. LightSharp is not yet a full Visual Studio replacement.

## Contributing

Bug reports, feature discussions and focused pull requests are welcome. For bugs, include the OS, SDK version, reproduction steps and relevant logs. Discuss larger changes in an issue first.

Read [AGENTS.md](AGENTS.md) for repository workflow and validation requirements. Run the build and tests before submitting a pull request; UI changes should include manual verification details.

## License

LightSharp is licensed under the [MIT License](LICENSE). Third-party components retain their own licenses; see [third-party notices](THIRD-PARTY-NOTICES.md).

## Author & Contact

- Author: Vladimir Koshevarov
- GitHub: [@voffka81](https://github.com/voffka81)
- Email: [Vova.koshevarov@gmail.com](mailto:Vova.koshevarov@gmail.com)
