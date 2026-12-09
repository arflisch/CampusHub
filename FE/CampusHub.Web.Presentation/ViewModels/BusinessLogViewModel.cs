using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Dev4u.CampusHub.Web.Presentation.Errors;
using Dev4u.CampusHub.Web.Presentation.Models;
using Dev4u.CampusHub.Web.Presentation.Mvvm;
using Dev4u.CampusHub.Web.Presentation.Services;

namespace Dev4u.CampusHub.Web.Presentation.ViewModels;

/// <summary>
/// The business log for administrators: what happened in the services (enrollments confirmed, rejected, cancelled;
/// courses published, cancelled), newest first. The period and the service are asked to the server; the levels, the
/// text search and the property filters are done by the log view itself. While <see cref="IsLive"/>, new entries are
/// asked every <see cref="LiveInterval"/> and appended (the view follows them, or counts them while you read).
/// </summary>
[System.Diagnostics.CodeAnalysis.SuppressMessage("Design", "CA1001:Types that own disposable fields should be disposable",
    Justification = "Disposed in Deactivate. ViewModels are not IDisposable on purpose: the DI container would keep every transient disposable alive until the app closes.")]
public sealed partial class BusinessLogViewModel : ViewModelBase
{
    private readonly IBusinessLogService _log;
    private readonly TimeProvider _time;
    private CancellationTokenSource? _live;

    public static readonly TimeSpan LiveInterval = TimeSpan.FromSeconds(10);

    public BusinessLogViewModel(IBusinessLogService log, TimeProvider time)
    {
        _log = log;
        _time = time;
        Entries = [];
        Services = [];
    }

    /// <summary>Oldest first, as a log reads (the page follows the newest line).</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsEmpty))]
    public partial IReadOnlyList<BusinessLogItem> Entries { get; private set; }

    /// <summary>The services seen in the log, for the service filter.</summary>
    [ObservableProperty]
    public partial IReadOnlyList<string> Services { get; private set; }

    [ObservableProperty]
    public partial BusinessLogPeriod Period { get; set; } = BusinessLogPeriod.LastDay;

    /// <summary>Null for every service.</summary>
    [ObservableProperty]
    public partial string? Service { get; set; }

    /// <summary>New entries are appended as the services write them (true).</summary>
    [ObservableProperty]
    public partial bool IsLive { get; set; } = true;

    public bool IsEmpty => Entries.Count == 0;

    /// <summary>The live loop, while it runs (tests).</summary>
    internal Task? LiveTask { get; private set; }

    public override async Task InitializeAsync(CancellationToken cancellationToken)
    {
        await LoadCommand.ExecuteAsync(null);
        EnsureLive();
    }

    public override void Deactivate()
    {
        LoadCommand.Cancel();
        StopLive();
    }

    partial void OnIsLiveChanged(bool value)
    {
        if (value) EnsureLive();
        else StopLive();
    }

    partial void OnPeriodChanged(BusinessLogPeriod value) => _ = LoadCommand.ExecuteAsync(null);

    partial void OnServiceChanged(string? value) => _ = LoadCommand.ExecuteAsync(null);

    [RelayCommand]
    private async Task LoadAsync(CancellationToken cancellationToken)
    {
        ErrorMessage = null;
        var from = _time.GetUtcNow() - Period switch
        {
            BusinessLogPeriod.LastWeek => TimeSpan.FromDays(7),
            BusinessLogPeriod.LastMonth => TimeSpan.FromDays(30),
            _ => TimeSpan.FromDays(1),
        };
        var result = await _log.ListAsync(from, Service, cancellationToken);
        if (result.IsFailed)
        {
            ShowErrors(result.Errors);
            return;
        }

        Entries = [.. result.Value.OrderBy(e => e.Time)];
        if (Service is null)
        {
            Services = [.. Entries.Select(e => e.Service).OfType<string>().Distinct().Order(StringComparer.Ordinal)];
        }
    }

    private void EnsureLive()
    {
        if (!IsLive || LiveTask is { IsCompleted: false })
        {
            return;
        }

        _live?.Dispose();
        _live = new CancellationTokenSource();
        LiveTask = FollowAsync(_live.Token);
    }

    private void StopLive()
    {
        _live?.Cancel();
        _live?.Dispose();
        _live = null;
    }

    /// <summary>Asks for what was written since the newest entry and appends it; a failed tick is retried at the next one.</summary>
    private async Task FollowAsync(CancellationToken cancellationToken)
    {
        try
        {
            using var timer = new PeriodicTimer(LiveInterval, _time);
            while (await timer.WaitForNextTickAsync(cancellationToken))
            {
                if (LoadCommand.IsRunning)
                {
                    continue; // a full reload is on its way
                }

                var newest = Entries.Count > 0 ? Entries[^1].Time : _time.GetUtcNow() - LiveInterval;
                var result = await _log.ListAsync(newest, Service, cancellationToken);
                if (result.IsFailed)
                {
                    if (result.Errors.AreTransient())
                    {
                        continue;
                    }

                    ShowErrors(result.Errors);
                    return;
                }

                // "from" is inclusive: entries at the newest time already shown come back, skip them.
                var known = Entries.Where(e => e.Time == newest).ToHashSet();
                var added = result.Value.Where(e => e.Time >= newest && !known.Contains(e)).OrderBy(e => e.Time).ToList();
                if (added.Count == 0)
                {
                    continue;
                }

                Entries = [.. Entries, .. added];
                foreach (var service in added.Select(e => e.Service).OfType<string>().Where(s => !Services.Contains(s)).Distinct())
                {
                    Services = [.. Services.Append(service).Order(StringComparer.Ordinal)];
                }
            }
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            // The page was left or live was switched off.
        }
    }
}
