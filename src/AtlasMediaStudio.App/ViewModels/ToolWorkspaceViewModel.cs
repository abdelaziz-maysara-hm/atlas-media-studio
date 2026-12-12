using System.Collections.ObjectModel;
using System.IO;
using System.Windows;
using AtlasMediaStudio.Core.Execution;
using AtlasMediaStudio.Core.Ffmpeg;
using AtlasMediaStudio.Core.Media;
using AtlasMediaStudio.Services;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;

namespace AtlasMediaStudio.ViewModels;

public partial class PresetItem : ObservableObject
{
    public required string Id { get; init; }
    public required string Label { get; init; }
    public required string Description { get; init; }
    [ObservableProperty] private bool isSelected;
}

public partial class QueueEntry : ObservableObject
{
    public QueueEntry(string path) => Path = path;
    public string Path { get; }
    public string Name => System.IO.Path.GetFileName(Path);
    [ObservableProperty] private string state = "Pending";
    [ObservableProperty] private string detail = "";
}

public partial class FfmpegRuntime : ObservableObject
{
    [ObservableProperty] private string? ffmpegPath;
    [ObservableProperty] private string? ffprobePath;
    [ObservableProperty] private string status = "Checking FFmpeg…";
    [ObservableProperty] private bool isAvailable;

    public StudioEngine? CreateEngine() =>
        IsAvailable && FfmpegPath is not null && FfprobePath is not null
            ? new StudioEngine(FfmpegPath, FfprobePath)
            : null;

    public void Refresh() => Apply(FfmpegLocator.LocateDefault());

    public void Apply(FfmpegLocation? location)
    {
        FfmpegPath = location?.FfmpegPath;
        FfprobePath = location?.FfprobePath;
        IsAvailable = location is not null;
        Status = location is null ? "FFmpeg not found" : "FFmpeg ready";
    }
}

public abstract partial class ToolWorkspaceViewModel : ObservableObject
{
    private int _applyDepth;

    protected ToolWorkspaceViewModel(FfmpegRuntime runtime, IUserDialogs dialogs, string title, string description, string dropHint, string browseFilter, string startLabel)
    {
        Runtime = runtime;
        Dialogs = dialogs;
        Title = title;
        Description = description;
        DropHint = dropHint;
        BrowseFilter = browseFilter;
        StartLabel = startLabel;
        Queue.CollectionChanged += (_, _) => StartCommand.NotifyCanExecuteChanged();
    }

    protected FfmpegRuntime Runtime { get; }
    protected IUserDialogs Dialogs { get; }
    public string Title { get; }
    public string Description { get; }
    public string DropHint { get; }
    public string BrowseFilter { get; }
    public string StartLabel { get; }
    public ObservableCollection<PresetItem> Presets { get; } = [];
    public ObservableCollection<QueueEntry> Queue { get; } = [];
    public bool CanReorder { get; protected init; }

    [ObservableProperty] private double progress;
    [ObservableProperty] private string status = "Ready.";
    [ObservableProperty] private bool statusIsError;
    [ObservableProperty] private bool isBusy;
    [ObservableProperty] private string? outputDirectory;
    [ObservableProperty] private string outputLocationText = "Output: AtlasMediaStudio folder next to each file";
    [ObservableProperty] private string? activePresetId;
    [ObservableProperty] private string presetDescription = "";

    protected abstract IReadOnlySet<string> AcceptedExtensions { get; }

    protected void UsePresets(IEnumerable<(string Id, string Label, string Description)> presets, string selectedId)
    {
        Presets.Clear();
        foreach (var preset in presets)
        {
            Presets.Add(new PresetItem { Id = preset.Id, Label = preset.Label, Description = preset.Description });
        }

        ApplyPreset(selectedId);
    }

    protected void ApplyValues(Action apply)
    {
        _applyDepth++;
        try
        {
            apply();
        }
        finally
        {
            _applyDepth--;
        }
    }

    protected void MarkCustom()
    {
        if (_applyDepth > 0)
        {
            return;
        }

        ActivePresetId = null;
        foreach (var preset in Presets)
        {
            preset.IsSelected = false;
        }

        PresetDescription = "Custom settings.";
    }

    protected abstract void OnPresetApplied(string id);

    protected abstract Task<BatchResult> ExecuteAsync(IReadOnlyList<string> files, IProgress<JobUpdate> progress, Action<string, string, string?> onFile, CancellationToken cancellationToken);

    protected StudioEngine RequireEngine() =>
        Runtime.CreateEngine()
        ?? throw new InvalidOperationException("FFmpeg was not found. Use Download FFmpeg in the sidebar, or install FFmpeg and add it to PATH.");

    [RelayCommand]
    private void ApplyPreset(string? id)
    {
        if (string.IsNullOrWhiteSpace(id))
        {
            return;
        }

        _applyDepth++;
        try
        {
            ActivePresetId = id;
            foreach (var preset in Presets)
            {
                preset.IsSelected = preset.Id == id;
            }

            PresetDescription = Presets.FirstOrDefault(preset => preset.Id == id)?.Description ?? "";
            OnPresetApplied(id);
        }
        finally
        {
            _applyDepth--;
        }
    }

    [RelayCommand]
    private void AddFiles(string[]? paths)
    {
        if (paths is null || IsBusy)
        {
            return;
        }

        var intake = FileIntake.Collect(paths, AcceptedExtensions);
        var added = 0;
        var skipped = 0;
        foreach (var item in intake)
        {
            if (!item.Accepted)
            {
                skipped++;
                continue;
            }

            if (Queue.Any(entry => string.Equals(entry.Path, item.Path, StringComparison.OrdinalIgnoreCase)))
            {
                continue;
            }

            Queue.Add(new QueueEntry(item.Path));
            added++;
        }

        StatusIsError = added == 0 && skipped > 0;
        Status = (added, skipped) switch
        {
            (0, > 0) => "Those files are not supported by this tool.",
            (> 0, > 0) => $"Added {added} file{(added == 1 ? "" : "s")}. Skipped {skipped} unsupported.",
            (> 0, _) => $"Added {added} file{(added == 1 ? "" : "s")}.",
            _ => Status,
        };
    }

    [RelayCommand]
    private void Browse()
    {
        var files = Dialogs.PickOpenFiles(Title, BrowseFilter);
        if (files is { Length: > 0 })
        {
            AddFiles(files);
        }
    }

    [RelayCommand]
    private void Remove(QueueEntry? entry)
    {
        if (entry is null || IsBusy)
        {
            return;
        }

        Queue.Remove(entry);
    }

    [RelayCommand]
    private void Clear()
    {
        if (IsBusy)
        {
            return;
        }

        Queue.Clear();
        Progress = 0;
        Status = "Ready.";
        StatusIsError = false;
    }

    [RelayCommand]
    private void MoveUp(QueueEntry? entry) => Move(entry, -1);

    [RelayCommand]
    private void MoveDown(QueueEntry? entry) => Move(entry, 1);

    [RelayCommand]
    private void ChooseOutput()
    {
        var folder = Dialogs.PickFolder("Choose output folder");
        if (string.IsNullOrWhiteSpace(folder))
        {
            return;
        }

        OutputDirectory = folder;
        OutputLocationText = "Output: " + folder;
    }

    private bool CanStart() => !IsBusy && Queue.Count > 0;

    [RelayCommand(CanExecute = nameof(CanStart), IncludeCancelCommand = true)]
    private async Task StartAsync(CancellationToken cancellationToken)
    {
        IsBusy = true;
        StatusIsError = false;
        Progress = 0;
        Status = "Starting…";
        foreach (var entry in Queue)
        {
            entry.State = "Pending";
            entry.Detail = "";
        }

        try
        {
            var progress = new Progress<JobUpdate>(update =>
            {
                Progress = Math.Clamp(update.Percent, 0, 100);
                if (!string.IsNullOrWhiteSpace(update.Message))
                {
                    Status = update.Message;
                }
            });
            var files = Queue.Select(entry => entry.Path).ToList();
            var result = await ExecuteAsync(files, progress, (path, phase, detail) => Ui(() =>
            {
                var entry = Queue.FirstOrDefault(item => string.Equals(item.Path, path, StringComparison.OrdinalIgnoreCase));
                if (entry is null)
                {
                    return;
                }

                entry.State = phase;
                entry.Detail = detail ?? "";
            }), cancellationToken).ConfigureAwait(true);

            Progress = 100;
            Status = result.Summary;
            StatusIsError = result.Failed > 0;
            var saved = result.Items.FirstOrDefault(item => item.Success && !string.IsNullOrWhiteSpace(item.OutputPath));
            if (saved is not null)
            {
                var directory = Path.GetDirectoryName(saved.OutputPath);
                if (!string.IsNullOrWhiteSpace(directory))
                {
                    OutputDirectory = directory;
                }
            }
        }
        catch (OperationCanceledException)
        {
            Status = "Cancelled.";
            StatusIsError = false;
            foreach (var entry in Queue.Where(item => item.State == "Running"))
            {
                entry.State = "Cancelled";
            }
        }
        catch (Exception ex)
        {
            Status = ex.Message;
            StatusIsError = true;
        }
        finally
        {
            IsBusy = false;
            StartCommand.NotifyCanExecuteChanged();
            OpenOutputCommand.NotifyCanExecuteChanged();
        }
    }

    partial void OnIsBusyChanged(bool value) => StartCommand.NotifyCanExecuteChanged();

    partial void OnOutputDirectoryChanged(string? value) => OpenOutputCommand.NotifyCanExecuteChanged();

    private bool CanOpenOutput() => !string.IsNullOrWhiteSpace(OutputDirectory) && Directory.Exists(OutputDirectory);

    [RelayCommand(CanExecute = nameof(CanOpenOutput))]
    private void OpenOutput()
    {
        if (OutputDirectory is not null)
        {
            Dialogs.OpenFolder(OutputDirectory);
        }
    }

    private void Move(QueueEntry? entry, int delta)
    {
        if (entry is null || IsBusy)
        {
            return;
        }

        var index = Queue.IndexOf(entry);
        var next = index + delta;
        if (index < 0 || next < 0 || next >= Queue.Count)
        {
            return;
        }

        Queue.Move(index, next);
    }

    private static void Ui(Action action)
    {
        var dispatcher = Application.Current?.Dispatcher;
        if (dispatcher is null || dispatcher.CheckAccess())
        {
            action();
        }
        else
        {
            dispatcher.Invoke(action);
        }
    }
}
