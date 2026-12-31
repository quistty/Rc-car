# Checkout benchmark

Run `powershell -ExecutionPolicy Bypass -File GitVault\tests\Benchmark.ps1` with Git, Git LFS and .NET 10 on Windows. The script copies the app to a disposable directory, instruments each Git process and substitutes an automated WPF scenario for startup. It prints the directory containing results.txt and commands.tsv. No GitHub credentials or project files are needed.

Each sample uses a fresh local bare remote and a working repository with N small published lockable files. The actual Git LFS client sends HTTP requests to a loopback test server. Timing starts after initial load. Refresh includes the WPF dispatcher reaching idle. One run per size on the development PC with Git LFS 3.7.1, baseline 350990e. Times in milliseconds.

| Files | Checkout | Git processes / ms | LFS processes / ms | Refresh | Combined |
|---:|---:|---:|---:|---:|---:|
| 1 | 1519 | 12 / 827 | 3 / 684 | 1013 | 2532 |
| 10 | 4880 | 48 / 1889 | 12 / 2969 | 2343 | 7223 |
| 50 | 20659 | 208 / 7482 | 52 / 13090 | 7949 | 28608 |
| 100 | 39774 | 408 / 14624 | 102 / 24982 | 15652 | 55426 |

The original checkout performs four Git metadata commands per file, followed by one LFS lock command per file. Refresh repeats another four metadata commands per file. LFS process time includes process startup and HTTP, not just network latency. Local fetch does not measure GitHub performance. A separate read-only check of this project's GitHub LFS endpoint took 1.33–1.41 seconds per verified lock listing across three calls, including client overhead.

## Optimized run

| Files | Checkout | Git processes / ms | LFS processes / ms | Refresh | Combined | Reduction |
|---:|---:|---:|---:|---:|---:|---:|
| 1 | 1623 | 11 / 727 | 4 / 885 | 240 | 1863 | 26% |
| 10 | 3740 | 11 / 473 | 13 / 3258 | 289 | 4029 | 44% |
| 50 | 14422 | 15 / 635 | 53 / 13758 | 278 | 14700 | 49% |
| 100 | 27326 | 20 / 892 | 103 / 26378 | 303 | 27629 | 50% |

Single-file checkout alone cost an extra 104 ms in this run, including verification after acquisition. The faster refresh reduced combined time. The optimized refresh launches six Git commands and no LFS calls when the commit is unchanged. A new revision with merges still needs per-path version counts to match Git history simplification. Linear histories can use a single path log. A manual refresh always fetches and verifies ownership.

Three parallel lock processes corrupted the local lockcache.db during a disposable 50-file trial. Lock writes therefore remain sequential. The UI reports progress after each request. The test also exercises nested selection, attributes, denied paths, teammate ownership, existing locks, failed push, retry, index isolation and one-commit publication. The server emulates lock endpoints only. Large CAD transfers and multi-account GitHub writes were not tested.

For comparison against the original source, export the GitVault directory from 350990e to a temporary location and pass `-Baseline -Source <exported-directory>` to the current script. Run without switches for the optimized checkout and workflow assertions.
