# Windows editor benchmark

Use Release LightSharp and VS Code with the C# extension installed. Record extension versions, SDK, power mode and workspace revision. Disable unrelated extensions, close other editors and use the same workspace in both applications. Do not interact during sampling.

From the repository root:

```powershell
powershell -NoProfile -ExecutionPolicy Bypass -File tools/benchmarks/Compare-Editors.ps1 -LightSharpExe "C:\path\LightSharp.exe" -VSCodeExe "$env:LOCALAPPDATA\Programs\Microsoft VS Code\Code.exe" -Workspace "C:\path\DemoSolution" -Runs 5
```

The script prompts you to open the workspace and wait for language services, then samples idle memory and CPU. Close each editor normally when prompted. Alternating order reduces order bias. Use a clean, non-confidential public workspace for published comparisons. Keep the same editor configuration and session state across repetitions.

Results are saved to benchmark-results/runs.csv, results.json and summary.md. Review results for private information before publishing.

Private bytes and working set are sums over the observed process tree; working set may double-count shared pages. Detached or reparented processes may escape attribution. CPU is an approximate sampled value and may miss short-lived processes. First-window time is not cold-start or full IDE readiness. Manual workspace readiness is not timed. No autocomplete latency or distribution size comparison is implemented in this phase. Do not claim these metrics or publish conclusions without checking the raw results. No automated GUI interaction or forced process termination is used.
