# GitVault — initial Windows development build

A WPF/C# graphical client for a single existing Git repository using Git LFS locks.
No custom server, database, search, sorting, or preview.

## Build on Windows
Install Git for Windows (including Git LFS) and .NET 10 SDK. GitVault runs Git
in the background and uses existing Git Credential Manager sign-ins.
Open PowerShell in this project's folder and run:

    powershell -ExecutionPolicy Bypass -File .\Build.ps1

Run the published GitVault.exe in the indicated publish folder. The executable
includes .NET; Git and Git LFS remain separately installed prerequisites.

## Set up
1. Start GitVault and enter the repository root, Git executable (git if on PATH),
   remote origin, branch main (or your actual current branch), and lockable
   extensions. Each computer stores its own settings in LocalAppData/GitVault.
2. Use Configure & Save on ONE synchronized clean clone. It runs Git LFS setup,
   adds lockable patterns to .gitattributes, commits and pushes that file.
   Do not use this on an important repo without backing it up first. It does not
   rewrite past blobs into LFS; existing CAD files may need a separate migration.
3. Other computers save settings, run git lfs install in their clones and get
   latest. Use distinct GitHub identities for the two team members.
4. Test lock ownership, conflicts, cancellation, failed pushes and restoration
   in a disposable repository before using actual CAD models.

## Notes and limitations
- Refresh fetches remote metadata and verified lock ownership without changing
  the working copy; Get Latest uses a fast-forward-only merge. No auto polling.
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
- Check Out requires the configured branch to match the remote commit.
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
