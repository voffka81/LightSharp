# Agent validation and PR evidence

## General
1. Read the linked Issue and acceptance criteria before modifying code.
2. Capture the baseline (branch, relevant failing test or reproduction).
3. Run focused tests/checks for touched code first.
4. Run the repository's normal build/test CI checks before claiming readiness; link the workflow run.
5. In the PR record: changed areas, test commands and results, manual checks with PASS/FAIL/NOT TESTED, limitations, and remaining risks.
6. If environment, SDK, assets or device is unavailable, state NOT TESTED rather than claiming success.
7. If a command fails twice for the same reason, stop and report diagnostics instead of looping.
8. Never include access tokens, signed stream URLs, secrets or personal information in logs or PR descriptions.
9. Require owner review before merge, release, deployment or cross-project changes.

## LightSharp-specific commands
```sh
dotnet restore LightSharp.slnx
dotnet build LightSharp.slnx --configuration Release --no-restore
dotnet test LightSharp.slnx --configuration Release --no-build
```
- Automatic CI runs these on Windows only. Record the Windows PR check result; Linux and macOS are NOT TESTED unless explicitly requested by the owner.
- For Roslyn work include multi-file navigation, stale/cancelled requests and dirty-buffer preservation cases where applicable.
- For file save/recovery work include changed/deleted files, conflicting external edits, cancelled dialogs and restart flows.
- For keyboard/UI work include keymap overrides and a manual Avalonia check; build success does not imply functioning UI.
- If a desktop runtime or OS is unavailable, mark that manual run NOT TESTED.

## Major epic memory gate (Windows)
- Compare the previous stable commit and candidate using the same machine, SDK, solution, build configuration and workload. Record process tree Working Set and Private Bytes, managed heap, allocations, and cold/warm analysis latency.
- Measure idle startup, solution load, repeated edits/external changes, and solution close or switch. Record steady-state and peak values, and retained growth over repeated cycles. Include Roslyn/MSBuild child processes separately and in totals.
- Record workload, repetitions, sampling method and raw results; investigate regressions before closure. No arbitrary absolute threshold without owner agreement. Missing measurements are NOT TESTED and block major epic closure unless the owner explicitly waives the gate.
- Run measurements locally or on an explicitly approved runner; do not add automatic CI jobs or consume additional build minutes without approval.
