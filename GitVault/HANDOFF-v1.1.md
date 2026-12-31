# GitVault handoff for version 1.1

**Next task:** Fix the specific discrepancies the owner reports. Keep GitVault's light WPF interface, existing file workflows and history protections. The owner has yet to list the 1.1 issues. Ask for the first observed problem, the steps to reproduce it, and the expected behavior if these details haven't arrived with this handoff.

## Start here on the other PC

GitVault is a Windows x64 engineering file manager inside the **Rc car** repository. Open the **GitVault** subfolder to work on the app. Select the **repository root** in the app's Settings to manage files. The original V1 source came from Downloads. Continue with the current repository copy because it includes subsequent fixes.

On December 28, 2026 the working branch was `chat-gear-backup` at `061cd35`. Its committed `GitVault/` tree matched the locally recorded `origin/main` at `f97814a`. The source and executable were already tracked. The working tree also contained two unrelated spreadsheet changes (one modification and one deletion). Leave those edits alone. These commit IDs are reference points. Check the latest remote state on the new PC.

1. Install Git for Windows, Git LFS and the .NET 10 SDK on the development PC. End users need Windows x64, Git and Git LFS. The executable bundles .NET. Visual Studio is optional.
2. Use the repository's GitHub URL and a fresh folder. In PowerShell, run the following from the parent folder. If you already have a clone, check its status and fetch first. Preserve any local work.

```powershell
git lfs install
git clone --branch main https://github.com/quistty/Rc-car.git Rc-car-v1.1
cd Rc-car-v1.1
git lfs pull
git status --short --branch
git log -1 --oneline -- GitVault
git lfs ls-files --include="GitVault/bin/Standalone/GitVault.exe"
git switch -c gitvault-v1.1
```

3. Open the clone in your editor. Read this handoff, `GitVault/README.md`, and the source files below. Confirm the reported discrepancy in the current build before editing. Use a separate disposable repository for GitVault operations. The development branch and GitVault's configured test branch serve different purposes.
4. Run `GitVault\bin\Standalone\GitVault.exe`. Settings live in `%LOCALAPPDATA%\GitVault\settings.json` per Windows user. Enter the local path of the disposable clone, Git executable `git`, remote `origin`, and its actual branch, usually `main`. Use **Save settings** for an existing setup. **Configure & Save** modifies .gitattributes, commits it and pushes it. Reserve that action for intentional setup on a clean synchronized clone.
5. GitVault starts Git in the background and uses Git Credential Manager. Each PC needs access to GitHub. Git Bash can stay closed. On the original PC, reading origin/main and querying live LFS ownership succeeded. To check the new PC, run `git ls-remote origin refs/heads/main` and `git lfs locks --verify --json --remote origin` inside the clone. Lock ownership follows the account. Use separate identities to test teammates.

## Where to make fixes

| File under GitVault | Responsibility |
| --- | --- |
| App.xaml and App.xaml.cs | WPF startup, shared button, text and grid styles, light theme |
| MainWindow.xaml | Toolbar and context menus, folder tree, file and history grids, status area |
| MainWindow.xaml.cs | UI events, busy state, refresh, folder filtering, history selection, dialogs and local settings |
| GitService.cs | VaultSettings, file and revision records, Git subprocesses, fetch, sync, LFS ownership, check-in, recovery and exports |
| GitVault.csproj and Build.ps1 | .NET 10 WPF project and self-contained Windows x64 publishing |
| .gitignore and .gitattributes | Ignore intermediate build files and track only the standalone executable from bin through Git LFS |
| README.md | Setup, lock semantics, recovery instructions and limitations |

## Behavior to preserve

- **Browse and Refresh.** The tree combines tracked files, non-ignored untracked files and remote paths. Refresh fetches metadata, lists verified locks and updates read-only flags. Get Latest updates local content. The UI clears stale selections when changing repositories.
- **Get Latest.** The old clean-tree requirement was removed. Validate the configured branch, fetch and fast-forward only. Unrelated staged edits, unstaged work and new files can remain. Stop on divergence or a file collision, including ignored files. Avoid automatic stashing, resetting, rebasing or force pushing.
- **Check Out.** Require matching local and remote commits, verify lock ownership and attributes, then acquire the remote LFS lock and allow edits. The default SolidWorks extensions are .SLDPRT, .SLDASM and .SLDDRW. Multiple locks are sequential. Refresh after a partial failure.
- **Check In.** Commit only selected paths, push, then unlock. Preserve unrelated staged work. Block missing files, selected files with differing staged and working copies, remote changes, foreign locks and unrelated unpublished commits. A failed push can leave a local commit and locks. Retry with the same selection after resolving the cause.
- **Cancel Checkout.** Verify ownership and unpublished history, require a clean index, copy existing files to `.git/GitVaultBackups`, restore from HEAD and unlock. If unlock fails, inspect the backup and refresh ownership.
- **History, Export and Restore.** History follows the remote file path. Renames are not followed. Export requires a new destination outside the repository and verifies LFS bytes against the pointer. Restore requires synchronized history, a clean index and a clean target. It backs up the file and checks the old content in as a new commit, preserving prior history.
- **Dialogs and styling.** Settings and Check In share ScrollableDialog. Fields scroll vertically, actions remain visible, and both dialogs resize and have Cancel. Check In uses the standard light toolbar style. Keep these fixes when changing controls.

## Verify each 1.1 fix

Record the reported behavior, expected behavior, reproduction, changed files and regression test. Use synthetic CAD files, a disposable remote and two clones. Never use the team's actual CAD repository for test commits, pushes, lock changes, cancellation or rollback.

Previous Windows tests covered the following cases. The verification programs were local under ignored `obj/Verification` and will be absent from a fresh clone. Recreate the checks needed for each fix.

- Browse a nested folder, refresh manually, select a file and load its history. At 320 × 220, scroll and resize both dialogs and verify the buttons remain reachable.
- Check out a lockable CAD file, edit it, check in, and verify push and unlock. Reject a teammate's lock. Verify staged edits survive a blocked cancellation and a backup survives a failed unlock.
- Push from the second clone. Verify Get Latest preserves unrelated changes and stops on overlapping edits, new-file collisions, ignored-file collisions, wrong branches and divergent histories. Check that only selected files enter a check-in.
- Export an older binary and compare its bytes. Refuse overwrites and dirty restores. Restore a prior version, verify the earlier commit remains an ancestor and run `git fsck --full` in the disposable repo.
- Previous lock and unlock tests used a simulated local LFS server with real Git and Git LFS clients. Live GitHub testing covered read access and lock verification. Full multi-account GitHub lock creation and release still need a disposable lock-capable remote. One earlier launch with a custom .NET extraction folder crashed. Repeated launches with default Windows settings succeeded.

## Build and package 1.1

The current project has no explicit product version. Treat it as the working baseline. Once the requested fixes are ready, add `<Version>1.1.0</Version>` inside the existing PropertyGroup in `GitVault/GitVault.csproj`. Close GitVault before replacing the executable. From the clone root, run these PowerShell commands and stop if a build fails.

```powershell
dotnet build .\GitVault\GitVault.csproj -c Release
powershell -ExecutionPolicy Bypass -File .\GitVault\Build.ps1
(Get-Item .\GitVault\bin\Standalone\GitVault.exe).VersionInfo.ProductVersion
git check-attr filter -- GitVault/bin/Standalone/GitVault.exe
git status --short -- GitVault
```

Expect version 1.1.0, possibly with a commit suffix, and `filter: lfs`. Launch the published EXE and repeat the affected tests. The baseline EXE was 139,850,758 bytes. A disposable clone with LFS enabled reproduced its bytes exactly. A new build will have its own hash.

Review the source diff and stage only the intended GitVault changes and the published EXE. Keep the ignore rules in place. Verify the staged file list and LFS pointer before publishing. Ask the owner before pushing or tagging a release unless already authorized. Report the fixes, tests, remaining limitations and executable location. Update the handoff as discrepancies are resolved.
