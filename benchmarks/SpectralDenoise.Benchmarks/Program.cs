using BenchmarkDotNet.Running;

namespace SpectralDenoise.Benchmarks;

/// <summary>
/// Entry point. Run with <c>dotnet run -c Release --project benchmarks/SpectralDenoise.Benchmarks -- --filter "*Fft*"</c>.
/// </summary>
internal static class Program
{
    private static void Main(string[] args)
    {
        BenchmarkSwitcher.FromAssembly(typeof(Program).Assembly).Run(args);
    }
}
