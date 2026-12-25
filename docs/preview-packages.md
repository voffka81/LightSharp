# Preview packages

The manually triggered Preview packages workflow (Actions → Preview packages → Run workflow) produces self-contained, single-file, unsigned test archives for Windows x64, Linux x64 and macOS ARM64. It does not run on pull requests. These are CI artifacts, not public releases. Download the matching artifact from the workflow run and extract its contents, then extract the inner ZIP or tar.gz archive.

Verify the archive against the included SHA-256 file using Get-FileHash -Algorithm SHA256 on Windows, sha256sum on Linux or shasum -a 256 on macOS.

## Run

- Windows: extract to a writable directory and launch LightSharp.exe.
- Linux: extract with tar -xzf, then run ./LightSharp from the extracted directory. A supported graphical desktop and Avalonia native system libraries are required.
- macOS ARM64: extract with tar -xzf, then run ./LightSharp from Terminal on Apple Silicon. This is an unsigned executable, not a signed or notarized .app bundle.

Each inner archive must contain exactly one executable. Native libraries and other bundled content may be extracted automatically to a runtime cache on launch. Single-file compatibility with Roslyn/MSBuild must be verified during the smoke checks.

The bundled runtime starts the IDE without a separate .NET runtime installation. Install the .NET 10 SDK for solution loading, Roslyn/MSBuild tooling, builds and tests; Git is required for Git integration. Additional project SDKs/workloads may be necessary.

## Manual smoke checklist

Record OS, architecture, artifact/run URL and PASS/FAIL/NOT TESTED for each:

- Verify checksum and extract archive.
- Launch the IDE and confirm the main window renders.
- Open a small C# solution and edit/save a file.
- Verify completion, diagnostics, build, run and test.
- Close and reopen; verify document recovery and session restoration.
- Verify Git status in a test repository.

Windows is the initial owner-tested platform. Linux and macOS runtime behavior remains NOT TESTED until someone performs these checks. Successful packaging alone does not prove runtime compatibility. No release publication is authorized by this workflow.
