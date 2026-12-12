using AtlasMediaStudio.Core;
using AtlasMediaStudio.Core.Media;
using AtlasMediaStudio.Services;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;

namespace AtlasMediaStudio.ViewModels;

public partial class ShellViewModel : ObservableObject
{
    private readonly FfmpegDownloadService _downloader = new();

    public ShellViewModel(FfmpegRuntime runtime, IUserDialogs dialogs, bool dark)
    {
        Runtime = runtime;
        IsDark = dark;
        VideoConvert = new VideoConvertViewModel(runtime, dialogs);
        VideoCompress = new VideoCompressViewModel(runtime, dialogs);
        TrimMerge = new TrimMergeViewModel(runtime, dialogs);
        AudioExtract = new AudioExtractViewModel(runtime, dialogs);
        AudioConvert = new AudioConvertViewModel(runtime, dialogs);
        Gif = new GifViewModel(runtime, dialogs);
        ImageConvert = new ImageConvertViewModel(runtime, dialogs);
        ImageCompress = new ImageCompressViewModel(runtime, dialogs);
        Subtitles = new SubtitleViewModel(runtime, dialogs);
        MediaInfo = new MediaInfoViewModel(runtime, dialogs);
        Current = VideoConvert;
    }

    public FfmpegRuntime Runtime { get; }
    public string VersionLine => AppInfo.VersionLine;
    public VideoConvertViewModel VideoConvert { get; }
    public VideoCompressViewModel VideoCompress { get; }
    public TrimMergeViewModel TrimMerge { get; }
    public AudioExtractViewModel AudioExtract { get; }
    public AudioConvertViewModel AudioConvert { get; }
    public GifViewModel Gif { get; }
    public ImageConvertViewModel ImageConvert { get; }
    public ImageCompressViewModel ImageCompress { get; }
    public SubtitleViewModel Subtitles { get; }
    public MediaInfoViewModel MediaInfo { get; }

    [ObservableProperty] private object current;
    [ObservableProperty] private bool isDark = true;
    [ObservableProperty] private bool isDownloading;
    [ObservableProperty] private double downloadProgress;

    public string ThemeLabel => IsDark ? "Light mode" : "Dark mode";

    [RelayCommand]
    private void SelectTool(object? tool)
    {
        if (tool is not null)
        {
            Current = tool;
        }
    }

    [RelayCommand]
    private void ToggleTheme()
    {
        IsDark = !IsDark;
        ThemeManager.Apply(IsDark);
        ThemeSettings.Save(IsDark);
        OnPropertyChanged(nameof(ThemeLabel));
    }

    [RelayCommand]
    private void RecheckFfmpeg() => Runtime.Refresh();

    [RelayCommand(IncludeCancelCommand = true)]
    private async Task DownloadFfmpegAsync(CancellationToken cancellationToken)
    {
        IsDownloading = true;
        DownloadProgress = 0;
        try
        {
            var progress = new Progress<JobUpdate>(update =>
            {
                DownloadProgress = update.Percent;
                Runtime.Status = update.Message;
            });
            var location = await _downloader.DownloadAsync(progress, cancellationToken).ConfigureAwait(true);
            Runtime.Apply(location);
        }
        catch (OperationCanceledException)
        {
            Runtime.Status = "Download cancelled.";
        }
        catch (Exception ex)
        {
            Runtime.Status = ex.Message;
        }
        finally
        {
            IsDownloading = false;
        }
    }
}
