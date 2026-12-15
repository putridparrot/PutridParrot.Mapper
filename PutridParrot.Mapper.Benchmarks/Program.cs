using BenchmarkDotNet.Running;

// dotnet run -c Release --project PutridParrot.Mapper.Benchmarks -- --filter *
// Add --job short for a quicker, less precise run.
BenchmarkSwitcher.FromAssembly(typeof(Program).Assembly).Run(args);
