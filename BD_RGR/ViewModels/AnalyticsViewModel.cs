using System.ComponentModel;
using System.Globalization;
using System.Text.Json;
using System.Windows.Threading;
using BD_RGR.Models;
using BD_RGR.Services;

namespace BD_RGR.ViewModels;

public sealed class AnalyticsViewModel : ViewModel, IDisposable
{
    private static readonly Dictionary<string, (string Title, string All)> FilterTitles = new()
    {
        ["route"] = ("Route", "DashboardAllRoutes"),
        ["truck"] = ("Truck", "DashboardAllTrucks"),
        ["cargoType"] = ("CargoType", "DashboardAllCargoTypes"),
        ["garage"] = ("Garage", "DashboardAllGarages"),
        ["category"] = ("DashboardCategory", "DashboardAllCategories"),
        ["status"] = ("Status", "DashboardAllStatuses"),
        ["vehicle"] = ("Vehicle", "DashboardAllVehicles"),
        ["brigade"] = ("Brigade", "DashboardAllTeams"),
        ["component"] = ("Component", "DashboardAllComponents"),
        ["department"] = ("Department", "DashboardAllDepartments"),
        ["event"] = ("FieldHrEventType", "DashboardAllEvents"),
        ["grouping"] = ("DashboardGrouping", "DashboardByDate")
    };

    private sealed class ScreenState(DashboardLink link)
    {
        public DashboardLink Link { get; } = link;
        public DashboardRequest? Requested { get; set; }
        public DashboardRequest? Applied { get; set; }
        public DashboardResult? Result { get; set; }
        public string? Content { get; set; }
        public Dictionary<string, DashboardOption[]>? Options { get; set; }
    }

    private readonly DashboardData _data;
    private readonly Action<AuthNotice> _sessionEnded;
    private readonly Func<string, Task> _openWorkspace;
    private readonly DispatcherTimer _timer;
    private readonly DispatcherTimer _filterTimer;
    private readonly Dictionary<string, ScreenState> _screens = new();
    private ScreenState? _current;
    private CancellationTokenSource? _operation;
    private AuthNotice? _notice;
    private DateTime? _from;
    private DateTime? _to;
    private bool _invalidPeriod;
    private bool _ready;
    private bool _disposed;
    private bool _settingFilters;
    private DashboardFilter[] _filters = [];
    private DashboardGroup[] _groups = [];

    public AnalyticsViewModel(AuthApiClient api, Session session, Action<AuthNotice> sessionEnded,
        Func<string, Task> openWorkspace)
    {
        _data = new DashboardData(api, session);
        _sessionEnded = sessionEnded;
        _openWorkspace = openWorkspace;
        _timer = new DispatcherTimer(DispatcherPriority.Background) { Interval = TimeSpan.FromSeconds(5) };
        _timer.Tick += OnTick;
        _filterTimer = new DispatcherTimer(DispatcherPriority.Background) { Interval = TimeSpan.FromMilliseconds(100) };
        _filterTimer.Tick += OnFilterTick;
        Translation.Current.LanguageChanged += OnLanguageChanged;
    }

    public DashboardGroup[] Groups => _groups;
    public bool HasGroups => _groups.Length > 0;
    public DashboardFilter[] Filters => _filters;
    public DashboardFilter? HeatFilter => Filters.FirstOrDefault(filter => filter.Name == "grouping");
    public DashboardFilter? CargoTypeFilter => Filters.FirstOrDefault(filter => filter.Name == "cargoType");
    public DashboardFilter? FleetStatusFilter => Filters.FirstOrDefault(filter => filter.Name == "status");
    public DashboardFilter? MileageFilter => _current?.Link.Screen.Name == "mileage"
        ? Filters.FirstOrDefault(filter => filter.Name == "vehicle")
        : null;
    public IEnumerable<DashboardFilter> GlobalFilters => Filters.Where(filter => filter != HeatFilter && filter != CargoTypeFilter &&
        filter != FleetStatusFilter && filter != MileageFilter);
    public bool HasScreen => _current is not null;
    public bool HasPeriod => _current?.Link.Screen.HasPeriod == true;
    public string ScreenTitle => _current?.Link.Title ?? "";
    public DateTime? From
    {
        get => _from;
        set
        {
            if (Set(ref _from, value))
                QueueFilterRefresh();
        }
    }

    public DateTime? To
    {
        get => _to;
        set
        {
            if (Set(ref _to, value))
                QueueFilterRefresh();
        }
    }
    public bool IsReady { get => _ready; private set => Set(ref _ready, value); }
    public bool HasInvalidPeriod => _invalidPeriod;
    public string FilterError => _invalidPeriod ? Translation.Current["AnalyticsPeriodInvalid"] : "";

    public DashboardPlot[] Charts => _current?.Result?.Charts ?? [];
    public IEnumerable<DashboardPlot> MainCharts => MileageFilter is null && FleetStatusFilter is null && CargoTypeFilter is null
        ? Charts.Where(chart => !chart.FullWidth) : [];
    public IEnumerable<DashboardPlot> WideCharts => Charts.Where(chart => chart.FullWidth);
    public DashboardPlot? WeeklyShipments => Charts.FirstOrDefault(chart => chart.TitleKey == "DashboardWeeklyShipments");
    public DashboardPlot? CargoMass => Charts.FirstOrDefault(chart => chart.TitleKey == "DashboardMassByType");
    public bool HasFreightCharts => WeeklyShipments is not null;
    public DashboardPlot? FleetStatuses => Charts.FirstOrDefault(chart => chart.TitleKey == "DashboardStatusChart");
    public DashboardPlot? FleetByGarage => Charts.FirstOrDefault(chart => chart.TitleKey == "DashboardGarageStack");
    public bool HasFleetCharts => FleetByGarage is not null;
    public DashboardPlot? Odometer => Charts.FirstOrDefault(chart => chart.TitleKey == "DashboardOdometer");
    public DashboardPlot? MileageRanking => Charts.FirstOrDefault(chart => chart.TitleKey == "DashboardMileageRanking");
    public DashboardHeatMap? HeatMap => _current?.Result?.HeatMap;
    public bool HasHeatMap => HeatMap is not null;
    public bool HasMileageCharts => Odometer is not null;
    public string ChartScope
    {
        get
        {
            var culture = Translation.Current.Culture;
            if (_current?.Applied is { From: { } from, To: { } to })
                return $"{from.ToString("d", culture)} – {to.ToString("d", culture)}";
            return _current?.Result?.UpdatedAt.LocalDateTime.ToString("d", culture) ?? "";
        }
    }

    public string Status
    {
        get
        {
            var text = Translation.Current;
            if (_notice is { } notice)
                return notice.Field is { } field ? string.Format(text.Culture, text[notice.Key], field) : text[notice.Key];
            return _current?.Result is { } result
                ? string.Format(text.Culture, text["AnalyticsUpdated"], result.UpdatedAt.LocalDateTime.ToString("G", text.Culture))
                : "";
        }
    }

    public async Task StartAsync(string? screen = null)
    {
        if (_disposed)
            return;
        var alreadyActive = _timer.IsEnabled;
        _timer.Start();
        await LoadMenuAsync();
        if (!_timer.IsEnabled)
            return;
        if (screen is not null && _screens.TryGetValue(screen, out var selected) && selected != _current)
        {
            await OpenAsync(selected);
            return;
        }
        if (_current is { } current)
        {
            if (alreadyActive && screen is not null)
                return;
            current.Link.IsActive = true;
            if (current.Options is null)
                await OpenAsync(current);
            else
                await RefreshAsync(current, current.Requested ?? Draft());
            return;
        }

        if (_screens.Values.FirstOrDefault() is { } first)
            await OpenAsync(first);
    }

    public async Task LoadMenuAsync()
    {
        if (_disposed || _screens.Count > 0 || _operation is not null)
            return;
        await RunAsync(async token =>
        {
            var screens = await _data.ScreensAsync(token);
            token.ThrowIfCancellationRequested();
            foreach (var screen in screens)
            {
                var link = new DashboardLink(screen, async () => await _openWorkspace(screen.Name));
                _screens[screen.Name] = new(link);
            }
            BuildGroups();
            if (_screens.Count == 0)
                _notice = new("OperationDenied");
        });
    }

    public void Stop()
    {
        _timer.Stop();
        _filterTimer.Stop();
        _operation?.Cancel();
        if (_current is { } current)
            current.Link.IsActive = false;
    }

    private void QueueFilterRefresh()
    {
        if (_settingFilters || !IsReady || !_timer.IsEnabled)
            return;

        _operation?.Cancel();
        _filterTimer.Stop();
        _filterTimer.Start();
    }

    private async void OnFilterTick(object? sender, EventArgs e)
    {
        _filterTimer.Stop();
        if (_current is not { } current)
            return;
        var request = Draft();
        _invalidPeriod = HasPeriod && (request.From is not { } from || request.To is not { } to || to < from);
        ErrorChanged();
        if (!_invalidPeriod)
        {
            current.Requested = request;
            await RefreshAsync(current, request);
        }
    }

    public Task ResetAsync() => _current is { } current ? OpenAsync(current, Defaults(current.Link.Screen)) : StartAsync();

    public void Drill(string filter, string choice)
    {
        if (IsReady && Filters.FirstOrDefault(input => input.Name == filter) is { } input &&
            input.Options.FirstOrDefault(option => option.Value == choice) is { } option)
            input.Selected = option;
    }

    public void ShowFileError()
    {
        _notice = new("ExportFileError");
        Notify(nameof(Status));
    }

    private async Task OpenAsync(ScreenState state, DashboardRequest? filters = null)
    {
        _filterTimer.Stop();
        if (_current is not null)
            _current.Link.IsActive = false;
        _current = state;
        state.Link.IsActive = true;
        _invalidPeriod = false;
        var request = filters ?? state.Requested ?? Defaults(state.Link.Screen);
        SetDraft(state, request);
        Notify(nameof(HasScreen));
        Notify(nameof(HasPeriod));
        Notify(nameof(ScreenTitle));
        ErrorChanged();
        ResultChanged();

        await RunAsync(async token =>
        {
            var options = await Task.Run(() => _data.OptionsAsync(state.Link.Screen, token), token);
            token.ThrowIfCancellationRequested();
            state.Options = options;
            SetDraft(state, request);
            var initial = Draft();
            state.Requested = initial;
            await LoadAsync(state, initial, token);
        });
    }

    private Task RefreshAsync(ScreenState state, DashboardRequest request) =>
        RunAsync(token => LoadAsync(state, request, token), keepFiltersEnabled: true);

    private async Task LoadAsync(ScreenState state, DashboardRequest request, CancellationToken token)
    {
        var result = await Task.Run(() => _data.LoadAsync(state.Link.Screen.Name, request, token), token);
        token.ThrowIfCancellationRequested();
        if (state.Link.Screen.Name == "mileage" && request.Values.GetValueOrDefault("vehicle") != result.SelectedVehicle)
        {
            var options = await Task.Run(() => _data.OptionsAsync(state.Link.Screen, token), token);
            token.ThrowIfCancellationRequested();
            state.Options = options;
            _settingFilters = true;
            try
            {
                UpdateVehicles(result.SelectedVehicle);
            }
            finally
            {
                _settingFilters = false;
            }
            request.Values["vehicle"] = result.SelectedVehicle;
        }
        state.Applied = request;
        var content = JsonSerializer.Serialize(new { result.Charts, result.HeatMap });
        if (state.Content != content)
        {
            state.Content = content;
            state.Result = result;
            ResultChanged();
        }
        else if (state.Result is { } current)
            state.Result = current with { UpdatedAt = result.UpdatedAt };
        Notify(nameof(ChartScope));
    }

    private async Task RunAsync(Func<CancellationToken, Task> action, bool keepFiltersEnabled = false)
    {
        if (_disposed)
            return;
        _operation?.Cancel();
        using var operation = new CancellationTokenSource();
        _operation = operation;
        if (!keepFiltersEnabled)
            IsReady = false;
        _notice = _current?.Result is null ? new("AuthWorking") : null;
        Notify(nameof(Status));
        try
        {
            await action(operation.Token);
            if (!operation.IsCancellationRequested && _notice?.Key == "AuthWorking")
                _notice = null;
        }
        catch (OperationCanceledException) when (operation.IsCancellationRequested) { }
        catch (AuthApiException error)
        {
            if (!operation.IsCancellationRequested)
            {
                _notice = error.Notice;
                if (error.Notice.Key == "SessionExpired")
                {
                    Stop();
                    _sessionEnded(error.Notice);
                }
            }
        }
        finally
        {
            if (_operation == operation)
            {
                _operation = null;
                IsReady = true;
                Notify(nameof(Status));
            }
        }
    }

    private DashboardRequest Draft() => new(HasPeriod && From is { } from ? DateOnly.FromDateTime(from) : null,
        HasPeriod && To is { } to ? DateOnly.FromDateTime(to) : null,
        Filters.ToDictionary(filter => filter.Name, filter => filter.Value));

    private static DashboardRequest Defaults(DashboardScreen screen)
    {
        var today = DateOnly.FromDateTime(DateTime.Today);
        return new(screen.HasPeriod ? today.AddDays(-29) : null, screen.HasPeriod ? today : null,
            screen.Filters.ToDictionary(key => key, key => key == "grouping" ? "dates" : (string?)null));
    }

    private void SetDraft(ScreenState state, DashboardRequest request)
    {
        _settingFilters = true;
        try
        {
            foreach (var filter in Filters)
                filter.PropertyChanged -= FilterChanged;
            From = request.From?.ToDateTime(TimeOnly.MinValue);
            To = request.To?.ToDateTime(TimeOnly.MinValue);
            _filters = state.Link.Screen.Filters.Select(name =>
            {
                var title = FilterTitles[name];
                var useAll = name != "grouping" && !(name == "vehicle" && state.Link.Screen.Name == "mileage");
                var choices = state.Options?.GetValueOrDefault(name) ?? [];
                var input = new DashboardFilter(name, title.Title, useAll ? [new(null, title.All, true, null, null), .. choices] : choices,
                    request.Values.GetValueOrDefault(name));
                input.PropertyChanged += FilterChanged;
                return input;
            }).ToArray();
            UpdateVehicles(request.Values.GetValueOrDefault("vehicle"));
            Notify(nameof(Filters));
            Notify(nameof(HeatFilter));
            Notify(nameof(CargoTypeFilter));
            Notify(nameof(FleetStatusFilter));
            Notify(nameof(MileageFilter));
        }
        finally
        {
            _settingFilters = false;
        }
    }

    private void FilterChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (_settingFilters || e.PropertyName != nameof(DashboardFilter.Selected))
            return;
        if (sender is DashboardFilter { Name: "garage" or "category" })
            UpdateVehicles(MileageFilter?.Value);
        QueueFilterRefresh();
    }

    private void UpdateVehicles(string? selected)
    {
        if (_current is not { Link.Screen.Name: "mileage" } current ||
            Filters.FirstOrDefault(filter => filter.Name == "vehicle") is not { } vehicle)
            return;
        var garage = Filters.Single(filter => filter.Name == "garage").Value;
        var category = Filters.Single(filter => filter.Name == "category").Value;
        var options = current.Options?.GetValueOrDefault("vehicle") ?? [];
        vehicle.SetOptions(options.Where(option => (garage is null || garage == option.GarageId?.ToString(CultureInfo.InvariantCulture)) &&
            (category is null || category == option.Category)).ToArray(), selected);
    }

    private void BuildGroups()
    {
        _groups = _screens.Values.Select(value => value.Link).GroupBy(link => link.Screen.GroupKey)
            .Select(group => new DashboardGroup(group.Key, group.ToArray()))
            .ToArray();
        Notify(nameof(Groups));
        Notify(nameof(HasGroups));
    }

    private void ErrorChanged()
    {
        Notify(nameof(HasInvalidPeriod));
        Notify(nameof(FilterError));
    }

    private void ResultChanged()
    {
        Notify(nameof(Charts));
        Notify(nameof(MainCharts));
        Notify(nameof(WideCharts));
        Notify(nameof(WeeklyShipments));
        Notify(nameof(CargoMass));
        Notify(nameof(HasFreightCharts));
        Notify(nameof(FleetStatuses));
        Notify(nameof(FleetByGarage));
        Notify(nameof(HasFleetCharts));
        Notify(nameof(Odometer));
        Notify(nameof(MileageRanking));
        Notify(nameof(HeatMap));
        Notify(nameof(HasHeatMap));
        Notify(nameof(HasMileageCharts));
    }

    private async void OnTick(object? sender, EventArgs e)
    {
        if (_operation is not null || _filterTimer.IsEnabled)
            return;
        if (_current is { Requested: { } request } current)
            await RefreshAsync(current, _invalidPeriod ? current.Applied ?? request : request);
        else
            await StartAsync();
    }

    private void OnLanguageChanged(object? sender, EventArgs e)
    {
        if (_current is { } current)
            SetDraft(current, Draft());
        Notify(nameof(ScreenTitle));
        Notify(nameof(ChartScope));
        ErrorChanged();
        ResultChanged();
        Notify(nameof(Status));
    }

    public void Dispose()
    {
        _disposed = true;
        Stop();
        _timer.Tick -= OnTick;
        _filterTimer.Tick -= OnFilterTick;
        foreach (var filter in Filters)
            filter.PropertyChanged -= FilterChanged;
        Translation.Current.LanguageChanged -= OnLanguageChanged;
    }
}

public sealed record DashboardGroup(string TitleKey, DashboardLink[] Links);

public sealed class DashboardLink(DashboardScreen screen, Action open) : ViewModel
{
    private bool _isActive;
    public DashboardScreen Screen { get; } = screen;
    public string TitleKey => Screen.TitleKey;
    public string Title => Translation.Current[TitleKey];
    public Command Activate { get; } = new(open);
    public bool IsActive { get => _isActive; set => Set(ref _isActive, value); }
}

public sealed record DashboardPick(string? Value, string Text);

public sealed class DashboardFilter : ViewModel
{
    private DashboardPick? _selected;
    private DashboardPick[] _options = [];
    public DashboardFilter(string name, string title, DashboardOption[] options, string? choice)
    {
        Name = name;
        Title = Translation.Current[title];
        SetOptions(options, choice);
    }

    public string Name { get; }
    public string Title { get; }
    public DashboardPick[] Options { get => _options; private set => Set(ref _options, value); }
    public DashboardPick? Selected { get => _selected; set => Set(ref _selected, value); }
    public string? Value => Selected?.Value;

    public void SetOptions(DashboardOption[] options, string? value)
    {
        var picks = options.Select(option => new DashboardPick(option.Value,
            option.Localized ? Translation.Current[option.Label] : option.Label)).ToArray();
        if (!Options.SequenceEqual(picks))
            Options = picks;
        Selected = Options.FirstOrDefault(option => option.Value == value) ?? Options.FirstOrDefault();
    }
}

internal static class DashboardFormatting
{
    internal static string Number(decimal value) => value.ToString("#,##0.###", Translation.Current.Culture);

    internal static string Label(DashboardLabel label) =>
        label.Localized ? Translation.Current[label.Text] :
        DateOnly.TryParseExact(label.Text, "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out var date)
            ? date.ToString("d", Translation.Current.Culture) : label.Text;
}
