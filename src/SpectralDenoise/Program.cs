using SpectralDenoise;

const double DefaultNoiseSeconds = 0.5;
const double DefaultAlpha = 2.0;
const double DefaultFloor = 0.02;
const int ExitSuccess = 0;
const int ExitProcessingFailure = 1;
const int ExitInvalidArguments = 2;
const int ExitInputOutputConflict = 3;
const int ExitInputFileNotFound = 4;
const int ExitOutputDirectoryNotFound = 5;
const int ExitOutputFileExists = 6;

// denoise <input.wav> <output.wav> [--alpha VALUE] [--floor VALUE] [--noise-seconds VALUE] [--mode MODE]

if (args.Length == 0 || args.Contains("--help") || args.Contains("-h"))
{
    PrintUsage();
    return ExitSuccess;
}

string? inputPath = null;
string? outputPath = null;
double noiseSeconds = DefaultNoiseSeconds;
double alpha = DefaultAlpha;
double floor = DefaultFloor;
DenoiseMode mode = DenoiseMode.SpectralSubtraction;
bool leadingNoise = false;
double? normalizeDbfs = null;

for (int i = 0; i < args.Length; i++)
{
    string arg = args[i];

    if (arg == "--help" || arg == "-h")
    {
        PrintUsage();
        return ExitSuccess;
    }
    else if (arg.StartsWith("--"))
    {
        if (i + 1 >= args.Length)
        {
            Console.Error.WriteLine($"Error: Missing value for argument {arg}");
            PrintUsage();
            return ExitInvalidArguments;
        }

        string value = args[++i];
        switch (arg)
        {
            case "--alpha":
                if (!double.TryParse(value, System.Globalization.NumberStyles.Any, System.Globalization.CultureInfo.InvariantCulture, out alpha) || alpha <= 0)
                {
                    Console.Error.WriteLine("Error: --alpha must be a positive number.");
                    PrintUsage();
                    return ExitInvalidArguments;
                }
                break;

            case "--floor":
                if (!double.TryParse(value, System.Globalization.NumberStyles.Any, System.Globalization.CultureInfo.InvariantCulture, out floor) || !SpectralSubtractorValidation.IsValidSpectralFloor(floor))
                {
                    Console.Error.WriteLine("Error: --floor must be a number in the range [0, 1].");
                    PrintUsage();
                    return ExitInvalidArguments;
                }
                break;

            case "--noise-seconds":
                if (!double.TryParse(value, System.Globalization.NumberStyles.Any, System.Globalization.CultureInfo.InvariantCulture, out noiseSeconds) || noiseSeconds <= 0)
                {
                    Console.Error.WriteLine("Error: --noise-seconds must be a positive number.");
                    PrintUsage();
                    return ExitInvalidArguments;
                }
                break;

            case "--mode":
                if (value == "subtract")
                {
                    mode = DenoiseMode.SpectralSubtraction;
                }
                else if (value == "wiener")
                {
                    mode = DenoiseMode.Wiener;
                }
                else
                {
                    Console.Error.WriteLine($"Error: Unknown denoise mode '{value}'. Expected 'subtract' or 'wiener'.");
                    PrintUsage();
                    return ExitInvalidArguments;
                }
                break;

            case "--noise-select":
                if (value == "quietest")
                {
                    leadingNoise = false;
                }
                else if (value == "leading")
                {
                    leadingNoise = true;
                }
                else
                {
                    Console.Error.WriteLine($"Error: Unknown noise selection '{value}'. Expected 'quietest' or 'leading'.");
                    PrintUsage();
                    return ExitInvalidArguments;
                }
                break;

            case "--normalize":
                if (!double.TryParse(value, System.Globalization.NumberStyles.Any, System.Globalization.CultureInfo.InvariantCulture, out double targetDbfs) || targetDbfs > 0)
                {
                    Console.Error.WriteLine("Error: --normalize must be a number in dBFS, at most 0.");
                    PrintUsage();
                    return ExitInvalidArguments;
                }
                normalizeDbfs = targetDbfs;
                break;

            default:
                Console.Error.WriteLine($"Error: Unknown argument {arg}");
                PrintUsage();
                return ExitInvalidArguments;
        }
    }
    else
    {
        // Positional arguments
        if (inputPath == null)
        {
            inputPath = arg;
        }
        else if (outputPath == null)
        {
            outputPath = arg;
        }
        else
        {
            Console.Error.WriteLine("Error: Too many arguments provided.");
            PrintUsage();
            return ExitInvalidArguments;
        }
    }
}

// Validate required arguments
if (inputPath == null)
{
    Console.Error.WriteLine("Error: Input file path is required.");
    PrintUsage();
    return ExitInvalidArguments;
}

if (outputPath == null)
{
    Console.Error.WriteLine("Error: Output file path is required.");
    PrintUsage();
    return ExitInvalidArguments;
}

// Refuse to overwrite input file
if (string.Equals(inputPath, outputPath, StringComparison.OrdinalIgnoreCase))
{
    Console.Error.WriteLine("Error: Output file cannot be the same as input file.");
    PrintUsage();
    return ExitInputOutputConflict;
}

// Validate file existence
if (!File.Exists(inputPath))
{
    Console.Error.WriteLine($"Error: Input file not found: {inputPath}");
    PrintUsage();
    return ExitInputFileNotFound;
}

// Validate output directory exists
string? outputDirectory = Path.GetDirectoryName(outputPath);
if (!string.IsNullOrEmpty(outputDirectory) && !Directory.Exists(outputDirectory))
{
    Console.Error.WriteLine($"Error: Output directory does not exist: {outputDirectory}");
    PrintUsage();
    return ExitOutputDirectoryNotFound;
}

// Validate output file won't overwrite existing file without permission
if (File.Exists(outputPath))
{
    Console.Error.WriteLine($"Error: Output file already exists: {outputPath}");
    Console.Error.WriteLine("Use --force to overwrite (not implemented in this version).");
    PrintUsage();
    return ExitOutputFileExists;
}

return Denoise(inputPath, outputPath, noiseSeconds, alpha, floor, mode, leadingNoise, normalizeDbfs);

static void PrintUsage()
{
    Console.Error.WriteLine("usage:");
    Console.Error.WriteLine(" denoise <input.wav> <output.wav> [--alpha VALUE] [--floor VALUE] [--noise-seconds VALUE] [--mode MODE] [--noise-select MODE]");
    Console.Error.WriteLine();
    Console.Error.WriteLine("positional arguments:");
    Console.Error.WriteLine(" input.wav   Input WAV file path (required)");
    Console.Error.WriteLine(" output.wav  Output WAV file path (required)");
    Console.Error.WriteLine();
    Console.Error.WriteLine("options:");
    Console.Error.WriteLine(" --help, -h         Show this help message");
    Console.Error.WriteLine($" --alpha VALUE        Spectral subtraction alpha parameter (default: {DefaultAlpha:0.0})");
    Console.Error.WriteLine($" --floor VALUE        Spectral subtraction floor parameter (default: {DefaultFloor:0.00})");
    Console.Error.WriteLine($" --noise-seconds VALUE Length of the noise segment used for estimation (default: {DefaultNoiseSeconds:0.0})");
    Console.Error.WriteLine(" --mode MODE          Denoising mode: subtract or wiener (default: subtract)");
    Console.Error.WriteLine(" --noise-select MODE  Where the noise segment comes from: quietest (lowest-energy segment) or leading (first segment) (default: quietest)");
    Console.Error.WriteLine(" --normalize DBFS     Scale output so its peak sits at DBFS (<= 0, e.g. -1.0); off by default");
    Console.Error.WriteLine();
    Console.Error.WriteLine("examples:");
    Console.Error.WriteLine(" denoise input.wav output.wav");
    Console.Error.WriteLine(" denoise input.wav output.wav --noise-seconds 1.0");
    Console.Error.WriteLine(" denoise input.wav output.wav --alpha 2.5 --floor 0.01");
    Console.Error.WriteLine(" denoise input.wav output.wav --mode wiener");
    Console.Error.WriteLine(" denoise input.wav output.wav --noise-select leading");
    Console.Error.WriteLine(" denoise input.wav output.wav --normalize -1.0");
    Console.Error.WriteLine(" denoise --help");
}

static NoiseSegment SelectNoise(float[] channel, int sampleRate, double seconds, int hop, bool leadingOnly)
    => leadingOnly
        ? NoiseSegmentDetector.Leading(channel, sampleRate, seconds)
        : new NoiseSegmentDetector(hop).Detect(channel, sampleRate, seconds);

static int Denoise(string inPath, string outPath, double noiseSeconds, double alpha, double floor, DenoiseMode mode, bool leadingNoise, double? normalizeDbfs)
{
    IAudioFileReader reader = new WavFile();
    IAudioFileWriter writer = (IAudioFileWriter)reader;

    try
    {
        var sub = new SpectralSubtractor(frameSize: 1024, hop: 256)
        {
            OverSubtractionFactor = alpha,
            SpectralFloor = floor,
            Mode = mode,
        };

        if (WavFile.ReadChannelCount(inPath) == 2)
        {
            var (left, right, sr) = reader.ReadStereo(inPath);
            Console.WriteLine($"loaded stereo: {left.Length} samples @ {sr}Hz (left + right)");

            // Estimate noise profile from the first channel (assuming both channels have similar noise)
            NoiseSegment noise = SelectNoise(left, sr, noiseSeconds, sub.Hop, leadingNoise);
            if (noise.Length == 0)
            {
                Console.Error.WriteLine("Error: Not enough samples to estimate noise profile.");
                return ExitProcessingFailure;
            }

            double[] profile = sub.EstimateNoiseProfile(left.AsSpan(noise.Start, noise.Length));
            Console.WriteLine($"estimated noise profile from {noise.Length} samples ({noiseSeconds}s) at {noise.Start / (double)sr:F2}s");

            // Process each channel independently with progress reporting
            var leftProgress = new Progress<double>(p => Console.WriteLine($"Left channel progress: {p:P0}"));
            Console.WriteLine("denoising left channel...");
            var cleanedLeft = sub.Process(left, profile, leftProgress);

            // Gain smoothing state from the left channel must not leak into the right channel
            sub.ResetSmoothing();

            var rightProgress = new Progress<double>(p => Console.WriteLine($"Right channel progress: {p:P0}"));
            Console.WriteLine("denoising right channel...");
            var cleanedRight = sub.Process(right, profile, rightProgress);

            if (normalizeDbfs is double targetStereo)
            {
                // Shared gain keeps the left/right balance intact
                NormalizePeak(targetStereo, cleanedLeft, cleanedRight);
            }

            writer.WriteStereo(outPath, cleanedLeft, cleanedRight, sr);

            Console.WriteLine($"wrote {outPath}");
            Console.WriteLine($"input RMS left: {Rms(left):F5}, right: {Rms(right):F5}");
            Console.WriteLine($"output RMS left: {Rms(cleanedLeft):F5}, right: {Rms(cleanedRight):F5}");
            return ExitSuccess;
        }
        else
        {
            var (samples, sampleRate) = reader.ReadMono(inPath);
            int sr = sampleRate;
            Console.WriteLine($"loaded {samples.Length} samples @ {sr}Hz");

            NoiseSegment noise = SelectNoise(samples, sr, noiseSeconds, sub.Hop, leadingNoise);
            if (noise.Length == 0)
            {
                Console.Error.WriteLine("Error: Not enough samples to estimate noise profile.");
                return ExitProcessingFailure;
            }

            double[] profile = sub.EstimateNoiseProfile(samples.AsSpan(noise.Start, noise.Length));
            Console.WriteLine($"estimated noise profile from {noise.Length} samples ({noiseSeconds}s) at {noise.Start / (double)sr:F2}s");

            var monoProgress = new Progress<double>(p => Console.WriteLine($"Progress: {p:P0}"));
            var cleaned = sub.Process(samples, profile, monoProgress);

            if (normalizeDbfs is double targetMono)
            {
                NormalizePeak(targetMono, cleaned);
            }

            writer.WriteMono(outPath, cleaned, sr);

            Console.WriteLine($"wrote {outPath}");
            Console.WriteLine($"input RMS {Rms(samples):F5}");
            Console.WriteLine($"output RMS {Rms(cleaned):F5}");
            return ExitSuccess;
        }
    }
    catch (Exception ex) when (ex is InvalidDataException or FormatException)
    {
        Console.Error.WriteLine($"Error: Invalid or unsupported WAV file: {ex.Message}");
        return ExitProcessingFailure;
    }
    catch (Exception ex)
    {
        Console.Error.WriteLine($"Error: Failed to process audio: {ex.Message}");
        return ExitProcessingFailure;
    }
}

static void NormalizePeak(double targetDbfs, params float[][] channels)
{
    double peak = 0;
    foreach (var channel in channels)
        foreach (var v in channel)
            peak = Math.Max(peak, Math.Abs((double)v));

    // Silence has no peak to scale from; leave it untouched
    if (peak == 0)
    {
        return;
    }

    double gain = Math.Pow(10, targetDbfs / 20) / peak;
    foreach (var channel in channels)
        for (int i = 0; i < channel.Length; i++)
            channel[i] = (float)(channel[i] * gain);
}

static double Rms(float[] x)
{
    double acc = 0;
    foreach (var v in x) acc += (double)v * v;
    return Math.Sqrt(acc / x.Length);
}
