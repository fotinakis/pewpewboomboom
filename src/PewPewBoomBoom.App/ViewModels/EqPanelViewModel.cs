using System.Collections.Immutable;
using PewPewBoomBoom.Core;

namespace PewPewBoomBoom.App.ViewModels;

/// <summary>Drives the inline EQ overlay and the pre-UAC confirmation dialog for single-prompt setup.</summary>
public sealed class EqPanelViewModel : ObservableObject
{
    private readonly Action<Func<MixerSettings, MixerSettings>> _edit;
    private readonly Func<bool, Task<EqElevationResult>> _runElevation;
    private readonly Action? _onElevationChanged;
    private readonly Func<bool>? _isInstalledCheck;

    private bool _isOpen;
    private ChannelId? _channel;
    private bool _isEnabled;
    private bool _isActive;
    private string _presetId = EqPresets.OffId;
    private string _presetName = EqPresets.Off.Name;
    private bool _autoSwitchGames = true;
    private string? _autoMatchedGameKey;
    private string? _autoMatchedGameName;
    private EqTilt _tilt = EqTilt.Neutral;
    private ImmutableArray<EqBand> _baseBands = EqPresets.DefaultCustomBands;
    private ImmutableArray<EqBand> _effectiveBands = EqPresets.DefaultCustomBands;
    private double _preampDb;
    private EqSystemStatus _systemStatus = EqSystemStatus.Disabled;
    private bool _isEqInstalled;
    private bool _isElevationBusy;
    private bool _elevationFailed;
    private bool _isConfirmingElevation;
    private bool _pendingEnable = true;

    public EqPanelViewModel(
        Action<Func<MixerSettings, MixerSettings>> edit,
        Func<bool, Task<EqElevationResult>>? runElevation = null,
        Action? onElevationChanged = null,
        Func<bool>? isInstalledCheck = null)
    {
        _edit = edit;
        _runElevation = runElevation ?? (_ => Task.FromResult(EqElevationResult.Cancelled));
        _onElevationChanged = onElevationChanged;
        _isInstalledCheck = isInstalledCheck;
        _isEqInstalled = isInstalledCheck?.Invoke() ?? false;

        Close = new Command(() => IsOpen = false);
        Reset = new Command(ResetCurrent);
        RequestEnableEq = new Command(() => ShowConfirmation(enable: true));
        RequestDisableEq = new Command(() => ShowConfirmation(enable: false));
        ConfirmElevation = new Command(() => _ = ConfirmElevationAsync());
        CancelElevation = new Command(() => IsConfirmingElevation = false);
    }

    public IReadOnlyList<EqPreset> Presets { get; } = EqPresets.All;

    public Command Close { get; }

    public Command Reset { get; }

    public Command RequestEnableEq { get; }

    public Command RequestDisableEq { get; }

    public Command ConfirmElevation { get; }

    public Command CancelElevation { get; }

    public bool IsOpen
    {
        get => _isOpen;
        set => Set(ref _isOpen, value);
    }

    public ChannelId? Channel
    {
        get => _channel;
        private set
        {
            if (Set(ref _channel, value))
            {
                Notify(nameof(Title));
                Notify(nameof(IsGameChannel));
            }
        }
    }

    public string Title => _channel is { } ch ? $"{ch} EQ" : "EQ";

    public bool IsGameChannel => _channel == ChannelId.Game;

    public bool IsEnabled
    {
        get => _isEnabled;
        set
        {
            if (Set(ref _isEnabled, value) && _channel is { } ch)
            {
                _edit(s => SettingsEditor.SetEqEnabled(s, ch, value));
            }
        }
    }

    public bool IsActive
    {
        get => _isActive;
        private set => Set(ref _isActive, value);
    }

    public string PresetId
    {
        get => _presetId;
        private set => Set(ref _presetId, value);
    }

    public string PresetName
    {
        get => _presetName;
        private set => Set(ref _presetName, value);
    }

    public bool AutoSwitchGames
    {
        get => _autoSwitchGames;
        set
        {
            if (Set(ref _autoSwitchGames, value))
            {
                _edit(s => SettingsEditor.SetEqAutoSwitchGames(s, value));
            }
        }
    }

    public string? AutoMatchedGameKey
    {
        get => _autoMatchedGameKey;
        private set => Set(ref _autoMatchedGameKey, value);
    }

    public string? AutoMatchedGameName
    {
        get => _autoMatchedGameName;
        private set
        {
            if (Set(ref _autoMatchedGameName, value))
            {
                Notify(nameof(HasAutoMatchedGame));
                Notify(nameof(AutoMatchedLabel));
            }
        }
    }

    public bool HasAutoMatchedGame => !string.IsNullOrWhiteSpace(_autoMatchedGameName);

    public string AutoMatchedLabel => HasAutoMatchedGame ? $"Auto: {_autoMatchedGameName}" : string.Empty;

    public double BassDb
    {
        get => _tilt.BassDb;
        set => SetTilt(_tilt with { BassDb = RoundHalf(value) });
    }

    public string BassText => EqCurveMath.FormatGain(_tilt.BassDb);

    public double ClarityDb
    {
        get => _tilt.ClarityDb;
        set => SetTilt(_tilt with { ClarityDb = RoundHalf(value) });
    }

    public string ClarityText => EqCurveMath.FormatGain(_tilt.ClarityDb);

    public double TrebleDb
    {
        get => _tilt.TrebleDb;
        set => SetTilt(_tilt with { TrebleDb = RoundHalf(value) });
    }

    public string TrebleText => EqCurveMath.FormatGain(_tilt.TrebleDb);

    public ImmutableArray<EqBand> BaseBands
    {
        get => _baseBands;
        private set => Set(ref _baseBands, value);
    }

    public ImmutableArray<EqBand> EffectiveBands
    {
        get => _effectiveBands;
        private set => Set(ref _effectiveBands, value);
    }

    public double PreampDb
    {
        get => _preampDb;
        private set
        {
            if (Set(ref _preampDb, value))
            {
                Notify(nameof(PreampText));
            }
        }
    }

    public string PreampText => _preampDb < -0.05 ? $"Preamp {EqCurveMath.FormatGain(_preampDb)}" : string.Empty;

    public EqSystemStatus SystemStatus
    {
        get => _systemStatus;
        private set
        {
            if (Set(ref _systemStatus, value))
            {
                Notify(nameof(NeedsSetup));
                Notify(nameof(IsUnavailable));
            }
        }
    }

    public bool IsEqInstalled
    {
        get => _isEqInstalled;
        private set
        {
            if (Set(ref _isEqInstalled, value))
            {
                Notify(nameof(NeedsSetup));
            }
        }
    }

    public bool NeedsSetup => !_isEqInstalled || _systemStatus == EqSystemStatus.NeedsSetup;

    public bool IsUnavailable => _systemStatus == EqSystemStatus.Unavailable;

    public bool IsElevationBusy
    {
        get => _isElevationBusy;
        private set => Set(ref _isElevationBusy, value);
    }

    public bool ElevationFailed
    {
        get => _elevationFailed;
        private set => Set(ref _elevationFailed, value);
    }

    public bool IsConfirmingElevation
    {
        get => _isConfirmingElevation;
        private set => Set(ref _isConfirmingElevation, value);
    }

    public bool PendingEnable
    {
        get => _pendingEnable;
        private set
        {
            if (Set(ref _pendingEnable, value))
            {
                Notify(nameof(ConfirmationTitle));
                Notify(nameof(ConfirmationBody));
            }
        }
    }

    public string ConfirmationTitle => _pendingEnable ? "Enable EQ" : "Disable EQ";

    public string ConfirmationBody => _pendingEnable
        ? "Windows will ask for Administrator permission once to register PewPewBoomBoom's audio plug-in on your output devices. Your existing audio settings are backed up and restored cleanly if you disable EQ or uninstall."
        : "Windows will ask for Administrator permission once to remove PewPewBoomBoom's audio plug-in and restore every output device's original audio settings.";

    public void Open(ChannelId id, ChannelEqView view)
    {
        if (!id.SupportsEq())
        {
            return;
        }

        Channel = id;
        ApplyView(view);
        ElevationFailed = false;
        IsOpen = true;
    }

    public void Update(MixerView view)
    {
        SystemStatus = view.EqStatus;
        if (_isInstalledCheck is not null)
        {
            IsEqInstalled = _isInstalledCheck();
        }
        else if (view.EqStatus == EqSystemStatus.Ready)
        {
            IsEqInstalled = true;
        }

        if (_isOpen && _channel is { } ch)
        {
            var eqView = view.Channels.FirstOrDefault(c => c.Id == ch)?.Eq;
            if (eqView is not null)
            {
                ApplyView(eqView);
            }
        }
    }

    public void SelectPreset(string presetId)
    {
        if (_channel is not { } ch)
        {
            return;
        }

        var gameKey = ch == ChannelId.Game ? _autoMatchedGameKey : null;
        var preset = EqPresets.Find(presetId);
        PresetId = preset?.Id ?? presetId;
        PresetName = preset?.Name ?? presetId;
        if (!string.Equals(presetId, EqPresets.OffId, StringComparison.OrdinalIgnoreCase))
        {
            Set(ref _isEnabled, true, nameof(IsEnabled));
        }

        _edit(s => SettingsEditor.SetEqPreset(s, ch, presetId, gameKey));
    }

    public void UpdateBand(int index, EqBand updated)
    {
        if (_channel is not { } ch || index < 0 || index >= _baseBands.Length)
        {
            return;
        }

        var clamped = updated.Clamp();
        var next = _baseBands.SetItem(index, clamped);
        BaseBands = next;
        PresetId = EqPresets.CustomId;
        PresetName = "Custom";
        Set(ref _isEnabled, true, nameof(IsEnabled));

        var tiltBands = _tilt.ToBands();
        EffectiveBands = tiltBands.IsEmpty ? next : next.AddRange(tiltBands);
        PreampDb = BiquadMath.ComputeAutoPreampDb(EffectiveBands);
        _edit(s => SettingsEditor.SetEqBands(s, ch, next));
    }

    public void ResetTilt(string which)
    {
        switch (which)
        {
            case "Bass":
                BassDb = 0;
                break;
            case "Clarity":
                ClarityDb = 0;
                break;
            case "Treble":
                TrebleDb = 0;
                break;
        }
    }

    public async Task ConfirmElevationAsync()
    {
        if (_isElevationBusy)
        {
            return;
        }

        var enable = _pendingEnable;
        IsConfirmingElevation = false;
        IsElevationBusy = true;
        ElevationFailed = false;
        try
        {
            var result = await _runElevation(enable).ConfigureAwait(true);
            switch (result)
            {
                case EqElevationResult.Succeeded:
                    IsEqInstalled = enable;
                    _onElevationChanged?.Invoke();
                    break;
                case EqElevationResult.Failed:
                    ElevationFailed = true;
                    break;
                case EqElevationResult.Cancelled:
                    break;
            }
        }
        catch
        {
            ElevationFailed = true;
        }
        finally
        {
            IsElevationBusy = false;
        }
    }

    private void ShowConfirmation(bool enable)
    {
        ElevationFailed = false;
        PendingEnable = enable;
        IsConfirmingElevation = true;
    }

    private void ResetCurrent()
    {
        if (_channel is not { } ch)
        {
            return;
        }

        _edit(s => SettingsEditor.ResetChannelEq(s, ch));
    }

    private void SetTilt(EqTilt next)
    {
        var clamped = next.Clamp();
        if (_tilt == clamped)
        {
            return;
        }

        _tilt = clamped;
        Notify(nameof(BassDb));
        Notify(nameof(BassText));
        Notify(nameof(ClarityDb));
        Notify(nameof(ClarityText));
        Notify(nameof(TrebleDb));
        Notify(nameof(TrebleText));

        if (!clamped.IsNeutral)
        {
            Set(ref _isEnabled, true, nameof(IsEnabled));
        }

        if (_channel is { } ch)
        {
            _edit(s => SettingsEditor.SetEqTilt(s, ch, clamped));
        }
    }

    private void ApplyView(ChannelEqView view)
    {
        Set(ref _isEnabled, view.IsEnabled, nameof(IsEnabled));
        IsActive = view.IsActive;
        PresetId = view.PresetId;
        PresetName = view.PresetName;
        Set(ref _autoSwitchGames, view.AutoSwitchGames, nameof(AutoSwitchGames));
        AutoMatchedGameKey = view.AutoMatchedGameKey;
        AutoMatchedGameName = view.AutoMatchedGameName;

        if (_tilt != view.Tilt)
        {
            _tilt = view.Tilt;
            Notify(nameof(BassDb));
            Notify(nameof(BassText));
            Notify(nameof(ClarityDb));
            Notify(nameof(ClarityText));
            Notify(nameof(TrebleDb));
            Notify(nameof(TrebleText));
        }

        if (!_baseBands.SequenceEqual(view.BaseBands))
        {
            BaseBands = view.BaseBands;
        }

        if (!_effectiveBands.SequenceEqual(view.EffectiveBands))
        {
            EffectiveBands = view.EffectiveBands;
        }

        PreampDb = view.PreampDb;
    }

    private static double RoundHalf(double value) =>
        double.IsFinite(value) ? Math.Clamp(Math.Round(value * 2.0) / 2.0, EqTilt.MinDb, EqTilt.MaxDb) : 0.0;
}
