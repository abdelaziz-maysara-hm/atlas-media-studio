using AtlasMediaStudio.Core.Ffmpeg;
using AtlasMediaStudio.Core.Imaging;
using AtlasMediaStudio.Core.Media;
using SixLabors.ImageSharp;
using SixLabors.ImageSharp.Metadata.Profiles.Exif;
using SixLabors.ImageSharp.PixelFormats;

namespace AtlasMediaStudio.Core.SelfTest;

public static class ProductSelfTest
{
    public static int Run(TextWriter output)
    {
        var checks = new (string Name, Action Run)[]
        {
            ("version", CheckVersion),
            ("youtube-preset", CheckYouTubePreset),
            ("whatsapp-25mb", CheckWhatsAppPreset),
            ("lossless-trim", CheckLosslessTrim),
            ("gif-palette", CheckGif),
            ("subtitle-escape", CheckSubtitleEscape),
            ("image-pipeline", CheckImagePipeline),
            ("concat-list", CheckConcat),
        };

        output.WriteLine(AppInfo.VersionLine + " self-test");
        var failed = 0;
        foreach (var check in checks)
        {
            try
            {
                check.Run();
                output.WriteLine("[pass] " + check.Name);
            }
            catch (Exception ex)
            {
                failed++;
                output.WriteLine("[fail] " + check.Name + " — " + ex.Message);
            }
        }

        output.WriteLine(failed == 0 ? "SELF-TEST PASSED" : "SELF-TEST FAILED");
        return failed == 0 ? 0 : 1;
    }

    private static void CheckVersion()
    {
        if (AppInfo.Version != "1.0.0")
        {
            throw new InvalidOperationException("Expected version 1.0.0 but found " + AppInfo.Version);
        }
    }

    private static void CheckYouTubePreset()
    {
        var plan = VideoConvertBuilder.Build(VideoConvertPresets.YouTube1080p, "clip.mp4", "out.mp4", includeAudio: true);
        if (!plan.Ok || plan.Plan is null)
        {
            throw new InvalidOperationException(plan.Error ?? "YouTube preset did not build.");
        }

        var args = plan.Plan.Commands[0].Arguments;
        Require(args, "libopenh264");
        Require(args, "yuv420p");
        Require(args, "+faststart");
        Require(args, "8000k");
        if (!args.Any(arg => arg.Contains("scale=", StringComparison.Ordinal)))
        {
            throw new InvalidOperationException("YouTube preset is missing the scale filter.");
        }
    }

    private static void CheckWhatsAppPreset()
    {
        var preset = VideoCompressPresets.WhatsAppDiscord25;
        if (!preset.UseTargetSize || Math.Abs(preset.TargetMegabytes - 25) > 0.001)
        {
            throw new InvalidOperationException("WhatsApp preset is not a 25 MB target.");
        }

        var bitrate = BitrateCalculator.Plan(25, 60, 96);
        if (!bitrate.Ok || bitrate.VideoKilobitsPerSecond < 45)
        {
            throw new InvalidOperationException(bitrate.Error ?? "Bitrate plan failed.");
        }

        var plan = VideoCompressBuilder.Build(preset, "clip.mp4", "out.mp4", 60, true, "NUL", "passlog", null);
        if (!plan.Ok || plan.Plan is null || plan.Plan.Commands.Count != 1)
        {
            throw new InvalidOperationException(plan.Error ?? "WhatsApp command was not created.");
        }

        if (!plan.Plan.Commands[0].Arguments.Contains("libopenh264"))
        {
            throw new InvalidOperationException("WhatsApp preset is not using OpenH264.");
        }

        var email = VideoCompressBuilder.Build(VideoCompressPresets.Email10, "clip.mp4", "out.webm", 30, true, "NUL", "passlog", null);
        if (!email.Ok || email.Plan is null || email.Plan.Commands.Count != 2)
        {
            throw new InvalidOperationException(email.Error ?? "Two-pass VP9 command was not created.");
        }
    }

    private static void CheckLosslessTrim()
    {
        var plan = TrimMergeBuilder.BuildTrim(new TrimSettings
        {
            Mode = TrimMode.Lossless,
            Start = TimeSpan.FromSeconds(1),
            End = TimeSpan.FromSeconds(4),
        }, "clip.mkv", "out.mkv");
        if (!plan.Ok || plan.Plan is null)
        {
            throw new InvalidOperationException(plan.Error ?? "Trim failed.");
        }

        var args = plan.Plan.Commands[0].Arguments;
        var copy = args.ToList().IndexOf("-c");
        if (copy < 0 || args[copy + 1] != "copy")
        {
            throw new InvalidOperationException("Lossless trim is not stream-copy.");
        }
    }

    private static void CheckGif()
    {
        var plan = GifCommandBuilder.Build(GifPresets.Chat with { Start = TimeSpan.FromSeconds(1), End = TimeSpan.FromSeconds(3) }, "clip.mp4", "out.gif");
        if (!plan.Ok || plan.Plan is null)
        {
            throw new InvalidOperationException(plan.Error ?? "GIF command failed.");
        }

        var filter = plan.Plan.Commands[0].Arguments.First(arg => arg.Contains("palettegen", StringComparison.Ordinal));
        if (!filter.Contains("paletteuse", StringComparison.Ordinal) || !filter.Contains("fps=10", StringComparison.Ordinal))
        {
            throw new InvalidOperationException("GIF filter is missing palette or fps.");
        }
    }

    private static void CheckSubtitleEscape()
    {
        var escaped = SubtitleCommandBuilder.EscapeFilterPath(@"C:\Videos\A,B.srt");
        if (escaped != @"C\:/Videos/A\,B.srt")
        {
            throw new InvalidOperationException("Unexpected subtitle escape: " + escaped);
        }
    }

    private static void CheckImagePipeline()
    {
        var root = Directory.CreateTempSubdirectory("atlas-selftest-").FullName;
        try
        {
            var source = Path.Combine(root, "photo.png");
            using (var image = new Image<Rgba32>(48, 32))
            {
                image.ProcessPixelRows(accessor =>
                {
                    for (var y = 0; y < accessor.Height; y++)
                    {
                        var row = accessor.GetRowSpan(y);
                        for (var x = 0; x < row.Length; x++)
                        {
                            row[x] = new Rgba32((byte)(x * 4), (byte)(y * 6), 180, 255);
                        }
                    }
                });
                image.Metadata.ExifProfile = new ExifProfile();
                image.Metadata.ExifProfile.SetValue(ExifTag.Make, "SecretCameraXYZ");
                image.Metadata.ExifProfile.SetValue(ExifTag.GPSLatitudeRef, "N");
                image.SaveAsPng(source);
            }

            var converted = ImageEngine.Render(source, root, ImagePresets.WebP, "_converted", CancellationToken.None);
            if (!converted.Success || !File.Exists(converted.OutputPath))
            {
                throw new InvalidOperationException(converted.Message);
            }

            var inspected = ImageEngine.Inspect(converted.OutputPath);
            if (inspected.HasExif || inspected.HasGps || inspected.Width != 48)
            {
                throw new InvalidOperationException("Converted WebP still has metadata or the wrong size.");
            }

            var resized = ImageEngine.Render(source, root, ImagePresets.Thumbnail, "_compressed", CancellationToken.None);
            if (!resized.Success)
            {
                throw new InvalidOperationException(resized.Message);
            }

            var after = ImageEngine.Inspect(resized.OutputPath);
            if (after.Width > 480 || after.HasExif)
            {
                throw new InvalidOperationException("Thumbnail preset did not resize or strip metadata.");
            }
        }
        finally
        {
            OutputPaths.DeleteQuiet(root);
        }
    }

    private static void CheckConcat()
    {
        var list = TrimMergeBuilder.BuildConcatList([@"C:\Clip's\A.mp4", "/tmp/b.mp4"]);
        if (!list.Contains(@"file 'C:/Clip'\''s/A.mp4'", StringComparison.Ordinal) || !list.Contains("file '/tmp/b.mp4'", StringComparison.Ordinal))
        {
            throw new InvalidOperationException("Concat list was not escaped: " + list);
        }
    }

    private static void Require(IReadOnlyList<string> args, string value)
    {
        if (!args.Contains(value))
        {
            throw new InvalidOperationException("Missing argument " + value);
        }
    }
}
