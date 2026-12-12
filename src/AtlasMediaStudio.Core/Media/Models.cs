namespace AtlasMediaStudio.Core.Media;

public enum VideoContainer
{
    Mp4,
    Mkv,
    Avi,
    Mov,
    WebM,
}

public enum VideoCodecChoice
{
    /// <summary>OpenH264. The LGPL FFmpeg build does not include x264.</summary>
    H264,
    Vp9,
    /// <summary>SVT-AV1. Replaces GPL HEVC.</summary>
    Av1,
    Mpeg4,
}

public enum AudioFormatKind
{
    Mp3,
    Wav,
    Flac,
    M4a,
    Ogg,
    Aac,
}

public enum ImageFormatKind
{
    Png,
    Jpeg,
    Webp,
    Bmp,
    Tiff,
    Ico,
}

public enum TrimMode
{
    Lossless,
    FrameAccurate,
}

public enum MergeMode
{
    Lossless,
    Reencode,
}

public static class MediaFormatNames
{
    public static string VideoExtension(VideoContainer container) => container switch
    {
        VideoContainer.Mp4 => ".mp4",
        VideoContainer.Mkv => ".mkv",
        VideoContainer.Avi => ".avi",
        VideoContainer.Mov => ".mov",
        VideoContainer.WebM => ".webm",
        _ => ".mp4",
    };

    public static string CompressExtension(VideoCodecChoice codec) => codec switch
    {
        VideoCodecChoice.H264 => ".mp4",
        VideoCodecChoice.Vp9 => ".webm",
        VideoCodecChoice.Av1 => ".mkv",
        VideoCodecChoice.Mpeg4 => ".avi",
        _ => ".mp4",
    };

    public static VideoContainer CompressContainer(VideoCodecChoice codec) => codec switch
    {
        VideoCodecChoice.Vp9 => VideoContainer.WebM,
        VideoCodecChoice.Av1 => VideoContainer.Mkv,
        VideoCodecChoice.Mpeg4 => VideoContainer.Avi,
        _ => VideoContainer.Mp4,
    };

    public static string AudioExtension(AudioFormatKind format) => format switch
    {
        AudioFormatKind.Mp3 => ".mp3",
        AudioFormatKind.Wav => ".wav",
        AudioFormatKind.Flac => ".flac",
        AudioFormatKind.M4a => ".m4a",
        AudioFormatKind.Ogg => ".ogg",
        AudioFormatKind.Aac => ".aac",
        _ => ".audio",
    };

    public static string ImageExtension(ImageFormatKind format) => format switch
    {
        ImageFormatKind.Png => ".png",
        ImageFormatKind.Jpeg => ".jpg",
        ImageFormatKind.Webp => ".webp",
        ImageFormatKind.Bmp => ".bmp",
        ImageFormatKind.Tiff => ".tiff",
        ImageFormatKind.Ico => ".ico",
        _ => ".img",
    };

    public static bool IsLossyAudio(AudioFormatKind format) =>
        format is AudioFormatKind.Mp3 or AudioFormatKind.M4a or AudioFormatKind.Aac or AudioFormatKind.Ogg;
}

public static class MediaExtensions
{
    public static readonly HashSet<string> Video = new(StringComparer.OrdinalIgnoreCase)
    {
        ".mp4", ".m4v", ".mkv", ".avi", ".mov", ".webm", ".wmv", ".flv", ".mpeg", ".mpg", ".ts", ".m2ts",
    };

    public static readonly HashSet<string> Audio = new(StringComparer.OrdinalIgnoreCase)
    {
        ".mp3", ".wav", ".wave", ".flac", ".ogg", ".oga", ".aac", ".m4a", ".wma", ".opus",
    };

    public static readonly HashSet<string> Image = new(StringComparer.OrdinalIgnoreCase)
    {
        ".png", ".jpg", ".jpeg", ".webp", ".bmp", ".tif", ".tiff", ".ico", ".gif",
    };

    public static readonly HashSet<string> Subtitle = new(StringComparer.OrdinalIgnoreCase)
    {
        ".srt", ".ass", ".ssa", ".vtt",
    };

    public static bool IsImage(string path) => Image.Contains(Path.GetExtension(path));

    public static bool IsVideo(string path) => Video.Contains(Path.GetExtension(path));

    public static bool IsAudio(string path) => Audio.Contains(Path.GetExtension(path));

    public static HashSet<string> Combine(params IEnumerable<string>[] sets)
    {
        var all = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var set in sets)
        {
            all.UnionWith(set);
        }

        return all;
    }
}

public static class FileFilters
{
    public const string Video = "Video|*.mp4;*.m4v;*.mkv;*.avi;*.mov;*.webm;*.wmv;*.flv;*.mpeg;*.mpg;*.ts;*.m2ts|All files|*.*";
    public const string Audio = "Audio|*.mp3;*.wav;*.flac;*.ogg;*.aac;*.m4a;*.wma;*.opus|All files|*.*";
    public const string Image = "Images|*.png;*.jpg;*.jpeg;*.webp;*.bmp;*.tif;*.tiff;*.ico;*.gif|All files|*.*";
    public const string Subtitle = "Subtitles|*.srt;*.ass;*.ssa;*.vtt|All files|*.*";
    public const string AnyMedia = "Media|*.mp4;*.mkv;*.avi;*.mov;*.webm;*.mp3;*.wav;*.flac;*.m4a;*.aac;*.ogg;*.png;*.jpg;*.jpeg;*.webp;*.bmp;*.tif;*.tiff;*.ico|All files|*.*";
}

public sealed record VideoConvertSettings
{
    public string Id { get; init; } = "custom";
    public string Label { get; init; } = "Custom";
    public string Description { get; init; } = "";
    public VideoContainer Container { get; init; } = VideoContainer.Mp4;
    public VideoCodecChoice Codec { get; init; } = VideoCodecChoice.H264;
    public int Crf { get; init; } = 32;
    /// <summary>Required for OpenH264, which has no CRF mode. Kilobits per second.</summary>
    public int? VideoBitrateKbps { get; init; }
    public string EncoderPreset { get; init; } = "medium";
    public int? MaxWidth { get; init; }
    public int? MaxHeight { get; init; }
    public int AudioBitrateKbps { get; init; } = 160;
    public bool FastStart { get; init; } = true;
    public bool Stereo { get; init; } = true;
}

public static class VideoConvertPresets
{
    public static VideoConvertSettings YouTube1080p { get; } = new()
    {
        Id = "youtube-1080p",
        Label = "YouTube 1080p",
        Description = "H.264 MP4 (OpenH264) fitted inside 1920×1080 at YouTube's 8 Mbps ladder, AAC 192 kbps, faststart.",
        Container = VideoContainer.Mp4,
        Codec = VideoCodecChoice.H264,
        VideoBitrateKbps = 8000,
        MaxWidth = 1920,
        MaxHeight = 1080,
        AudioBitrateKbps = 192,
        FastStart = true,
        Stereo = true,
    };

    public static VideoConvertSettings YouTube720p { get; } = new()
    {
        Id = "youtube-720p",
        Label = "YouTube 720p",
        Description = "H.264 MP4 (OpenH264) fitted inside 1280×720 at 5 Mbps, AAC 160 kbps, faststart.",
        Container = VideoContainer.Mp4,
        Codec = VideoCodecChoice.H264,
        VideoBitrateKbps = 5000,
        MaxWidth = 1280,
        MaxHeight = 720,
        AudioBitrateKbps = 160,
        FastStart = true,
        Stereo = true,
    };

    public static VideoConvertSettings WebOptimized { get; } = new()
    {
        Id = "web-mp4",
        Label = "Web-optimized MP4",
        Description = "H.264 MP4 (OpenH264) at 2.5 Mbps, AAC 128 kbps, faststart, capped at 1080p.",
        Container = VideoContainer.Mp4,
        Codec = VideoCodecChoice.H264,
        VideoBitrateKbps = 2500,
        MaxWidth = 1920,
        MaxHeight = 1080,
        AudioBitrateKbps = 128,
        FastStart = true,
        Stereo = true,
    };

    public static VideoConvertSettings ArchiveAv1 { get; } = new()
    {
        Id = "archive-av1",
        Label = "Archive AV1",
        Description = "SVT-AV1 in MKV, CRF 30, original resolution. The LGPL build has no HEVC encoder.",
        Container = VideoContainer.Mkv,
        Codec = VideoCodecChoice.Av1,
        Crf = 30,
        AudioBitrateKbps = 192,
        FastStart = false,
        Stereo = false,
    };

    public static VideoConvertSettings Discord720p { get; } = new()
    {
        Id = "discord-720p",
        Label = "Discord-ready 720p",
        Description = "720p H.264 MP4 (OpenH264) at 2 Mbps for chat. For a hard 25 MB cap, use Video Compressor.",
        Container = VideoContainer.Mp4,
        Codec = VideoCodecChoice.H264,
        VideoBitrateKbps = 2000,
        MaxWidth = 1280,
        MaxHeight = 720,
        AudioBitrateKbps = 128,
        FastStart = true,
        Stereo = true,
    };

    public static IReadOnlyList<VideoConvertSettings> All { get; } =
    [
        YouTube1080p,
        YouTube720p,
        WebOptimized,
        ArchiveAv1,
        Discord720p,
    ];
}

public sealed record VideoCompressSettings
{
    public string Id { get; init; } = "balanced";
    public string Label { get; init; } = "Balanced";
    public string Description { get; init; } = "";
    public bool UseTargetSize { get; init; }
    public double TargetMegabytes { get; init; } = 25;
    public VideoCodecChoice Codec { get; init; } = VideoCodecChoice.Vp9;
    public int Crf { get; init; } = 32;
    public string EncoderPreset { get; init; } = "medium";
    public int AudioBitrateKbps { get; init; } = 128;
    public int? MaxWidth { get; init; }
    public int? MaxHeight { get; init; }
}

public static class VideoCompressPresets
{
    public static VideoCompressSettings WhatsAppDiscord25 { get; } = new()
    {
        Id = "whatsapp-discord-25",
        Label = "WhatsApp / Discord 25 MB",
        Description = "H.264 MP4 (OpenH264) sized to 25 MB, 720p max, AAC 96 kbps. Bitrate is calculated from the duration.",
        UseTargetSize = true,
        TargetMegabytes = 25,
        Codec = VideoCodecChoice.H264,
        EncoderPreset = "faster",
        AudioBitrateKbps = 96,
        MaxWidth = 1280,
        MaxHeight = 720,
    };

    public static VideoCompressSettings Email10 { get; } = new()
    {
        Id = "email-10",
        Label = "Email 10 MB",
        Description = "Two-pass VP9 WebM aimed at 10 MB, 480p max, Opus 64 kbps.",
        UseTargetSize = true,
        TargetMegabytes = 10,
        Codec = VideoCodecChoice.Vp9,
        EncoderPreset = "faster",
        AudioBitrateKbps = 64,
        MaxWidth = 854,
        MaxHeight = 480,
    };

    public static VideoCompressSettings Small { get; } = new()
    {
        Id = "small",
        Label = "Small",
        Description = "VP9 WebM CRF 42. Smaller file, visible compression.",
        UseTargetSize = false,
        Codec = VideoCodecChoice.Vp9,
        Crf = 42,
        EncoderPreset = "medium",
        AudioBitrateKbps = 96,
    };

    public static VideoCompressSettings Balanced { get; } = new()
    {
        Id = "balanced",
        Label = "Balanced",
        Description = "VP9 WebM CRF 32. Everyday quality and size.",
        UseTargetSize = false,
        Codec = VideoCodecChoice.Vp9,
        Crf = 32,
        EncoderPreset = "medium",
        AudioBitrateKbps = 128,
    };

    public static VideoCompressSettings HighQuality { get; } = new()
    {
        Id = "high",
        Label = "High Quality",
        Description = "VP9 WebM CRF 24. Visually strong, larger file.",
        UseTargetSize = false,
        Codec = VideoCodecChoice.Vp9,
        Crf = 24,
        EncoderPreset = "medium",
        AudioBitrateKbps = 192,
    };

    public static IReadOnlyList<VideoCompressSettings> All { get; } =
    [
        WhatsAppDiscord25,
        Email10,
        Small,
        Balanced,
        HighQuality,
    ];
}

public sealed record TrimSettings
{
    public TrimMode Mode { get; init; } = TrimMode.Lossless;
    public TimeSpan Start { get; init; }
    public TimeSpan End { get; init; }
}

public sealed record MergeSettings
{
    public MergeMode Mode { get; init; } = MergeMode.Lossless;
}

public sealed record AudioSettings
{
    public string Id { get; init; } = "mp3-192";
    public string Label { get; init; } = "Standard MP3";
    public string Description { get; init; } = "";
    public AudioFormatKind Format { get; init; } = AudioFormatKind.Mp3;
    public int BitrateKbps { get; init; } = 192;
}

public static class AudioPresets
{
    public static AudioSettings Music320 { get; } = new()
    {
        Id = "mp3-320",
        Label = "Music MP3 320",
        Description = "320 kbps MP3 for music.",
        Format = AudioFormatKind.Mp3,
        BitrateKbps = 320,
    };

    public static AudioSettings Standard192 { get; } = new()
    {
        Id = "mp3-192",
        Label = "Standard MP3 192",
        Description = "192 kbps MP3. A practical default.",
        Format = AudioFormatKind.Mp3,
        BitrateKbps = 192,
    };

    public static AudioSettings Podcast128 { get; } = new()
    {
        Id = "podcast-128",
        Label = "Podcast MP3 128",
        Description = "128 kbps MP3 for speech.",
        Format = AudioFormatKind.Mp3,
        BitrateKbps = 128,
    };

    public static AudioSettings VoiceM4a96 { get; } = new()
    {
        Id = "voice-m4a-96",
        Label = "Voice M4A 96",
        Description = "96 kbps AAC in an M4A file.",
        Format = AudioFormatKind.M4a,
        BitrateKbps = 96,
    };

    public static AudioSettings Flac { get; } = new()
    {
        Id = "flac",
        Label = "Lossless FLAC",
        Description = "FLAC, no bitrate setting.",
        Format = AudioFormatKind.Flac,
        BitrateKbps = 0,
    };

    public static AudioSettings Wav { get; } = new()
    {
        Id = "wav",
        Label = "Uncompressed WAV",
        Description = "16-bit PCM WAV.",
        Format = AudioFormatKind.Wav,
        BitrateKbps = 0,
    };

    public static IReadOnlyList<AudioSettings> All { get; } =
    [
        Music320,
        Standard192,
        Podcast128,
        VoiceM4a96,
        Flac,
        Wav,
    ];
}

public sealed record GifSettings
{
    public string Id { get; init; } = "chat";
    public string Label { get; init; } = "Chat GIF";
    public string Description { get; init; } = "";
    public TimeSpan? Start { get; init; }
    public TimeSpan? End { get; init; }
    public int Fps { get; init; } = 10;
    public int Width { get; init; } = 480;
    public bool LoopForever { get; init; } = true;
}

public static class GifPresets
{
    public static GifSettings Chat { get; } = new()
    {
        Id = "chat",
        Label = "Chat GIF",
        Description = "10 fps, 480 px wide, palette-optimized, loops forever.",
        Fps = 10,
        Width = 480,
        LoopForever = true,
    };

    public static GifSettings Small { get; } = new()
    {
        Id = "small",
        Label = "Small share",
        Description = "8 fps, 320 px wide. Compact enough to drop into chat.",
        Fps = 8,
        Width = 320,
        LoopForever = true,
    };

    public static GifSettings Smooth { get; } = new()
    {
        Id = "smooth",
        Label = "Smooth",
        Description = "15 fps, 640 px wide, palette-optimized.",
        Fps = 15,
        Width = 640,
        LoopForever = true,
    };

    public static IReadOnlyList<GifSettings> All { get; } = [Chat, Small, Smooth];
}

public sealed record ImageJobSettings
{
    public string Id { get; init; } = "custom";
    public string Label { get; init; } = "Custom";
    public string Description { get; init; } = "";
    public ImageFormatKind Format { get; init; } = ImageFormatKind.Webp;
    public int Quality { get; init; } = 80;
    public int? MaxWidth { get; init; }
    public int? MaxHeight { get; init; }
    public int? TargetKilobytes { get; init; }
    public bool Lossless { get; init; }
}

public static class ImagePresets
{
    public static ImageJobSettings WebP { get; } = new()
    {
        Id = "webp-web",
        Label = "Web-optimized WebP",
        Description = "WebP quality 80. EXIF and GPS are removed.",
        Format = ImageFormatKind.Webp,
        Quality = 80,
    };

    public static ImageJobSettings WebJpeg { get; } = new()
    {
        Id = "jpeg-web",
        Label = "Web JPEG",
        Description = "JPEG quality 82. EXIF and GPS are removed.",
        Format = ImageFormatKind.Jpeg,
        Quality = 82,
    };

    public static ImageJobSettings PngLossless { get; } = new()
    {
        Id = "png-lossless",
        Label = "Lossless PNG",
        Description = "PNG, pixel-preserving, metadata removed.",
        Format = ImageFormatKind.Png,
        Lossless = true,
        Quality = 100,
    };

    public static ImageJobSettings Icon { get; } = new()
    {
        Id = "ico",
        Label = "Icon ICO",
        Description = "ICO, fitted inside 256×256, metadata removed.",
        Format = ImageFormatKind.Ico,
        MaxWidth = 256,
        MaxHeight = 256,
    };

    public static IReadOnlyList<ImageJobSettings> Convert { get; } = [WebP, WebJpeg, PngLossless, Icon];

    public static ImageJobSettings WebPCompress { get; } = new()
    {
        Id = "webp-web",
        Label = "Web-optimized WebP",
        Description = "WebP quality 78, max 1920 px, metadata removed.",
        Format = ImageFormatKind.Webp,
        Quality = 78,
        MaxWidth = 1920,
        MaxHeight = 1920,
    };

    public static ImageJobSettings SocialJpeg { get; } = new()
    {
        Id = "social-jpeg",
        Label = "Social JPEG",
        Description = "JPEG quality 85, max 2048 px, metadata removed.",
        Format = ImageFormatKind.Jpeg,
        Quality = 85,
        MaxWidth = 2048,
        MaxHeight = 2048,
    };

    public static ImageJobSettings Target200 { get; } = new()
    {
        Id = "target-200",
        Label = "Target 200 KB",
        Description = "JPEG aimed at 200 KB, starting from a 1920 px cap.",
        Format = ImageFormatKind.Jpeg,
        Quality = 85,
        MaxWidth = 1920,
        MaxHeight = 1920,
        TargetKilobytes = 200,
    };

    public static ImageJobSettings Thumbnail { get; } = new()
    {
        Id = "thumbnail",
        Label = "Thumbnail",
        Description = "JPEG quality 75, max 480 px.",
        Format = ImageFormatKind.Jpeg,
        Quality = 75,
        MaxWidth = 480,
        MaxHeight = 480,
    };

    public static IReadOnlyList<ImageJobSettings> Compress { get; } = [WebPCompress, SocialJpeg, Target200, Thumbnail];
}

public sealed record SubtitleBurnSettings
{
    public string Id { get; init; } = "burn-default";
    public string Label { get; init; } = "Burn subtitles";
    public string Description { get; init; } = "";
    public int FontSize { get; init; } = 22;
    public string FontName { get; init; } = "Arial";
}

public sealed record SubtitleExtractSettings
{
    public string Id { get; init; } = "extract-first";
    public string Label { get; init; } = "Extract first track";
    public string Description { get; init; } = "";
    public bool AllTracks { get; init; }
    public int TrackIndex { get; init; }
}

public static class SubtitlePresets
{
    public static SubtitleBurnSettings BurnDefault { get; } = new()
    {
        Id = "burn-default",
        Label = "Burn subtitles",
        Description = "Renders the SRT into the picture and saves a VP9 WebM. The original is not modified.",
        FontSize = 22,
        FontName = "Arial",
    };

    public static SubtitleBurnSettings BurnLarge { get; } = new()
    {
        Id = "burn-large",
        Label = "Burn large text",
        Description = "Same burn, with a 36 px font.",
        FontSize = 36,
        FontName = "Arial",
    };

    public static SubtitleExtractSettings ExtractFirst { get; } = new()
    {
        Id = "extract-first",
        Label = "Extract first track",
        Description = "Saves the first embedded text subtitle track as SRT.",
        AllTracks = false,
        TrackIndex = 0,
    };

    public static SubtitleExtractSettings ExtractAll { get; } = new()
    {
        Id = "extract-all",
        Label = "Extract all tracks",
        Description = "Saves every embedded text subtitle track as its own SRT.",
        AllTracks = true,
        TrackIndex = 0,
    };
}

public sealed record SubtitleTrack(int Ordinal, int StreamIndex, string Codec, string? Language);

public sealed record MetadataTag(string Key, string Value);

public sealed record MediaInfo
{
    public string Path { get; init; } = "";
    public string Kind { get; init; } = "Unknown";
    public string? Container { get; init; }
    public double? DurationSeconds { get; init; }
    public long? SizeBytes { get; init; }
    public long? Bitrate { get; init; }
    public int? Width { get; init; }
    public int? Height { get; init; }
    public double? FrameRate { get; init; }
    public string? VideoCodec { get; init; }
    public string? AudioCodec { get; init; }
    public int? AudioChannels { get; init; }
    public int? SampleRate { get; init; }
    public IReadOnlyList<SubtitleTrack> Subtitles { get; init; } = [];
    public IReadOnlyList<MetadataTag> Tags { get; init; } = [];
    public bool HasExif { get; init; }
    public bool HasGps { get; init; }
    public string? CameraMake { get; init; }
    public string? Error { get; init; }

    public bool HasVideo => VideoCodec is not null || Width is not null;
    public bool HasAudio => AudioCodec is not null;

    public static MediaInfo Failed(string path, string error) => new()
    {
        Path = path,
        Kind = "Unknown",
        Error = error,
    };
}

public readonly record struct JobUpdate(double Percent, string Message);

public sealed record OperationResult(bool Success, string SourcePath, string OutputPath, string Message)
{
    public static OperationResult Ok(string source, string output, string message) => new(true, source, output, message);

    public static OperationResult Fail(string source, string message) => new(false, source, "", message);
}

public sealed record BatchResult(IReadOnlyList<OperationResult> Items)
{
    public int Succeeded => Items.Count(item => item.Success);

    public int Failed => Items.Count - Succeeded;

    public string Summary
    {
        get
        {
            if (Items.Count == 0)
            {
                return "Nothing was processed.";
            }

            if (Failed == 0)
            {
                return Succeeded == 1
                    ? Items[0].Message
                    : $"Finished {Succeeded} files.";
            }

            var first = Items.First(item => !item.Success);
            var name = string.IsNullOrWhiteSpace(first.SourcePath) ? "a file" : Path.GetFileName(first.SourcePath);
            if (Succeeded == 0 && Failed == 1)
            {
                return string.IsNullOrWhiteSpace(name) || name == "a file"
                    ? first.Message
                    : $"{name}: {first.Message}";
            }

            return $"Finished {Succeeded} of {Items.Count}. {Failed} failed — {name}: {first.Message}";
        }
    }
}

public readonly record struct IntakeItem(string Path, bool Accepted, string? Reason);
