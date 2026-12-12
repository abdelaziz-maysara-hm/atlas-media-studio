using System.Globalization;
using System.Text;
using AtlasMediaStudio.Core.Execution;
using AtlasMediaStudio.Core.Media;
using SixLabors.ImageSharp;
using SixLabors.ImageSharp.Formats;
using SixLabors.ImageSharp.Formats.Bmp;
using SixLabors.ImageSharp.Formats.Jpeg;
using SixLabors.ImageSharp.Formats.Png;
using SixLabors.ImageSharp.Formats.Tiff;
using SixLabors.ImageSharp.Formats.Webp;
using SixLabors.ImageSharp.Metadata.Profiles.Exif;
using SixLabors.ImageSharp.PixelFormats;
using SixLabors.ImageSharp.Processing;

namespace AtlasMediaStudio.Core.Imaging;

public static class ImageGeometry
{
    public const long MaxPixels = 80_000_000;

    public static (int Width, int Height) Fit(int width, int height, int? maxWidth, int? maxHeight)
    {
        if (width <= 0 || height <= 0)
        {
            throw new ArgumentOutOfRangeException(nameof(width), "Image dimensions must be positive.");
        }

        var scale = 1d;
        if (maxWidth is > 0 && width > maxWidth.Value)
        {
            scale = Math.Min(scale, maxWidth.Value / (double)width);
        }

        if (maxHeight is > 0 && height > maxHeight.Value)
        {
            scale = Math.Min(scale, maxHeight.Value / (double)height);
        }

        var fittedWidth = Math.Max(1, (int)Math.Round(width * scale));
        var fittedHeight = Math.Max(1, (int)Math.Round(height * scale));
        return (fittedWidth, fittedHeight);
    }
}

public static class ImageEngine
{
    public static Task<BatchResult> RenderManyAsync(
        IReadOnlyList<string> inputs,
        string? outputDirectory,
        ImageJobSettings settings,
        string suffix,
        IProgress<JobUpdate>? progress,
        Action<string, string, string?>? onFile,
        CancellationToken cancellationToken) =>
        BatchRunner.RunAsync(
            inputs,
            (file, fileProgress, token) =>
            {
                token.ThrowIfCancellationRequested();
                fileProgress.Report(0.05);
                var result = Render(file, outputDirectory, settings, suffix, token);
                fileProgress.Report(1);
                return Task.FromResult(result);
            },
            progress,
            onFile,
            cancellationToken);

    public static Task<BatchResult> StripManyAsync(
        IReadOnlyList<string> inputs,
        string? outputDirectory,
        IProgress<JobUpdate>? progress,
        Action<string, string, string?>? onFile,
        CancellationToken cancellationToken) =>
        BatchRunner.RunAsync(
            inputs,
            (file, fileProgress, token) =>
            {
                token.ThrowIfCancellationRequested();
                fileProgress.Report(0.05);
                var result = Strip(file, outputDirectory, token);
                fileProgress.Report(1);
                return Task.FromResult(result);
            },
            progress,
            onFile,
            cancellationToken);

    public static OperationResult Render(string input, string? outputDirectory, ImageJobSettings settings, string suffix, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        var rejected = RejectUnreadable(input);
        if (rejected is not null)
        {
            return rejected;
        }

        try
        {
            var identified = Image.Identify(input);
            if (identified is null)
            {
                return OperationResult.Fail(input, "This file is not a readable image.");
            }

            if ((long)identified.Width * identified.Height > ImageGeometry.MaxPixels)
            {
                return OperationResult.Fail(input, "This image is larger than 80 megapixels, which is above the safety limit.");
            }

            using var source = Image.Load<Rgba32>(input);
            var (width, height) = ImageGeometry.Fit(source.Width, source.Height, settings.MaxWidth, settings.MaxHeight);
            if (settings.Format == ImageFormatKind.Ico)
            {
                (width, height) = ImageGeometry.Fit(width, height, 256, 256);
            }

            if (width != source.Width || height != source.Height)
            {
                source.Mutate(context => context.Resize(new ResizeOptions
                {
                    Size = new Size(width, height),
                    Mode = ResizeMode.Stretch,
                    Sampler = KnownResamplers.Lanczos3,
                }));
            }

            var quality = Math.Clamp(settings.Quality, 1, 100);
            var targetBytes = settings.TargetKilobytes is > 0 ? settings.TargetKilobytes.Value * 1024 : 0;
            var output = OutputPaths.Create(input, outputDirectory, suffix, MediaFormatNames.ImageExtension(settings.Format));
            if (targetBytes > 0)
            {
                return SaveUnderBudget(source, input, output, settings.Format, quality, targetBytes, settings.Lossless);
            }

            SaveClean(source, output, settings.Format, quality, settings.Lossless || settings.Format == ImageFormatKind.Png);
            return OperationResult.Ok(input, output, Describe(output, source.Width, source.Height));
        }
        catch (OperationCanceledException)
        {
            throw;
        }
        catch (Exception ex) when (ex is UnknownImageFormatException or InvalidImageContentException or ImageFormatException)
        {
            return OperationResult.Fail(input, "This file is not a readable image.");
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            return OperationResult.Fail(input, "Could not read or write the image. It may be open in another program.");
        }
    }

    public static OperationResult Strip(string input, string? outputDirectory, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        var rejected = RejectUnreadable(input);
        if (rejected is not null)
        {
            return rejected;
        }

        try
        {
            var format = DetectFormat(input);
            var outputFormat = format ?? ImageFormatKind.Png;
            var note = format is null
                ? " Animated frames were flattened to a still PNG."
                : outputFormat == ImageFormatKind.Jpeg
                    ? " JPEG was re-encoded at quality 95 so metadata could be removed."
                    : "";
            var settings = new ImageJobSettings
            {
                Format = outputFormat,
                Quality = outputFormat == ImageFormatKind.Jpeg ? 95 : 100,
                Lossless = outputFormat is ImageFormatKind.Png or ImageFormatKind.Webp or ImageFormatKind.Bmp or ImageFormatKind.Tiff,
            };
            var result = Render(input, outputDirectory, settings, "_clean", cancellationToken);
            if (!result.Success)
            {
                return result;
            }

            return result with { Message = result.Message + note + " Metadata removed." };
        }
        catch (OperationCanceledException)
        {
            throw;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or UnknownImageFormatException or InvalidImageContentException)
        {
            return OperationResult.Fail(input, "Could not strip metadata from this image.");
        }
    }

    public static MediaInfo Inspect(string path)
    {
        if (!File.Exists(path))
        {
            return MediaInfo.Failed(path, "File not found.");
        }

        if (string.Equals(Path.GetExtension(path), ".ico", StringComparison.OrdinalIgnoreCase))
        {
            return InspectIco(path);
        }

        try
        {
            using var image = Image.Load(path);
            var exif = image.Metadata.ExifProfile;
            string? make = null;
            var hasGps = false;
            if (exif is not null)
            {
                var camera = exif.GetValue(ExifTag.Make);
                if (!string.IsNullOrWhiteSpace(camera?.Value))
                {
                    make = camera.Value;
                }

                foreach (var value in exif.Values)
                {
                    if (value.Tag.ToString().Contains("GPS", StringComparison.OrdinalIgnoreCase))
                    {
                        hasGps = true;
                        break;
                    }
                }
            }

            return new MediaInfo
            {
                Path = path,
                Kind = "Image",
                Container = Image.DetectFormat(path)?.Name,
                Width = image.Width,
                Height = image.Height,
                SizeBytes = new FileInfo(path).Length,
                HasExif = exif is not null,
                HasGps = hasGps,
                CameraMake = make,
            };
        }
        catch (Exception ex) when (ex is UnknownImageFormatException or InvalidImageContentException or ImageFormatException or IOException or UnauthorizedAccessException)
        {
            return MediaInfo.Failed(path, "Could not read this image. " + ex.Message);
        }
    }

    private static OperationResult SaveUnderBudget(Image<Rgba32> source, string input, string output, ImageFormatKind format, int preferredQuality, int targetBytes, bool lossless)
    {
        byte[]? bestFit = null;
        byte[]? smallest = null;
        var working = source.Clone();
        try
        {
            for (var attempt = 0; attempt < 10; attempt++)
            {
                if (QualityMatters(format) && !lossless)
                {
                    var low = 5;
                    var high = Math.Clamp(preferredQuality, 5, 95);
                    while (low <= high)
                    {
                        var quality = (low + high) / 2;
                        var encoded = Encode(working, format, quality, lossless: false);
                        if (smallest is null || encoded.Length < smallest.Length)
                        {
                            smallest = encoded;
                        }

                        if (encoded.Length <= targetBytes)
                        {
                            bestFit = encoded;
                            low = quality + 1;
                        }
                        else
                        {
                            high = quality - 1;
                        }
                    }
                }
                else
                {
                    var encoded = Encode(working, format, preferredQuality, lossless || format == ImageFormatKind.Png);
                    if (smallest is null || encoded.Length < smallest.Length)
                    {
                        smallest = encoded;
                    }

                    if (encoded.Length <= targetBytes)
                    {
                        bestFit = encoded;
                    }
                }

                if (bestFit is not null)
                {
                    File.WriteAllBytes(output, bestFit);
                    return OperationResult.Ok(input, output, Describe(output, working.Width, working.Height));
                }

                if (working.Width <= 32 && working.Height <= 32)
                {
                    break;
                }

                var nextWidth = Math.Max(32, (int)Math.Round(working.Width * 0.85));
                var nextHeight = Math.Max(32, (int)Math.Round(working.Height * 0.85));
                if (nextWidth == working.Width && nextHeight == working.Height)
                {
                    break;
                }

                working.Mutate(context => context.Resize(nextWidth, nextHeight));
                bestFit = null;
            }
        }
        finally
        {
            working.Dispose();
        }

        var smallestText = smallest is { Length: > 0 }
            ? " The smallest version was " + OutputPaths.FormatBytes(smallest.Length) + "."
            : "";
        return OperationResult.Fail(input, "Could not reach " + OutputPaths.FormatBytes(targetBytes) + "." + smallestText);
    }

    private static bool QualityMatters(ImageFormatKind format) =>
        format is ImageFormatKind.Jpeg or ImageFormatKind.Webp;

    private static byte[] Encode(Image<Rgba32> image, ImageFormatKind format, int quality, bool lossless)
    {
        using var clean = CopyPixels(image);
        using var stream = new MemoryStream();
        Write(clean, stream, format, quality, lossless);
        return stream.ToArray();
    }

    private static void SaveClean(Image<Rgba32> image, string path, ImageFormatKind format, int quality, bool lossless)
    {
        using var clean = CopyPixels(image);
        Write(clean, path, format, quality, lossless);
    }

    private static void Write(Image<Rgba32> image, Stream stream, ImageFormatKind format, int quality, bool lossless)
    {
        switch (format)
        {
            case ImageFormatKind.Jpeg:
                image.SaveAsJpeg(stream, new JpegEncoder { Quality = quality });
                break;
            case ImageFormatKind.Png:
                image.SaveAsPng(stream, new PngEncoder { CompressionLevel = PngCompressionLevel.BestCompression });
                break;
            case ImageFormatKind.Webp:
                image.SaveAsWebp(stream, new WebpEncoder
                {
                    Quality = quality,
                    FileFormat = lossless ? WebpFileFormatType.Lossless : WebpFileFormatType.Lossy,
                });
                break;
            case ImageFormatKind.Bmp:
                image.SaveAsBmp(stream, new BmpEncoder { BitsPerPixel = BmpBitsPerPixel.Pixel32 });
                break;
            case ImageFormatKind.Tiff:
                image.SaveAsTiff(stream, new TiffEncoder());
                break;
            case ImageFormatKind.Ico:
                using (var png = new MemoryStream())
                {
                    image.SaveAsPng(png, new PngEncoder());
                    IcoWriter.WritePng(stream, png.ToArray(), image.Width, image.Height);
                }

                break;
            default:
                throw new ArgumentOutOfRangeException(nameof(format), "That image format is not supported.");
        }
    }

    private static void Write(Image<Rgba32> image, string path, ImageFormatKind format, int quality, bool lossless)
    {
        var directory = Path.GetDirectoryName(path);
        if (!string.IsNullOrEmpty(directory))
        {
            Directory.CreateDirectory(directory);
        }

        if (format == ImageFormatKind.Ico)
        {
            using var stream = File.Create(path);
            Write(image, stream, format, quality, lossless);
            return;
        }

        switch (format)
        {
            case ImageFormatKind.Jpeg:
                image.SaveAsJpeg(path, new JpegEncoder { Quality = quality });
                break;
            case ImageFormatKind.Png:
                image.SaveAsPng(path, new PngEncoder { CompressionLevel = PngCompressionLevel.BestCompression });
                break;
            case ImageFormatKind.Webp:
                image.SaveAsWebp(path, new WebpEncoder
                {
                    Quality = quality,
                    FileFormat = lossless ? WebpFileFormatType.Lossless : WebpFileFormatType.Lossy,
                });
                break;
            case ImageFormatKind.Bmp:
                image.SaveAsBmp(path, new BmpEncoder { BitsPerPixel = BmpBitsPerPixel.Pixel32 });
                break;
            case ImageFormatKind.Tiff:
                image.SaveAsTiff(path, new TiffEncoder());
                break;
            default:
                throw new ArgumentOutOfRangeException(nameof(format));
        }
    }

    private static Image<Rgba32> CopyPixels(Image<Rgba32> source)
    {
        var clean = new Image<Rgba32>(source.Width, source.Height);
        source.ProcessPixelRows(clean, (sourceAccessor, cleanAccessor) =>
        {
            for (var y = 0; y < sourceAccessor.Height; y++)
            {
                sourceAccessor.GetRowSpan(y).CopyTo(cleanAccessor.GetRowSpan(y));
            }
        });
        return clean;
    }

    private static MediaInfo InspectIco(string path)
    {
        var bytes = File.ReadAllBytes(path);
        if (bytes.Length < 22 || bytes[0] != 0 || bytes[1] != 0 || bytes[2] != 1 || bytes[3] != 0)
        {
            return MediaInfo.Failed(path, "This ICO file is not a valid icon.");
        }

        var width = bytes[6] == 0 ? 256 : bytes[6];
        var height = bytes[7] == 0 ? 256 : bytes[7];
        return new MediaInfo
        {
            Path = path,
            Kind = "Image",
            Container = "ICO",
            Width = width,
            Height = height,
            SizeBytes = bytes.Length,
            HasExif = false,
            HasGps = false,
        };
    }

    private static ImageFormatKind? DetectFormat(string path)
    {
        var name = Image.DetectFormat(path)?.Name;
        return name?.ToLowerInvariant() switch
        {
            "jpeg" or "jpg" => ImageFormatKind.Jpeg,
            "png" => ImageFormatKind.Png,
            "webp" => ImageFormatKind.Webp,
            "bmp" => ImageFormatKind.Bmp,
            "tiff" => ImageFormatKind.Tiff,
            "gif" => null,
            "icon" or "ico" => ImageFormatKind.Ico,
            _ => ExtensionFormat(path),
        };
    }

    private static ImageFormatKind? ExtensionFormat(string path) => Path.GetExtension(path).ToLowerInvariant() switch
    {
        ".jpg" or ".jpeg" => ImageFormatKind.Jpeg,
        ".png" => ImageFormatKind.Png,
        ".webp" => ImageFormatKind.Webp,
        ".bmp" => ImageFormatKind.Bmp,
        ".tif" or ".tiff" => ImageFormatKind.Tiff,
        ".ico" => ImageFormatKind.Ico,
        _ => null,
    };

    private static string Describe(string output, int width, int height) =>
        OutputPaths.SavedMessage(output) + string.Create(CultureInfo.InvariantCulture, $" · {width}×{height}");

    private static OperationResult? RejectUnreadable(string path)
    {
        if (string.IsNullOrWhiteSpace(path) || !File.Exists(path))
        {
            return OperationResult.Fail(path, "File not found.");
        }

        try
        {
            if (new FileInfo(path).Length == 0)
            {
                return OperationResult.Fail(path, "The file is empty.");
            }
        }
        catch (IOException ex)
        {
            return OperationResult.Fail(path, "Could not read the file. " + ex.Message);
        }

        return null;
    }
}

public static class IcoWriter
{
    public static void WritePng(Stream stream, byte[] png, int width, int height)
    {
        using var writer = new BinaryWriter(stream, Encoding.UTF8, leaveOpen: true);
        writer.Write((ushort)0);
        writer.Write((ushort)1);
        writer.Write((ushort)1);
        writer.Write((byte)(width >= 256 ? 0 : width));
        writer.Write((byte)(height >= 256 ? 0 : height));
        writer.Write((byte)0);
        writer.Write((byte)0);
        writer.Write((ushort)1);
        writer.Write((ushort)32);
        writer.Write(png.Length);
        writer.Write(22);
        writer.Write(png);
    }
}
