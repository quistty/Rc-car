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
