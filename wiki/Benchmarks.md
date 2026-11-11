# Benchmarks

```powershell
dotnet run --project benchmarks/Roxy.Entities.Benchmarks/Roxy.Entities.Benchmarks.csproj -c Release -- --quick
dotnet run --project benchmarks/Roxy.Entities.Benchmarks/Roxy.Entities.Benchmarks.csproj -c Release
```

## What is measured

- **Sequential traversal.** The same per-row work, done four ways over the same data: an array baseline, a
  prepared query with typed column access, the same query with column handles, and a generated system runner.
- **Random lookup** through a write scope, against sequential traversal.
- **Immediate structural changes:** create and destroy, add and remove.
- **Command buffers:** recording with reserved capacity and with growth, and playback with and without
  structural changes.

## How it is measured

- Each scenario validates a checksum or a final state and exits nonzero on divergence. The four sequential
  variants must agree before any of them is timed.
- Only the body is timed; setup, reset, checksums, and statistics snapshots stay outside the interval.
- Quick mode uses 1,025 entities and two samples. The full mode includes chunk-capacity boundaries and one
  million entities, with seven samples after three warm-ups.
- The project disables tiered compilation so the fixed warm-ups time optimized code. Dynamic PGO is therefore
  not reflected.

## Reading the results

Results are printed with their runtime, OS, and CPU context and are specific to that machine. They are not
performance targets, and CI never enforces timings. The array baseline itself varies between runs on a busy
machine; small differences between variants are within that noise.
