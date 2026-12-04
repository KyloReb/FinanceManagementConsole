using BenchmarkDotNet.Running;
using FMC.Benchmarks;

// Honor CLI arguments so CI can run a short, deterministic dry run:
//   dotnet run --project FMC.Benchmarks -c Release -- --filter '*' --job Dry
BenchmarkSwitcher.FromAssembly(typeof(FinanceBenchmarks).Assembly).Run(args);
