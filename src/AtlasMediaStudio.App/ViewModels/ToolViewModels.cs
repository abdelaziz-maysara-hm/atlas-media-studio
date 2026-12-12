using System.IO;
using AtlasMediaStudio.Core.Execution;
using AtlasMediaStudio.Core.Imaging;
using AtlasMediaStudio.Core.Media;
using AtlasMediaStudio.Services;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;

namespace AtlasMediaStudio.ViewModels;

public sealed record Choice<T>(T Value, string Label);

public partial class VideoConvertViewModel : ToolWorkspaceViewModel
{
    public VideoConvertViewModel(FfmpegRuntime runtime, IUserDialogs dialogs)
        : base(runtime, dialogs, "Video Format Converter", "Convert MP4, MKV, AVI, MOV, and WebM. H.264 uses OpenH264 from the LGPL FFmpeg build. AV1 and VP9 are the high-efficiency choices.", "Drop videos here", FileFilters.Video, "Convert")
    {
        UsePresets(VideoConvertPresets.All.Select(preset => (preset.Id, preset.Label, preset.Description)), VideoConvertPresets.YouTube1080p.Id);
    }

    public IReadOnlyList<Choice<VideoContainer>> Containers { get; } =
    [
        new(VideoContainer.Mp4, "MP4"),
        new(VideoContainer.Mkv, "MKV"),
        new(VideoContainer.Avi, "AVI"),
        new(VideoContainer.Mov, "MOV"),
        new(VideoContainer.WebM, "WebM"),
    ];

    public IReadOnlyList<Choice<VideoCodecChoice>> Codecs { get; } =
    [
        new(VideoCodecChoice.H264, "H.264 (OpenH264)"),
        new(VideoCodecChoice.Vp9, "VP9"),
        new(VideoCodecChoice.Av1, "AV1 (SVT)"),
        new(VideoCodecChoice.Mpeg4, "MPEG-4"),
    ];

    public IReadOnlyList<int> AudioRates { get; } = [96, 128, 160, 192, 256, 320];

    [ObservableProperty] private VideoContainer container = VideoContainer.Mp4;
    [ObservableProperty] private VideoCodecChoice codec = VideoCodecChoice.H264;
    [ObservableProperty] private int videoBitrateKbps = 8000;
    [ObservableProperty] private int crf = 32;
    [ObservableProperty] private int audioBitrateKbps = 192;

    protected override IReadOnlySet<string> AcceptedExtensions => MediaExtensions.Video;

    protected override void OnPresetApplied(string id)
    {
        var preset = VideoConvertPresets.All.First(item => item.Id == id);
        ApplyValues(() =>
        {
            Container = preset.Container;
            Codec = preset.Codec;
            VideoBitrateKbps = preset.VideoBitrateKbps ?? VideoBitrateKbps;
            Crf = preset.Crf;
            AudioBitrateKbps = preset.AudioBitrateKbps;
        });
    }

    partial void OnContainerChanged(VideoContainer value) => MarkCustom();
    partial void OnCodecChanged(VideoCodecChoice value) => MarkCustom();
    partial void OnVideoBitrateKbpsChanged(int value) => MarkCustom();
    partial void OnCrfChanged(int value) => MarkCustom();
    partial void OnAudioBitrateKbpsChanged(int value) => MarkCustom();

    protected override Task<BatchResult> ExecuteAsync(IReadOnlyList<string> files, IProgress<JobUpdate> progress, Action<string, string, string?> onFile, CancellationToken cancellationToken)
    {
        var settings = new VideoConvertSettings
        {
            Container = Container,
            Codec = Codec,
            VideoBitrateKbps = Codec == VideoCodecChoice.H264 ? VideoBitrateKbps : null,
            Crf = Crf,
            AudioBitrateKbps = AudioBitrateKbps,
            MaxWidth = ActivePresetId is null ? null : VideoConvertPresets.All.FirstOrDefault(item => item.Id == ActivePresetId)?.MaxWidth,
            MaxHeight = ActivePresetId is null ? null : VideoConvertPresets.All.FirstOrDefault(item => item.Id == ActivePresetId)?.MaxHeight,
            FastStart = Container is VideoContainer.Mp4 or VideoContainer.Mov,
            Stereo = true,
        };
        return RequireEngine().ConvertVideosAsync(files, settings, OutputDirectory, progress, onFile, cancellationToken);
    }
}

public partial class VideoCompressViewModel : ToolWorkspaceViewModel
{
    public VideoCompressViewModel(FfmpegRuntime runtime, IUserDialogs dialogs)
        : base(runtime, dialogs, "Video Compressor", "Hit a file size or pick a VP9 quality preset. WhatsApp / Discord uses calculated H.264 bitrate. Email uses two-pass VP9.", "Drop videos here", FileFilters.Video, "Compress")
    {
        UsePresets(VideoCompressPresets.All.Select(preset => (preset.Id, preset.Label, preset.Description)), VideoCompressPresets.WhatsAppDiscord25.Id);
    }

    public IReadOnlyList<int> AudioRates { get; } = [64, 96, 128, 160, 192];

    [ObservableProperty] private bool useTargetSize = true;
    [ObservableProperty] private string targetMegabytes = "25";
    [ObservableProperty] private int audioBitrateKbps = 96;
    [ObservableProperty] private VideoCodecChoice codec = VideoCodecChoice.H264;
    [ObservableProperty] private int crf = 32;
    private int? _maxWidth = 1280;
    private int? _maxHeight = 720;

    protected override IReadOnlySet<string> AcceptedExtensions => MediaExtensions.Video;

    protected override void OnPresetApplied(string id)
    {
        var preset = VideoCompressPresets.All.First(item => item.Id == id);
        ApplyValues(() =>
        {
            UseTargetSize = preset.UseTargetSize;
            TargetMegabytes = preset.TargetMegabytes.ToString(System.Globalization.CultureInfo.InvariantCulture);
            AudioBitrateKbps = preset.AudioBitrateKbps;
            Codec = preset.Codec;
            Crf = preset.Crf;
            _maxWidth = preset.MaxWidth;
            _maxHeight = preset.MaxHeight;
        });
    }

    partial void OnUseTargetSizeChanged(bool value) => MarkCustom();
    partial void OnTargetMegabytesChanged(string value) => MarkCustom();
    partial void OnAudioBitrateKbpsChanged(int value) => MarkCustom();
    partial void OnCodecChanged(VideoCodecChoice value) => MarkCustom();
    partial void OnCrfChanged(int value) => MarkCustom();

    protected override Task<BatchResult> ExecuteAsync(IReadOnlyList<string> files, IProgress<JobUpdate> progress, Action<string, string, string?> onFile, CancellationToken cancellationToken)
    {
        if (UseTargetSize && !NumberText.TryParseDouble(TargetMegabytes, out var megabytes))
        {
            throw new InvalidOperationException("Enter a target size in megabytes, such as 25.");
        }

        var settings = new VideoCompressSettings
        {
            UseTargetSize = UseTargetSize,
            TargetMegabytes = UseTargetSize && NumberText.TryParseDouble(TargetMegabytes, out var size) ? size : 25,
            Codec = Codec,
            Crf = Crf,
            AudioBitrateKbps = AudioBitrateKbps,
            MaxWidth = _maxWidth,
            MaxHeight = _maxHeight,
        };
        return RequireEngine().CompressVideosAsync(files, settings, OutputDirectory, progress, onFile, cancellationToken);
    }
}

public partial class TrimMergeViewModel : ToolWorkspaceViewModel
{
    private bool _merge;

    public TrimMergeViewModel(FfmpegRuntime runtime, IUserDialogs dialogs)
        : base(runtime, dialogs, "Video Trimmer & Merger", "Lossless Trim cuts on keyframes without re-encoding. Frame-accurate re-encodes the selection with VP9. Merge keeps clip order.", "Drop videos here", FileFilters.Video, "Run")
    {
        CanReorder = true;
        UsePresets(
        [
            ("lossless-trim", "Lossless Trim", "Stream-copy the selection. The cut lands on the nearest keyframe and the picture is not re-encoded."),
            ("frame-accurate", "Frame-accurate", "Re-encode the exact range as VP9 in MKV."),
            ("lossless-merge", "Lossless Merge", "Join clips with matching codecs into an MKV. Order is the queue order."),
            ("compatible-merge", "Compatible Merge", "Re-encode the clips to MPEG-4 MP4 so mismatched sources still join."),
        ], "lossless-trim");
    }

    [ObservableProperty] private string startText = "00:00:00.000";
    [ObservableProperty] private string endText = "00:00:10.000";
    [ObservableProperty] private bool showTrimTimes = true;

    protected override IReadOnlySet<string> AcceptedExtensions => MediaExtensions.Video;

    protected override void OnPresetApplied(string id)
    {
        _merge = id is "lossless-merge" or "compatible-merge";
        ShowTrimTimes = !_merge;
    }

    partial void OnStartTextChanged(string value) => MarkCustom();
    partial void OnEndTextChanged(string value) => MarkCustom();

    protected override async Task<BatchResult> ExecuteAsync(IReadOnlyList<string> files, IProgress<JobUpdate> progress, Action<string, string, string?> onFile, CancellationToken cancellationToken)
    {
        var engine = RequireEngine();
        if (_merge)
        {
            if (files.Count < 2)
            {
                throw new InvalidOperationException("Add at least two clips to merge.");
            }

            foreach (var file in files)
            {
                onFile(file, "Running", null);
            }

            var merged = await engine.MergeAsync(files, new MergeSettings
            {
                Mode = ActivePresetId == "compatible-merge" ? MergeMode.Reencode : MergeMode.Lossless,
            }, OutputDirectory, progress, cancellationToken).ConfigureAwait(false);
            foreach (var file in files)
            {
                onFile(file, merged.Success ? "Done" : "Failed", merged.Message);
            }

            return new BatchResult([merged]);
        }

        if (!TimeCodes.TryParse(StartText, out var start) || !TimeCodes.TryParse(EndText, out var end))
        {
            throw new InvalidOperationException("Enter start and end as ss, mm:ss, or hh:mm:ss.mmm.");
        }

        return await engine.TrimAsync(files, new TrimSettings
        {
            Mode = ActivePresetId == "frame-accurate" ? TrimMode.FrameAccurate : TrimMode.Lossless,
            Start = start,
            End = end,
        }, OutputDirectory, progress, onFile, cancellationToken).ConfigureAwait(false);
    }
}

public partial class AudioExtractViewModel : ToolWorkspaceViewModel
{
    public AudioExtractViewModel(FfmpegRuntime runtime, IUserDialogs dialogs)
        : base(runtime, dialogs, "Audio Extractor", "Pull the audio track out of a video as MP3, WAV, FLAC, or M4A.", "Drop videos here", FileFilters.Video, "Extract")
    {
        UsePresets(AudioPresets.All.Select(preset => (preset.Id, preset.Label, preset.Description)), AudioPresets.Standard192.Id);
    }

    public IReadOnlyList<Choice<AudioFormatKind>> Formats { get; } =
    [
        new(AudioFormatKind.Mp3, "MP3"),
        new(AudioFormatKind.Wav, "WAV"),
        new(AudioFormatKind.Flac, "FLAC"),
        new(AudioFormatKind.M4a, "M4A"),
        new(AudioFormatKind.Ogg, "OGG"),
        new(AudioFormatKind.Aac, "AAC"),
    ];

    public IReadOnlyList<int> Bitrates { get; } = [96, 128, 192, 256, 320];
    [ObservableProperty] private AudioFormatKind format = AudioFormatKind.Mp3;
    [ObservableProperty] private int bitrate = 192;
    public bool BitrateEnabled => MediaFormatNames.IsLossyAudio(Format);

    protected override IReadOnlySet<string> AcceptedExtensions => MediaExtensions.Video;

    protected override void OnPresetApplied(string id)
    {
        var preset = AudioPresets.All.First(item => item.Id == id);
        ApplyValues(() =>
        {
            Format = preset.Format;
            Bitrate = preset.BitrateKbps > 0 ? preset.BitrateKbps : 192;
            OnPropertyChanged(nameof(BitrateEnabled));
        });
    }

    partial void OnFormatChanged(AudioFormatKind value)
    {
        OnPropertyChanged(nameof(BitrateEnabled));
        MarkCustom();
    }

    partial void OnBitrateChanged(int value) => MarkCustom();

    protected override Task<BatchResult> ExecuteAsync(IReadOnlyList<string> files, IProgress<JobUpdate> progress, Action<string, string, string?> onFile, CancellationToken cancellationToken) =>
        RequireEngine().ExtractAudioAsync(files, new AudioSettings { Format = Format, BitrateKbps = Bitrate }, OutputDirectory, progress, onFile, cancellationToken);
}

public partial class AudioConvertViewModel : ToolWorkspaceViewModel
{
    public AudioConvertViewModel(FfmpegRuntime runtime, IUserDialogs dialogs)
        : base(runtime, dialogs, "Audio Format Converter", "Batch-convert MP3, WAV, FLAC, OGG, AAC, and M4A.", "Drop audio files here", FileFilters.Audio, "Convert")
    {
        UsePresets(AudioPresets.All.Select(preset => (preset.Id, preset.Label, preset.Description)), AudioPresets.Flac.Id);
    }

    public IReadOnlyList<Choice<AudioFormatKind>> Formats { get; } =
    [
        new(AudioFormatKind.Mp3, "MP3"),
        new(AudioFormatKind.Wav, "WAV"),
        new(AudioFormatKind.Flac, "FLAC"),
        new(AudioFormatKind.M4a, "M4A"),
        new(AudioFormatKind.Ogg, "OGG"),
        new(AudioFormatKind.Aac, "AAC"),
    ];

    public IReadOnlyList<int> Bitrates { get; } = [96, 128, 192, 256, 320];
    [ObservableProperty] private AudioFormatKind format = AudioFormatKind.Flac;
    [ObservableProperty] private int bitrate = 192;
    public bool BitrateEnabled => MediaFormatNames.IsLossyAudio(Format);

    protected override IReadOnlySet<string> AcceptedExtensions => MediaExtensions.Audio;

    protected override void OnPresetApplied(string id)
    {
        var preset = AudioPresets.All.First(item => item.Id == id);
        ApplyValues(() =>
        {
            Format = preset.Format;
            Bitrate = preset.BitrateKbps > 0 ? preset.BitrateKbps : 192;
            OnPropertyChanged(nameof(BitrateEnabled));
        });
    }

    partial void OnFormatChanged(AudioFormatKind value)
    {
        OnPropertyChanged(nameof(BitrateEnabled));
        MarkCustom();
    }

    partial void OnBitrateChanged(int value) => MarkCustom();

    protected override Task<BatchResult> ExecuteAsync(IReadOnlyList<string> files, IProgress<JobUpdate> progress, Action<string, string, string?> onFile, CancellationToken cancellationToken) =>
        RequireEngine().ConvertAudioAsync(files, new AudioSettings { Format = Format, BitrateKbps = Bitrate }, OutputDirectory, progress, onFile, cancellationToken);
}

public partial class GifViewModel : ToolWorkspaceViewModel
{
    public GifViewModel(FfmpegRuntime runtime, IUserDialogs dialogs)
        : base(runtime, dialogs, "Video to GIF Maker", "Turn a clip range into a palette-optimized GIF. Set FPS, width, and optional start and end times.", "Drop a video here", FileFilters.Video, "Create GIF")
    {
        UsePresets(GifPresets.All.Select(preset => (preset.Id, preset.Label, preset.Description)), GifPresets.Chat.Id);
    }

    [ObservableProperty] private string startText = "";
    [ObservableProperty] private string endText = "";
    [ObservableProperty] private double fps = 10;
    [ObservableProperty] private double width = 480;
    [ObservableProperty] private bool loop = true;

    protected override IReadOnlySet<string> AcceptedExtensions => MediaExtensions.Video;

    protected override void OnPresetApplied(string id)
    {
        var preset = GifPresets.All.First(item => item.Id == id);
        ApplyValues(() =>
        {
            Fps = preset.Fps;
            Width = preset.Width;
            Loop = preset.LoopForever;
        });
    }

    partial void OnFpsChanged(double value) => MarkCustom();
    partial void OnWidthChanged(double value) => MarkCustom();
    partial void OnStartTextChanged(string value) => MarkCustom();
    partial void OnEndTextChanged(string value) => MarkCustom();

    protected override Task<BatchResult> ExecuteAsync(IReadOnlyList<string> files, IProgress<JobUpdate> progress, Action<string, string, string?> onFile, CancellationToken cancellationToken)
    {
        TimeSpan? start = null;
        TimeSpan? end = null;
        if (!string.IsNullOrWhiteSpace(StartText))
        {
            if (!TimeCodes.TryParse(StartText, out var parsed))
            {
                throw new InvalidOperationException("Start time is not valid.");
            }

            start = parsed;
        }

        if (!string.IsNullOrWhiteSpace(EndText))
        {
            if (!TimeCodes.TryParse(EndText, out var parsed))
            {
                throw new InvalidOperationException("End time is not valid.");
            }

            end = parsed;
        }

        var settings = new GifSettings
        {
            Start = start,
            End = end,
            Fps = (int)Math.Round(Fps),
            Width = (int)Math.Round(Width),
            LoopForever = Loop,
        };
        return RequireEngine().CreateGifsAsync(files, settings, OutputDirectory, progress, onFile, cancellationToken);
    }
}

public partial class ImageConvertViewModel : ToolWorkspaceViewModel
{
    public ImageConvertViewModel(FfmpegRuntime runtime, IUserDialogs dialogs)
        : base(runtime, dialogs, "Batch Image Converter", "Convert PNG, JPG, WebP, BMP, TIFF, and ICO. Output images are saved without EXIF or GPS.", "Drop images here", FileFilters.Image, "Convert")
    {
        UsePresets(ImagePresets.Convert.Select(preset => (preset.Id, preset.Label, preset.Description)), ImagePresets.WebP.Id);
    }

    public IReadOnlyList<Choice<ImageFormatKind>> Formats { get; } =
    [
        new(ImageFormatKind.Webp, "WebP"),
        new(ImageFormatKind.Jpeg, "JPEG"),
        new(ImageFormatKind.Png, "PNG"),
        new(ImageFormatKind.Bmp, "BMP"),
        new(ImageFormatKind.Tiff, "TIFF"),
        new(ImageFormatKind.Ico, "ICO"),
    ];

    [ObservableProperty] private ImageFormatKind format = ImageFormatKind.Webp;
    [ObservableProperty] private double quality = 80;

    protected override IReadOnlySet<string> AcceptedExtensions => MediaExtensions.Image;

    protected override void OnPresetApplied(string id)
    {
        var preset = ImagePresets.Convert.First(item => item.Id == id);
        ApplyValues(() =>
        {
            Format = preset.Format;
            Quality = preset.Quality;
        });
    }

    partial void OnFormatChanged(ImageFormatKind value) => MarkCustom();
    partial void OnQualityChanged(double value) => MarkCustom();

    protected override Task<BatchResult> ExecuteAsync(IReadOnlyList<string> files, IProgress<JobUpdate> progress, Action<string, string, string?> onFile, CancellationToken cancellationToken)
    {
        var preset = ImagePresets.Convert.FirstOrDefault(item => item.Id == ActivePresetId);
        var settings = new ImageJobSettings
        {
            Format = Format,
            Quality = (int)Math.Round(Quality),
            Lossless = Format == ImageFormatKind.Png,
            MaxWidth = preset?.MaxWidth,
            MaxHeight = preset?.MaxHeight,
        };
        return ImageEngine.RenderManyAsync(files, OutputDirectory, settings, "_converted", progress, onFile, cancellationToken);
    }
}

public partial class ImageCompressViewModel : ToolWorkspaceViewModel
{
    public ImageCompressViewModel(FfmpegRuntime runtime, IUserDialogs dialogs)
        : base(runtime, dialogs, "Batch Image Compressor & Resizer", "Resize inside a max width and height, set JPEG/WebP quality, or aim for a file size. Aspect ratio is kept. Metadata is removed.", "Drop images here", FileFilters.Image, "Compress")
    {
        UsePresets(ImagePresets.Compress.Select(preset => (preset.Id, preset.Label, preset.Description)), ImagePresets.WebPCompress.Id);
    }

    public IReadOnlyList<Choice<ImageFormatKind>> Formats { get; } =
    [
        new(ImageFormatKind.Webp, "WebP"),
        new(ImageFormatKind.Jpeg, "JPEG"),
        new(ImageFormatKind.Png, "PNG"),
    ];

    [ObservableProperty] private ImageFormatKind format = ImageFormatKind.Webp;
    [ObservableProperty] private double quality = 78;
    [ObservableProperty] private string maxWidth = "1920";
    [ObservableProperty] private string maxHeight = "1920";
    [ObservableProperty] private bool useTarget;
    [ObservableProperty] private string targetKilobytes = "200";

    protected override IReadOnlySet<string> AcceptedExtensions => MediaExtensions.Image;

    protected override void OnPresetApplied(string id)
    {
        var preset = ImagePresets.Compress.First(item => item.Id == id);
        ApplyValues(() =>
        {
            Format = preset.Format;
            Quality = preset.Quality;
            MaxWidth = preset.MaxWidth?.ToString(System.Globalization.CultureInfo.InvariantCulture) ?? "";
            MaxHeight = preset.MaxHeight?.ToString(System.Globalization.CultureInfo.InvariantCulture) ?? "";
            UseTarget = preset.TargetKilobytes is > 0;
            TargetKilobytes = preset.TargetKilobytes?.ToString(System.Globalization.CultureInfo.InvariantCulture) ?? "200";
        });
    }

    partial void OnFormatChanged(ImageFormatKind value) => MarkCustom();
    partial void OnQualityChanged(double value) => MarkCustom();
    partial void OnMaxWidthChanged(string value) => MarkCustom();
    partial void OnMaxHeightChanged(string value) => MarkCustom();
    partial void OnUseTargetChanged(bool value) => MarkCustom();
    partial void OnTargetKilobytesChanged(string value) => MarkCustom();

    protected override Task<BatchResult> ExecuteAsync(IReadOnlyList<string> files, IProgress<JobUpdate> progress, Action<string, string, string?> onFile, CancellationToken cancellationToken)
    {
        int? width = string.IsNullOrWhiteSpace(MaxWidth) ? null : NumberText.TryParseInt(MaxWidth, out var parsedWidth) ? parsedWidth : throw new InvalidOperationException("Max width must be a number, or empty for no limit.");
        int? height = string.IsNullOrWhiteSpace(MaxHeight) ? null : NumberText.TryParseInt(MaxHeight, out var parsedHeight) ? parsedHeight : throw new InvalidOperationException("Max height must be a number, or empty for no limit.");
        int? target = null;
        if (UseTarget)
        {
            if (!NumberText.TryParseInt(TargetKilobytes, out var kilobytes) || kilobytes <= 0)
            {
                throw new InvalidOperationException("Enter a target size in kilobytes, such as 200.");
            }

            target = kilobytes;
        }

        var settings = new ImageJobSettings
        {
            Format = Format,
            Quality = (int)Math.Round(Quality),
            MaxWidth = width,
            MaxHeight = height,
            TargetKilobytes = target,
        };
        return ImageEngine.RenderManyAsync(files, OutputDirectory, settings, "_compressed", progress, onFile, cancellationToken);
    }
}

public partial class SubtitleViewModel : ToolWorkspaceViewModel
{
    private bool _extract;

    public SubtitleViewModel(FfmpegRuntime runtime, IUserDialogs dialogs)
        : base(runtime, dialogs, "Subtitle Burner & Extractor", "Burn an SRT into a VP9 WebM, or extract embedded text subtitle tracks to SRT.", "Drop videos here", FileFilters.Video, "Run")
    {
        UsePresets(
        [
            (SubtitlePresets.BurnDefault.Id, SubtitlePresets.BurnDefault.Label, SubtitlePresets.BurnDefault.Description),
            (SubtitlePresets.BurnLarge.Id, SubtitlePresets.BurnLarge.Label, SubtitlePresets.BurnLarge.Description),
            (SubtitlePresets.ExtractFirst.Id, SubtitlePresets.ExtractFirst.Label, SubtitlePresets.ExtractFirst.Description),
            (SubtitlePresets.ExtractAll.Id, SubtitlePresets.ExtractAll.Label, SubtitlePresets.ExtractAll.Description),
        ], SubtitlePresets.BurnDefault.Id);
    }

    [ObservableProperty] private string subtitlePath = "";
    [ObservableProperty] private double fontSize = 22;
    [ObservableProperty] private bool showBurnOptions = true;
    [ObservableProperty] private string trackNumber = "1";

    protected override IReadOnlySet<string> AcceptedExtensions => MediaExtensions.Video;

    protected override void OnPresetApplied(string id)
    {
        _extract = id is "extract-first" or "extract-all";
        ShowBurnOptions = !_extract;
        if (id == SubtitlePresets.BurnLarge.Id)
        {
            ApplyValues(() => FontSize = 36);
        }
        else if (id == SubtitlePresets.BurnDefault.Id)
        {
            ApplyValues(() => FontSize = 22);
        }
    }

    partial void OnFontSizeChanged(double value) => MarkCustom();
    partial void OnSubtitlePathChanged(string value) => MarkCustom();

    [RelayCommand]
    private void BrowseSubtitle()
    {
        var file = Dialogs.PickFile("Choose subtitles", FileFilters.Subtitle);
        if (!string.IsNullOrWhiteSpace(file))
        {
            SubtitlePath = file;
        }
    }

    protected override Task<BatchResult> ExecuteAsync(IReadOnlyList<string> files, IProgress<JobUpdate> progress, Action<string, string, string?> onFile, CancellationToken cancellationToken)
    {
        var engine = RequireEngine();
        if (_extract)
        {
            var all = ActivePresetId == SubtitlePresets.ExtractAll.Id;
            var track = 0;
            if (!all)
            {
                if (!NumberText.TryParseInt(TrackNumber, out var number) || number < 1)
                {
                    throw new InvalidOperationException("Track number starts at 1.");
                }

                track = number - 1;
            }

            return engine.ExtractSubtitlesAsync(files, new SubtitleExtractSettings { AllTracks = all, TrackIndex = track }, OutputDirectory, progress, onFile, cancellationToken);
        }

        return engine.BurnSubtitlesAsync(files, SubtitlePath, new SubtitleBurnSettings
        {
            FontSize = (int)Math.Round(FontSize),
            FontName = "Arial",
        }, OutputDirectory, progress, onFile, cancellationToken);
    }
}

public partial class MediaInfoViewModel : ToolWorkspaceViewModel
{
    private bool _strip;

    public MediaInfoViewModel(FfmpegRuntime runtime, IUserDialogs dialogs)
        : base(runtime, dialogs, "Media Info & Metadata Stripper", "Inspect codecs, resolution, duration, and tags. Strip writes a clean copy: images lose EXIF and GPS, and video/audio containers lose tags. Bitstream captions inside H.264 are not rewritten.", "Drop video, audio, or images", FileFilters.AnyMedia, "Run")
    {
        UsePresets(
        [
            ("inspect", "Inspect", "Read codecs, size, duration, subtitles, and tags. Nothing is written."),
            ("strip", "Strip metadata", "Save a copy with container metadata and image EXIF/GPS removed."),
        ], "inspect");
    }

    [ObservableProperty] private string report = "Drop files and choose Inspect.";

    protected override IReadOnlySet<string> AcceptedExtensions { get; } = MediaExtensions.Combine(MediaExtensions.Video, MediaExtensions.Audio, MediaExtensions.Image);

    protected override void OnPresetApplied(string id) => _strip = id == "strip";

    protected override async Task<BatchResult> ExecuteAsync(IReadOnlyList<string> files, IProgress<JobUpdate> progress, Action<string, string, string?> onFile, CancellationToken cancellationToken)
    {
        if (!_strip)
        {
            var engine = Runtime.CreateEngine();
            var infos = new List<MediaInfo>();
            for (var index = 0; index < files.Count; index++)
            {
                cancellationToken.ThrowIfCancellationRequested();
                onFile(files[index], "Running", null);
                MediaInfo info;
                if (MediaExtensions.IsImage(files[index]))
                {
                    info = ImageEngine.Inspect(files[index]);
                }
                else if (engine is null)
                {
                    info = MediaInfo.Failed(files[index], "FFmpeg is required to inspect this video or audio file.");
                }
                else
                {
                    var probed = await engine.InspectAsync([files[index]], cancellationToken).ConfigureAwait(false);
                    info = probed[0];
                }

                infos.Add(info);
                onFile(files[index], info.Error is null ? "Done" : "Failed", info.Error);
                progress.Report(new JobUpdate((index + 1) * 100d / files.Count, Path.GetFileName(files[index])));
            }

            Report = MediaInfoFormatter.FormatMany(infos);
            return new BatchResult(infos.Select(info => info.Error is null
                ? OperationResult.Ok(info.Path, "", "Inspected " + Path.GetFileName(info.Path))
                : OperationResult.Fail(info.Path, info.Error)).ToList());
        }

        var videoEngine = Runtime.CreateEngine();
        return await BatchRunner.RunAsync(files, async (file, fileProgress, token) =>
        {
            if (MediaExtensions.IsImage(file))
            {
                fileProgress.Report(1);
                return ImageEngine.Strip(file, OutputDirectory, token);
            }

            if (videoEngine is null)
            {
                return OperationResult.Fail(file, "FFmpeg is required to strip metadata from video and audio.");
            }

            var batch = await videoEngine.StripMetadataAsync([file], OutputDirectory, null, null, token).ConfigureAwait(false);
            fileProgress.Report(1);
            return batch.Items[0];
        }, progress, onFile, cancellationToken).ConfigureAwait(false);
    }
}
