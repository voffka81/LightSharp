# LightSharp architecture boundaries for coding agents

The [README](../README.md) lists current services and commands. Check the actual implementation before moving responsibilities: UI extraction is still evolving.

| Layer | Ownership | Rule |
| --- | --- | --- |
| `src/MainWindow.axaml*` | Application shell, layout and composition | Avoid adding editor, Roslyn or document recovery algorithms |
| Focused Views / Controllers / ViewModels | Editor workspace, panels, navigation, settings and interactions | Own their UI behavior and unsubscribe handlers on dispose |
| `src/Services/` | Workspace/project tree, Roslyn completion/navigation, .NET commands and Git integration | Avoid referencing direct UI controls; make long operations cancellable |
| `src/Styles/` | Shared appearance, editor themes and highlighting | Keep visual resources out of code-behind |
| Tests | Behavioral contracts for document safety, navigation and keymap | Reproduce failures with deterministic cases before fixes where possible |

## Invariants
- Dirty editor buffers must remain intact when navigating, reloading, recovering or saving.
- External edits must not be silently overwritten; conflict decisions require explicit user choice.
- Recovery backups survive cancellation and failed exports; never discard drafts without approval.
- Roslyn requests must reject stale results after document/workspace switches.
- Keymap configuration is authoritative; shortcut hints must stay synchronized.
- Avoid Electron/Node or heavyweight extension infrastructure; keep the IDE lean.

## Headless semantic core (#56)
`core/LightSharp.Core.csproj` owns Roslyn workspace registration, completion, navigation, symbol search and Git services. The desktop references Core; Core has no Avalonia or Dock references. Existing service namespaces are retained. Semantic highlighting returns symbol categories; the desktop maps categories to theme colors. Existing Roslyn types remain available for desktop completion integration; transport-neutral contracts are additive and not yet a solution snapshot engine (#57).

MSBuildWorkspace requires its BuildHost directories and an installed compatible SDK. The desktop single-file publish target is retained; preview packaging requires separate validation. Git operations require git on PATH; mutation methods are not an authorization boundary for future agent gateways.

### Solution session (first increment of #57)
The selected solution is loaded once via MSBuildWorkspace. Standalone project fallback remains. Disk and editor-overlay Solution objects are separate; open buffers are captured on the caller thread, and changed texts update the immutable overlay. Generation increments on load, overlay changes and explicit refresh invalidation. Linked paths with multiple matches are not resolved implicitly. This increment does not yet implement watcher-driven disk refresh, explicit linked/TFM selection, full stale-result gating or workspace performance measurements. Do not close #57 on this increment alone.

### External refresh (second increment of #57)
Filesystem watchers enqueue and deduplicate source changes; the next semantic request drains the batch. Existing source changes update disk and non-overlaid documents incrementally. Structural changes and watcher overflow trigger controlled reload. Generated bin/obj and .git events are ignored. Watchers are disposed with the session. No background polling or writes to user files. Open buffers still take precedence; automatic clean-buffer reload, UI notification, full stale-result gating, imported files outside watched roots and end-to-end watcher timing tests remain outstanding.
