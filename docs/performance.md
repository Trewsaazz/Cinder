# Large-log performance

## Phase 1 targets

These targets apply to the initial 10 GiB UTF-8 benchmark on a Windows x64 machine with an SSD.
They were approved before measurement.

| Metric | Target |
| --- | ---: |
| First indexed viewport available | ≤ 2 s |
| Full background index throughput | ≥ 85 MiB/s (about 120 s for 10 GiB) |
| Peak private-memory growth above pre-open baseline | ≤ 512 MiB |
| Distant indexed line jump | ≤ 500 ms |

## Initial measurement (2026-12-21)

- Windows 11 Home x64, build 26200. AMD Ryzen 7 7730U (8 cores, 16 logical processors),
  15.4 GiB usable physical memory, Micron 2500 SSD.
- Release build of the Phase 1 viewer, using the normal `ShellViewModel`, `LogSessionFactory`,
  native C API and WPF view. The window is shown offscreen by the benchmark.
- Generated a real 10 GiB (10,737,418,240-byte) UTF-8/LF file with 83,886,080 fixed-size
  128-byte lines, in 8 MiB blocks with identifiable boundary records. Generation and Release build
  time are outside the measured interval. The fixture was freshly written and flushed to disk;
  the operating system file cache was not cleared, so this is a warm/mixed-cache measurement.

| Metric | Measured | Target met |
| --- | ---: | :---: |
| First preview available | 52.5 ms | — |
| First indexed viewport available | 516.2 ms | Yes |
| First indexed viewport layout | 590.1 ms | — |
| Full background index duration | 38.04 s | Yes |
| Index throughput | 269.2 MiB/s | Yes |
| Private memory before opening | 78.7 MiB | — |
| Peak private memory | 110.1 MiB | — |
| Peak private-memory growth | 31.4 MiB | Yes |
| Slowest distant line jump | 52.3 ms | Yes |

The benchmark verified the original line numbers, the exact number of indexed bytes and lines, and
the expected contents at the first line, immediately before, at and after the 4 GiB boundary, and
at the last line. The four distant jumps took 8.9, 35.1, 44.4 and 52.3 ms respectively. The generated
fixture was deleted after the run.

Preview and viewport timings start when the open operation is invoked on the already-displayed
shell and end when their view-model data is available. The separate layout timing includes the
WPF dispatcher and `UpdateLayout` for the first indexed viewport. It does not measure presentation
to a physical display. Index time starts when indexing begins and ends when the open/index task
completes, including UI progress and page loads. Jump time ends when the requested view-model rows
are available. Private process memory is sampled every 50 ms from just before opening until the
jump checks finish. It excludes the OS file cache.

All four targets were met for this fixture and machine. A cold-cache run and other file structures,
encodings and hardware have not been benchmarked.

## Reproduce

From the repository root, with the .NET 10 SDK and Rust MSVC toolchain available:

```powershell
./eng/benchmark-logs.ps1
```

The script builds Release and runs only the explicit `PerformanceTests` benchmark. It creates a
temporary 10 GiB log, validates the index and navigation, and deletes the file in `finally`. The
JSON report is written to `artifacts/performance/10gib.json` (gitignored); `-ResultPath` selects
another output file. Allow at least 10 GiB of free space on the temporary-file drive. The benchmark
is explicit and is skipped by normal test runs and CI.
