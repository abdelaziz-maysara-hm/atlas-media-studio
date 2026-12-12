using System.Globalization;
using System.IO.Compression;
using System.Text;
using AtlasMediaStudio.Core;
using AtlasMediaStudio.Core.Execution;
using AtlasMediaStudio.Core.Ffmpeg;
using AtlasMediaStudio.Core.Imaging;
using AtlasMediaStudio.Core.Media;
using AtlasMediaStudio.Core.SelfTest;
using SixLabors.ImageSharp;
using SixLabors.ImageSharp.PixelFormats;
using Xunit;

namespace AtlasMediaStudio.Tests;

public class CommandAndImageTests
{
    [Fact]
    public void Self_test_passes()
    {
        var writer = new StringWriter();
        var code = ProductSelfTest.Run(writer);
        Assert.Equal(0, code);
        Assert.Contains("SELF-TEST PASSED", writer.ToString(), StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("12", 12)]
    [InlineData("01:02", 62)]
    [InlineData("1:02:03.5", 3723.5)]
    [InlineData("00:00:00,250", 0.25)]
    public void Time_codes_parse(string text, double seconds)
    {
        Assert.True(TimeCodes.TryParse(text, out var time));
        Assert.Equal(seconds, time.TotalSeconds, 3);
    }

    [Theory]
    [InlineData("")]
    [InlineData("nope")]
    [InlineData("-1")]
    [InlineData("00:60")]
    [InlineData("1:2:3:4")]
    public void Time_codes_reject_invalid(string text)
    {
        Assert.False(TimeCodes.TryParse(text, out _));
    }

    [Fact]
    public void Seek_window_uses_a_two_second_lead()
    {
        Assert.True(SeekWindow.TryFromRange(TimeSpan.FromSeconds(10), TimeSpan.FromSeconds(12), out var window, out var error));
        Assert.Null(error);
        Assert.Equal(TimeSpan.FromSeconds(8), window.FastSeek);
        Assert.Equal(TimeSpan.FromSeconds(2), window.FineSeek);
        Assert.Equal(TimeSpan.FromSeconds(2), window.Duration);
    }

    [Fact]
    public void Output_paths_do_not_overwrite_or_replace_the_source()
    {
        var root = Directory.CreateTempSubdirectory("atlas-paths-").FullName;
        try
        {
            var input = Path.Combine(root, "clip.mp4");
            File.WriteAllText(input, "x");
            var first = OutputPaths.Create(input, root, "_trim", ".mp4");
            File.WriteAllText(first, "y");
            var second = OutputPaths.Create(input, root, "_trim", ".mp4");
            Assert.NotEqual(first, second);
            Assert.NotEqual(Path.GetFullPath(input), first);
            Assert.EndsWith("clip_trim-2.mp4", Path.GetFileName(second), StringComparison.Ordinal);
        }
        finally
        {
            OutputPaths.DeleteQuiet(root);
        }
    }

    [Fact]
    public void Intake_keeps_order_and_skips_unknown_types()
    {
        var root = Directory.CreateTempSubdirectory("atlas-intake-").FullName;
        try
        {
            var video = Path.Combine(root, "a.mp4");
            var note = Path.Combine(root, "notes.txt");
            File.WriteAllText(video, "v");
            File.WriteAllText(note, "n");
            var items = FileIntake.Collect([note, video, video], MediaExtensions.Video);
            Assert.Contains(items, item => item.Accepted && item.Path.EndsWith("a.mp4", StringComparison.Ordinal));
            Assert.Contains(items, item => !item.Accepted && item.Path.EndsWith("notes.txt", StringComparison.Ordinal));
            Assert.Single(items, item => item.Accepted);
        }
        finally
        {
            OutputPaths.DeleteQuiet(root);
        }
    }

    [Fact]
    public void Bitrate_plan_matches_the_published_formula()
    {
        var plan = BitrateCalculator.Plan(25, 60, 96);
        var expectedTotal = 25 * 1024d * 1024d * 8d / 60d / 1000d * BitrateCalculator.OverheadFactor;
        var expected = (int)Math.Floor(expectedTotal - 96);
        Assert.True(plan.Ok);
        Assert.Equal(expected, plan.VideoKilobitsPerSecond);
        Assert.False(BitrateCalculator.Plan(0.01, 3600, 320).Ok);
    }

    [Fact]
    public void Every_shipped_preset_builds_a_real_command()
    {
        foreach (var preset in VideoConvertPresets.All)
        {
            var extension = MediaFormatNames.VideoExtension(preset.Container);
            var plan = VideoConvertBuilder.Build(preset, "clip.mp4", "out" + extension, includeAudio: true);
            Assert.True(plan.Ok, plan.Error);
            Assert.Contains("clip.mp4", plan.Plan!.Commands[0].Arguments);
        }

        foreach (var preset in VideoCompressPresets.All)
        {
            var extension = MediaFormatNames.CompressExtension(preset.Codec);
            var plan = VideoCompressBuilder.Build(preset, "clip.mp4", "out" + extension, 60, true, "NUL", "passlog", null);
            Assert.True(plan.Ok, plan.Error);
            Assert.NotEmpty(plan.Plan!.Commands);
        }

        foreach (var preset in AudioPresets.All)
        {
            var plan = AudioCommandBuilder.Build(preset, "in.wav", "out" + MediaFormatNames.AudioExtension(preset.Format));
            Assert.True(plan.Ok, plan.Error);
        }

        foreach (var preset in GifPresets.All)
        {
            var plan = GifCommandBuilder.Build(preset, "in.mp4", "out.gif");
            Assert.True(plan.Ok, plan.Error);
            Assert.Contains(plan.Plan!.Commands[0].Arguments, arg => arg.Contains("palettegen", StringComparison.Ordinal));
        }
    }

    [Fact]
    public void YouTube_1080p_uses_openh264_and_faststart()
    {
        var plan = VideoConvertBuilder.Build(VideoConvertPresets.YouTube1080p, "in.mov", "out.mp4", true);
        var args = plan.Plan!.Commands[0].Arguments;
        Assert.Contains("libopenh264", args);
        Assert.Contains("8000k", args);
        Assert.Contains("+faststart", args);
        Assert.Contains(args, arg => arg.Contains("scale=", StringComparison.Ordinal));
        Assert.DoesNotContain("libx264", args);
        Assert.DoesNotContain("libx265", args);
    }

    [Fact]
    public void Archive_preset_uses_svt_av1_not_hevc()
    {
        var plan = VideoConvertBuilder.Build(VideoConvertPresets.ArchiveAv1, "in.mp4", "out.mkv", true);
        var args = plan.Plan!.Commands[0].Arguments;
        Assert.Contains("libsvtav1", args);
        Assert.DoesNotContain("libx265", args);
    }

    [Fact]
    public void Incompatible_container_and_codec_is_rejected()
    {
        var webm = VideoConvertPresets.YouTube1080p with { Container = VideoContainer.WebM };
        var plan = VideoConvertBuilder.Build(webm, "in.mp4", "out.webm", true);
        Assert.False(plan.Ok);
        Assert.Contains("WebM", plan.Error, StringComparison.Ordinal);
    }

    [Fact]
    public void WhatsApp_preset_calculates_openh264_bitrate()
    {
        var plan = VideoCompressBuilder.Build(VideoCompressPresets.WhatsAppDiscord25, "in.mp4", "out.mp4", 60, true, "NUL", "pass", null);
        Assert.True(plan.Ok, plan.Error);
        Assert.Single(plan.Plan!.Commands);
        var bitrate = BitrateCalculator.Plan(25, 60, 96);
        Assert.Contains(bitrate.VideoKilobitsPerSecond.ToString(CultureInfo.InvariantCulture) + "k", plan.Plan.Commands[0].Arguments);
        Assert.Contains("libopenh264", plan.Plan.Commands[0].Arguments);
    }

    [Fact]
    public void Email_preset_is_two_pass_vp9()
    {
        var plan = VideoCompressBuilder.Build(VideoCompressPresets.Email10, "in.mp4", "out.webm", 30, true, "NUL", "passlog", "/tmp");
        Assert.Equal(2, plan.Plan!.Commands.Count);
        Assert.Contains("libvpx-vp9", plan.Plan.Commands[0].Arguments);
        Assert.Contains("1", plan.Plan.Commands[0].Arguments);
        Assert.Contains("2", plan.Plan.Commands[1].Arguments);
        Assert.Contains("libopus", plan.Plan.Commands[1].Arguments);
    }

    [Fact]
    public void Lossless_trim_copies_and_frame_accurate_reencodes_vp9()
    {
        var lossless = TrimMergeBuilder.BuildTrim(new TrimSettings
        {
            Mode = TrimMode.Lossless,
            Start = TimeSpan.FromSeconds(1),
            End = TimeSpan.FromSeconds(3),
        }, "in.mkv", "out.mkv");
        Assert.Contains("copy", lossless.Plan!.Commands[0].Arguments);

        var accurate = TrimMergeBuilder.BuildTrim(new TrimSettings
        {
            Mode = TrimMode.FrameAccurate,
            Start = TimeSpan.FromSeconds(10),
            End = TimeSpan.FromSeconds(12),
        }, "in.mp4", "out.mkv");
        var args = accurate.Plan!.Commands[0].Arguments;
        Assert.Contains("libvpx-vp9", args);
        Assert.Contains(TimeCodes.Format(TimeSpan.FromSeconds(8)), args);
        Assert.False(TrimMergeBuilder.BuildTrim(new TrimSettings { Start = TimeSpan.FromSeconds(4), End = TimeSpan.FromSeconds(1) }, "a.mp4", "b.mp4").Ok);
    }

    [Fact]
    public void Concat_list_escapes_quotes_and_backslashes()
    {
        var list = TrimMergeBuilder.BuildConcatList([@"C:\Clip's\A.mp4"]);
        Assert.Contains(@"file 'C:/Clip'\''s/A.mp4'", list, StringComparison.Ordinal);
        var merge = TrimMergeBuilder.BuildMerge(new MergeSettings { Mode = MergeMode.Lossless }, "list.txt", "out.mkv");
        Assert.Contains("concat", merge.Plan!.Commands[0].Arguments);
        Assert.Contains("copy", merge.Plan.Commands[0].Arguments);
    }

    [Fact]
    public void Audio_presets_pick_the_right_encoders()
    {
        Assert.Contains("libmp3lame", AudioCommandBuilder.Build(AudioPresets.Music320, "a.wav", "a.mp3").Plan!.Commands[0].Arguments);
        Assert.Contains("320k", AudioCommandBuilder.Build(AudioPresets.Music320, "a.wav", "a.mp3").Plan!.Commands[0].Arguments);
        Assert.Contains("flac", AudioCommandBuilder.Build(AudioPresets.Flac, "a.wav", "a.flac").Plan!.Commands[0].Arguments);
        Assert.Contains("pcm_s16le", AudioCommandBuilder.Build(AudioPresets.Wav, "a.mp3", "a.wav").Plan!.Commands[0].Arguments);
        Assert.Contains("aac", AudioCommandBuilder.Build(AudioPresets.VoiceM4a96, "a.wav", "a.m4a").Plan!.Commands[0].Arguments);
        Assert.False(AudioCommandBuilder.Build(AudioPresets.Standard192 with { BitrateKbps = 8 }, "a.wav", "a.mp3").Ok);
    }

    [Fact]
    public void Gif_filter_uses_a_palette_and_rejects_bad_fps()
    {
        var plan = GifCommandBuilder.Build(GifPresets.Chat with { Start = TimeSpan.FromSeconds(1), End = TimeSpan.FromSeconds(3) }, "a.mp4", "a.gif");
        var filter = Assert.Single(plan.Plan!.Commands[0].Arguments, arg => arg.Contains("palettegen", StringComparison.Ordinal));
        Assert.Contains("paletteuse", filter, StringComparison.Ordinal);
        Assert.Contains("fps=10", filter, StringComparison.Ordinal);
        Assert.Contains("scale=480", filter, StringComparison.Ordinal);
        Assert.False(GifCommandBuilder.Build(GifPresets.Chat with { Fps = 0 }, "a.mp4", "a.gif").Ok);
    }

    [Fact]
    public void Subtitle_paths_are_escaped_for_the_filtergraph()
    {
        Assert.Equal(@"C\:/Videos/A\,B.srt", SubtitleCommandBuilder.EscapeFilterPath(@"C:\Videos\A,B.srt"));
        var plan = SubtitleCommandBuilder.BuildBurn(SubtitlePresets.BurnLarge, "v.mp4", @"C:\A.srt", "out.webm");
        var filter = Assert.Single(plan.Plan!.Commands[0].Arguments, arg => arg.StartsWith("subtitles=", StringComparison.Ordinal));
        Assert.Contains("FontSize=36", filter, StringComparison.Ordinal);
        Assert.Contains("libvpx-vp9", plan.Plan.Commands[0].Arguments);
        Assert.False(SubtitleCommandBuilder.BuildBurn(SubtitlePresets.BurnDefault with { FontName = "Ari'al" }, "v.mp4", "a.srt", "o.webm").Ok);
        Assert.Contains("0:s:1", SubtitleCommandBuilder.BuildExtract("v.mkv", "o.srt", 1).Plan!.Commands[0].Arguments);
    }

    [Fact]
    public void Metadata_strip_command_drops_container_tags()
    {
        var args = MetadataCommandBuilder.BuildStrip("in.mp4", "out.mp4").Plan!.Commands[0].Arguments;
        Assert.Contains("-map_metadata", args);
        Assert.Contains("-1", args);
        Assert.Contains("copy", args);
    }

    [Fact]
    public void Probe_parser_reads_streams_tags_and_frame_rate()
    {
        const string json = """
        {
          "format": { "format_name": "mov,mp4", "duration": "12.5", "size": "1000", "bit_rate": "64000", "tags": { "title": "Hello", "location": "secret" } },
          "streams": [
            { "codec_type": "video", "codec_name": "h264", "width": 1920, "height": 1080, "avg_frame_rate": "30000/1001" },
            { "codec_type": "audio", "codec_name": "aac", "channels": 2, "sample_rate": "48000" },
            { "codec_type": "subtitle", "codec_name": "subrip", "tags": { "language": "eng" } }
          ]
        }
        """;
        var info = ProbeParser.Parse("clip.mp4", json);
        Assert.Equal("h264", info.VideoCodec);
        Assert.Equal(1920, info.Width);
        Assert.Equal(29.97, info.FrameRate!.Value, 2);
        Assert.True(info.HasGps);
        Assert.Single(info.Subtitles);
        Assert.True(ProbeParser.IsTextSubtitle("subrip"));
        Assert.False(ProbeParser.IsTextSubtitle("hdmv_pgs_subtitle"));
        var report = MediaInfoFormatter.Format(info);
        Assert.Contains("1920×1080", report, StringComparison.Ordinal);
        Assert.Contains("Hello", report, StringComparison.Ordinal);
    }

    [Fact]
    public void Progress_parser_treats_out_time_ms_as_microseconds()
    {
        Assert.True(FfmpegProgressParser.TryGetFraction("out_time_ms=2500000", 5, out var fraction));
        Assert.Equal(0.5, fraction, 3);
        Assert.True(FfmpegProgressParser.IsEnd("progress=end"));
        Assert.Equal("FFmpeg failed: Invalid data found", FfmpegErrorFormatter.ToUserMessage(1, "frame=1\nInvalid data found\n"));
    }

    [Fact]
    public void Locator_prefers_the_app_directory_over_path()
    {
        var root = Directory.CreateTempSubdirectory("atlas-ff-").FullName;
        try
        {
            var app = Path.Combine(root, "app");
            var pathDir = Path.Combine(root, "path");
            Directory.CreateDirectory(app);
            Directory.CreateDirectory(pathDir);
            File.WriteAllText(Path.Combine(app, "ffmpeg.exe"), "a");
            File.WriteAllText(Path.Combine(app, "ffprobe.exe"), "b");
            File.WriteAllText(Path.Combine(pathDir, "ffmpeg.exe"), "c");
            File.WriteAllText(Path.Combine(pathDir, "ffprobe.exe"), "d");
            var found = FfmpegLocator.Locate(new FfmpegLocateQuery(app, Path.Combine(root, "missing"), pathDir, ".exe"));
            Assert.Equal(Path.GetFullPath(Path.Combine(app, "ffmpeg.exe")), found!.FfmpegPath);
        }
        finally
        {
            OutputPaths.DeleteQuiet(root);
        }
    }

    [Fact]
    public void Installer_extracts_nested_ffmpeg_tools_and_rejects_a_partial_archive()
    {
        var root = Directory.CreateTempSubdirectory("atlas-zip-").FullName;
        try
        {
            var zip = Path.Combine(root, "ffmpeg.zip");
            using (var archive = ZipFile.Open(zip, ZipArchiveMode.Create))
            {
                WriteEntry(archive, "build/bin/ffmpeg.exe", "ff");
                WriteEntry(archive, "build/bin/ffprobe.exe", "fp");
                WriteEntry(archive, "../escaped.exe", "nope");
            }

            var dest = Path.Combine(root, "install");
            var location = FfmpegInstaller.InstallFromZip(zip, dest);
            Assert.Equal("ff", File.ReadAllText(location.FfmpegPath));
            Assert.Equal("fp", File.ReadAllText(location.FfprobePath));
            Assert.False(File.Exists(Path.Combine(root, "escaped.exe")));

            var bad = Path.Combine(root, "bad.zip");
            using (var archive = ZipFile.Open(bad, ZipArchiveMode.Create))
            {
                WriteEntry(archive, "ffmpeg.exe", "only");
            }

            Assert.Throws<InvalidDataException>(() => FfmpegInstaller.InstallFromZip(bad, Path.Combine(root, "bad-out")));
        }
        finally
        {
            OutputPaths.DeleteQuiet(root);
        }
    }

    [Fact]
    public void Ffmpeg_download_urls_are_lgpl_builds()
    {
        Assert.All(FfmpegReleaseSources.WindowsZipUrls, url =>
        {
            Assert.Contains("-lgpl", url.AbsoluteUri, StringComparison.OrdinalIgnoreCase);
            Assert.DoesNotContain("-gpl.zip", url.AbsoluteUri, StringComparison.OrdinalIgnoreCase);
            Assert.StartsWith("https://", url.AbsoluteUri, StringComparison.Ordinal);
        });
        Assert.Equal("1.0.0", AppInfo.Version);
    }

    [Fact]
    public void Image_geometry_keeps_aspect_and_does_not_upscale()
    {
        Assert.Equal((1000, 500), ImageGeometry.Fit(4000, 2000, 1000, 1000));
        Assert.Equal((800, 400), ImageGeometry.Fit(4000, 2000, 800, null));
        Assert.Equal((50, 40), ImageGeometry.Fit(50, 40, 500, 500));
    }

    [Fact]
    public void Image_conversion_covers_every_format_and_strips_exif()
    {
        var root = Directory.CreateTempSubdirectory("atlas-img-").FullName;
        try
        {
            var source = Path.Combine(root, "photo.png");
            WriteSample(source, 64, 48, withExif: true);
            foreach (var format in new[] { ImageFormatKind.Jpeg, ImageFormatKind.Webp, ImageFormatKind.Bmp, ImageFormatKind.Tiff, ImageFormatKind.Ico, ImageFormatKind.Png })
            {
                var result = ImageEngine.Render(source, root, new ImageJobSettings { Format = format, Quality = 80, MaxWidth = format == ImageFormatKind.Ico ? 32 : null, MaxHeight = format == ImageFormatKind.Ico ? 32 : null }, "_converted", CancellationToken.None);
                Assert.True(result.Success, result.Message);
                var info = ImageEngine.Inspect(result.OutputPath);
                Assert.False(info.HasExif);
                Assert.False(info.HasGps);
                if (format == ImageFormatKind.Ico)
                {
                    var header = File.ReadAllBytes(result.OutputPath).Take(4).ToArray();
                    Assert.Equal(new byte[] { 0, 0, 1, 0 }, header);
                    Assert.True(info.Width <= 32);
                }
            }

            var stripped = ImageEngine.Strip(source, root, CancellationToken.None);
            Assert.True(stripped.Success, stripped.Message);
            Assert.DoesNotContain("SecretCameraXYZ", Encoding.ASCII.GetString(File.ReadAllBytes(stripped.OutputPath)), StringComparison.Ordinal);
            using var original = Image.Load<Rgba32>(source);
            using var clean = Image.Load<Rgba32>(stripped.OutputPath);
            Assert.Equal(original.Width, clean.Width);
            Assert.Equal(original[0, 0], clean[0, 0]);
        }
        finally
        {
            OutputPaths.DeleteQuiet(root);
        }
    }

    [Fact]
    public void Image_compressor_respects_max_edge_quality_and_target_bytes()
    {
        var root = Directory.CreateTempSubdirectory("atlas-compress-").FullName;
        try
        {
            var source = Path.Combine(root, "noise.png");
            WriteNoise(source, 400, 300);
            var web = ImageEngine.Render(source, root, ImagePresets.WebPCompress, "_compressed", CancellationToken.None);
            Assert.True(web.Success, web.Message);
            var info = ImageEngine.Inspect(web.OutputPath);
            Assert.True(info.Width <= 1920);
            Assert.False(info.HasExif);

            var high = ImageEngine.Render(source, root, new ImageJobSettings { Format = ImageFormatKind.Jpeg, Quality = 95 }, "_q", CancellationToken.None);
            var low = ImageEngine.Render(source, root, new ImageJobSettings { Format = ImageFormatKind.Jpeg, Quality = 10 }, "_q", CancellationToken.None);
            Assert.True(new FileInfo(low.OutputPath).Length < new FileInfo(high.OutputPath).Length);

            var budget = ImageEngine.Render(source, root, new ImageJobSettings { Format = ImageFormatKind.Jpeg, Quality = 85, TargetKilobytes = 20, MaxWidth = 400, MaxHeight = 400 }, "_budget", CancellationToken.None);
            Assert.True(budget.Success, budget.Message);
            Assert.True(new FileInfo(budget.OutputPath).Length <= 20 * 1024);

            var impossible = ImageEngine.Render(source, root, new ImageJobSettings { Format = ImageFormatKind.Jpeg, Quality = 5, TargetKilobytes = 0 }, "_bad", CancellationToken.None);
            Assert.True(impossible.Success);
            var tiny = ImageEngine.Render(source, root, new ImageJobSettings { Format = ImageFormatKind.Bmp, TargetKilobytes = 1 }, "_tiny", CancellationToken.None);
            Assert.False(tiny.Success);
            Assert.Contains("Could not reach", tiny.Message, StringComparison.Ordinal);
        }
        finally
        {
            OutputPaths.DeleteQuiet(root);
        }
    }

    private static void WriteEntry(ZipArchive archive, string name, string content)
    {
        var entry = archive.CreateEntry(name);
        using var stream = entry.Open();
        var bytes = Encoding.UTF8.GetBytes(content);
        stream.Write(bytes);
    }

    private static void WriteSample(string path, int width, int height, bool withExif)
    {
        using var image = new Image<Rgba32>(width, height);
        image.ProcessPixelRows(accessor =>
        {
            var row = accessor.GetRowSpan(0);
            for (var x = 0; x < row.Length; x++)
            {
                row[x] = new Rgba32((byte)x, 20, 200, 255);
            }
        });
        if (withExif)
        {
            image.Metadata.ExifProfile = new SixLabors.ImageSharp.Metadata.Profiles.Exif.ExifProfile();
            image.Metadata.ExifProfile.SetValue(SixLabors.ImageSharp.Metadata.Profiles.Exif.ExifTag.Make, "SecretCameraXYZ");
            image.Metadata.ExifProfile.SetValue(SixLabors.ImageSharp.Metadata.Profiles.Exif.ExifTag.GPSLatitudeRef, "N");
        }

        image.SaveAsPng(path);
    }

    private static void WriteNoise(string path, int width, int height)
    {
        var random = new Random(7);
        using var image = new Image<Rgba32>(width, height);
        image.ProcessPixelRows(accessor =>
        {
            for (var y = 0; y < accessor.Height; y++)
            {
                var row = accessor.GetRowSpan(y);
                for (var x = 0; x < row.Length; x++)
                {
                    row[x] = new Rgba32((byte)random.Next(256), (byte)random.Next(256), (byte)random.Next(256));
                }
            }
        });
        image.SaveAsPng(path);
    }
}
