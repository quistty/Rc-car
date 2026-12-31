# GitVault — initial Windows development build

A WPF/C# graphical client for a single existing Git repository using Git LFS locks.
The client uses Git and Git LFS directly.

## Run from a clone on Windows x64

Install Git for Windows with Git LFS enabled before cloning. Open
`GitVault\bin\Standalone\GitVault.exe` from the repository root. The executable
includes .NET. If you cloned before enabling LFS, close GitVault and run
`git lfs pull` in the repository to download the executable and CAD files.
Use your own GitHub account for lock ownership.

## Windows integration decision (issue #7)
Keep GitVault as a portable, on-demand application. Use the file list for
lock ownership and version information. Double-click uses the existing
Windows file association without automatically checking out the file.
GitVault needs no startup service, shell extension or installer.

The investigation found that verifying remote locks took 1.33–1.41 seconds
in three requests on the development PC. Querying GitHub during Explorer
navigation would delay browsing, and cached status could go stale between
manual refreshes. Windows also limits icon overlays, and the SolidWorks
extensions already have registered property handlers on this PC.
Keep Explorer registration and live status overlays out of this release.

## Build on Windows
Install Git for Windows (including Git LFS) and .NET 10 SDK. GitVault runs Git
in the background and uses existing Git Credential Manager sign-ins.
Open PowerShell in this project's folder and run:

    powershell -ExecutionPolicy Bypass -File .\Build.ps1

Build.ps1 publishes to the same standalone path tracked by Git LFS.

## Set up
1. Start GitVault and enter the repository root, Git executable (git if on PATH),
   remote origin, and lockable
   extensions. Each computer stores its own settings in LocalAppData/GitVault.
2. Use Configure & Save on ONE synchronized clean clone. It runs Git LFS setup,
   adds lockable patterns to .gitattributes, commits and pushes that file.
   Do not use this on an important repo without backing it up first. It does not
   rewrite past blobs into LFS; existing CAD files may need a separate migration.
3. Other computers save settings, run git lfs install in their clones and get
   latest. Use distinct GitHub identities for the two team members.
4. Test lock ownership, conflicts, cancellation, failed pushes and restoration
   in a disposable repository before using actual CAD models.

## Switching branches
Switch branches in Git or GitHub Desktop, then click Refresh. GitVault uses
the checked-out branch and its same-named branch on the configured remote.
Older saved branch settings are ignored. For a local-only branch, Refresh
asks before publishing all committed work. Detached HEAD requires switching
to a branch first. Finish edits and release locks before switching since
LFS locks can affect the same file path across branches.

## Files and folders
Double-click a folder or press Enter to open it. Ctrl+F searches names within
the current folder. GitVault shows files with the effective Git `lockable`
attribute set, including nested .gitattributes overrides. Settings extensions
are used when configuring attributes. Temporary SolidWorks `~$` files are
excluded. Folders remain navigable even when their files are filtered out.

Select folders and files together to check out their unique paths recursively.
The confirmation includes the total across subfolders, including items hidden
by the search. Review the results for teammate locks, skipped locks and failures.
Refresh after a network error before retrying. Files must already be published
to acquire a lock.

Press Esc in the file list to clear selection. **Check In All** previews your
existing locks (even unchanged files) and new lockable files across the whole
repository, including files outside the current folder. Cancel the preview to
make a narrower selection. A successful push releases your selected locks.
Review any unlock errors separately. No empty commit is required for an
unchanged checkout.

See [checkout benchmark and test instructions](tests/Performance.md).

## Notes and limitations
- Refresh fetches remote metadata and verified lock ownership and updates
  read-only flags for clean files. Get Latest uses a fast-forward-only merge. No auto polling.
- File version numbers count commits touching the current path. They are not
  immutable engineering revision designations. History is remote path history;
  renamed paths are not followed.
- A checkout is an exclusive remote lock, not a Windows access-control boundary.
  Same-account locks are account-wide. Sync and release locks before switching PCs.
- Multi-file locks are sequential, not atomic. On errors some successful locks
  may remain; refresh and inspect ownership. Failed pushes retain locks.
- Check In commits selected files and preserves unrelated staged edits. A selected
  file with both staged and unstaged changes needs review first. A failed push
  can leave a local commit. Select the same files to retry the push.
- Check Out requires the checked-out branch to match the remote commit.
  Check In also allows a retry with unpublished commits limited to the selection.
- Branch divergence requires manual Git resolution, never automatic reset/rebase.
- The folder tree is derived from tracked, non-ignored untracked, and remote files.
  Empty and ignored directories are not listed. Git configuration files are hidden.
- Lock patterns are added, not removed automatically. Existing attributes are
  preserved. Manually coordinate changes to allowed lock extensions.
- Get Latest preserves unrelated edits and staged files. If incoming files
  would overwrite local work, Git stops the update. Save a copy of the affected
  files outside the repository before resolving a conflict.
- Cancel Checkout copies existing files to .git/GitVaultBackups before restoring
  their committed contents. Restore Version also keeps a copy there and creates
  a new commit. Each recovery file has a unique prefix followed by the file name.
  To recover an edit, copy it outside the repository and check its contents first.
- Export Version requires a new file name outside the repository. GitVault checks
  historical LFS content against the SHA-256 recorded in the pointer.
