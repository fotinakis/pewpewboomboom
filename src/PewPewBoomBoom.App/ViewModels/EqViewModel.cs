using PewPewBoomBoom.Core;
using PewPewBoomBoom.Core.Eq;

namespace PewPewBoomBoom.App.ViewModels;

/// <summary>One channel's equalizer.</summary>
public sealed class EqViewModel : ObservableObject
{
    private readonly ChannelId _id;
    private readonly Action<Func<MixerSettings, MixerSettings>> _edit;
    private EqSupport _support = EqSupport.Unavailable;
    private EqSettings _settings = EqSettings.Off;
    private EqSettings? _pending;
    private bool _isOpen;

    public EqViewModel(ChannelId id, Action<Func<MixerSettings, MixerSettings>> edit)
    {
        _id = id;
        _edit = edit;
        Title = $"{id} EQ";
        Bands = [.. EqCurve.Frequencies.Select((frequency, band) => new EqBandRow(frequency, gain => Change(new EqSettings(true, _settings.Curve.With(band, gain)), s => SettingsEditor.SetEqGain(s, _id, band, gain))))];
        Presets = [.. EqPresets.All.Select(p => new EqPresetRow(p.Name, () => Change(new EqSettings(true, p.Curve), s => SettingsEditor.SetEqCurve(s, _id, p.Curve))))];
        ShowSettings();
    }

    public string Title { get; }

    public IReadOnlyList<EqBandRow> Bands { get; }

    public IReadOnlyList<EqPresetRow> Presets { get; }

    public bool IsReady => _support == EqSupport.Ready;

    public bool NeedsInstall => _support == EqSupport.NotInstalled;

    public bool IsUnavailable => _support == EqSupport.Unavailable;

    public bool IsOn
    {
        get => _settings.IsOn;
        set
        {
            if (value != _settings.IsOn)
            {
                Change(_settings with { IsOn = value }, s => SettingsEditor.SetEqOn(s, _id, value));
            }
        }
    }

    /// <summary>The user can hear it.</summary>
    public bool IsActive => IsReady && IsOn;

    /// <summary>Its controls are on the screen.</summary>
    public bool IsOpen
    {
        get => _isOpen;
        set => Set(ref _isOpen, value);
    }

    public void Update(EqView view)
    {
        if (_support != view.Support)
        {
            _support = view.Support;
            Notify(nameof(IsReady));
            Notify(nameof(NeedsInstall));
            Notify(nameof(IsUnavailable));
            Notify(nameof(IsActive));
        }

        // While a band is moving, older curves are still on their way back. Following them would make it jump.
        var settings = new EqSettings(view.IsOn, view.Curve);
        if (_pending is null || _pending == settings)
        {
            _pending = null;
            Show(settings);
        }
    }

    private void Change(EqSettings settings, Func<MixerSettings, MixerSettings> change)
    {
        _pending = settings;
        Show(settings);
        _edit(change);
    }

    private void Show(EqSettings settings)
    {
        if (_settings != settings)
        {
            _settings = settings;
            ShowSettings();
            Notify(nameof(IsOn));
            Notify(nameof(IsActive));
        }
    }

    private void ShowSettings()
    {
        for (var band = 0; band < Bands.Count; band++)
        {
            Bands[band].Show(_settings.Curve.Gains[band]);
        }

        var preset = EqPresets.Find(_settings.Curve)?.Name;
        foreach (var row in Presets)
        {
            row.IsChosen = row.Name == preset;
        }
    }
}

/// <summary>One slider of an equalizer.</summary>
public sealed class EqBandRow(int frequency, Action<double> change) : ObservableObject
{
    private double _gain;

    public string Name { get; } = frequency < 1000 ? $"{frequency}" : $"{frequency / 1000}k";

    public string AutomationName => $"{Name} Hz";

    /// <summary>In whole dB.</summary>
    public double Gain
    {
        get => _gain;
        set
        {
            var gain = Math.Round(value);
            if (!gain.Equals(_gain))
            {
                change(gain);
            }
        }
    }

    /// <summary>The gain of a band that is lowered, turned around.</summary>
    public double Cut => -_gain;

    public string GainText => _gain > 0 ? $"+{_gain:0.#}" : $"{_gain:0.#}";

    internal void Show(double gain)
    {
        if (Set(ref _gain, gain, nameof(Gain)))
        {
            Notify(nameof(Cut));
            Notify(nameof(GainText));
        }
    }
}

public sealed class EqPresetRow(string name, Action choose) : ObservableObject
{
    private bool _isChosen;

    public string Name { get; } = name;

    public Command Choose { get; } = new(choose);

    public bool IsChosen
    {
        get => _isChosen;
        internal set => Set(ref _isChosen, value);
    }
}
