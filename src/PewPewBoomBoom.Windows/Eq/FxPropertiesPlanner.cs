namespace PewPewBoomBoom.Windows;

public enum FxPropertyKind
{
    Text,
    MultiString,
}

public sealed record FxPropertyValue(FxPropertyKind Kind, string[] Values)
{
    public static FxPropertyValue Text(string value) => new(FxPropertyKind.Text, [value]);

    public static FxPropertyValue MultiString(IEnumerable<string> values) => new(FxPropertyKind.MultiString, [.. values]);

    public bool ValueEquals(FxPropertyValue? other) =>
        other is not null && Kind == other.Kind && Values.SequenceEqual(other.Values, StringComparer.OrdinalIgnoreCase);
}

public sealed record EndpointFxSnapshot(
    string EndpointGuid,
    int DeviceState,
    string FriendlyName,
    string DeviceDescription,
    bool HasFxKey,
    IReadOnlyDictionary<string, FxPropertyValue> Values);

public sealed record FxEndpointBackup(
    string EndpointGuid,
    string FriendlyName,
    bool HadFxKey,
    Dictionary<string, FxPropertyValue?> OriginalValues);

public sealed record FxEndpointEdit(
    string EndpointGuid,
    Dictionary<string, FxPropertyValue> SetValues,
    List<string> DeleteValues);

public sealed record FxInstallPlan(
    List<FxEndpointEdit> Edits,
    List<FxEndpointBackup> Backups,
    List<string> AlreadyInstalledGuids,
    List<string> SkippedGuids);

/// <summary>Pure planner for safely chaining and restoring Windows render endpoint FxProperties.</summary>
public static class FxPropertiesPlanner
{
    public const int DeviceStateActive = 1;
    public const int DeviceStateUnplugged = 8;

    private static readonly string[] TrackedKeys =
    [
        EqApoConstants.PkeyFxStreamEffectClsid,
        EqApoConstants.PkeyCompositeFxStreamEffectClsidList,
        EqApoConstants.PkeySfxProcessingModes,
    ];

    public static bool IsEligible(EndpointFxSnapshot endpoint)
    {
        if (endpoint.DeviceState is not (DeviceStateActive or DeviceStateUnplugged))
        {
            return false;
        }

        var combined = $"{endpoint.FriendlyName} {endpoint.DeviceDescription}";
        if (combined.Contains("SteelSeries Sonar", StringComparison.OrdinalIgnoreCase)
            || combined.Contains("Hands-Free", StringComparison.OrdinalIgnoreCase))
        {
            return false;
        }

        var hasLegacySfx = endpoint.Values.ContainsKey(EqApoConstants.PkeyFxStreamEffectClsid);
        var hasCompositeSfx = endpoint.Values.ContainsKey(EqApoConstants.PkeyCompositeFxStreamEffectClsidList);
        var hasEfxOnly = endpoint.Values.ContainsKey(EqApoConstants.PkeyFxEndpointEffectClsid) && !hasLegacySfx && !hasCompositeSfx;
        return !hasEfxOnly;
    }

    public static bool IsInstalledOn(EndpointFxSnapshot endpoint, string apoClsid)
    {
        if (endpoint.Values.TryGetValue(EqApoConstants.PkeyCompositeFxStreamEffectClsidList, out var composite))
        {
            return composite.Values.Any(v => string.Equals(v, apoClsid, StringComparison.OrdinalIgnoreCase));
        }

        if (endpoint.Values.TryGetValue(EqApoConstants.PkeyFxStreamEffectClsid, out var legacy))
        {
            return legacy.Values.Any(v => string.Equals(v, apoClsid, StringComparison.OrdinalIgnoreCase));
        }

        return false;
    }

    public static FxInstallPlan PlanInstall(IEnumerable<EndpointFxSnapshot> endpoints, string apoClsid)
    {
        List<FxEndpointEdit> edits = [];
        List<FxEndpointBackup> backups = [];
        List<string> alreadyInstalled = [];
        List<string> skipped = [];

        foreach (var endpoint in endpoints)
        {
            if (!IsEligible(endpoint))
            {
                skipped.Add(endpoint.EndpointGuid);
                continue;
            }

            if (IsInstalledOn(endpoint, apoClsid))
            {
                alreadyInstalled.Add(endpoint.EndpointGuid);
                continue;
            }

            Dictionary<string, FxPropertyValue> setValues = new(StringComparer.OrdinalIgnoreCase);
            List<string> deleteValues = [];

            if (endpoint.Values.TryGetValue(EqApoConstants.PkeyCompositeFxStreamEffectClsidList, out var composite))
            {
                var updated = composite.Values.Append(apoClsid).ToArray();
                setValues[EqApoConstants.PkeyCompositeFxStreamEffectClsidList] = FxPropertyValue.MultiString(updated);
            }
            else if (endpoint.Values.TryGetValue(EqApoConstants.PkeyFxStreamEffectClsid, out var legacy)
                && legacy.Values.Length > 0
                && !string.IsNullOrWhiteSpace(legacy.Values[0]))
            {
                setValues[EqApoConstants.PkeyCompositeFxStreamEffectClsidList] = FxPropertyValue.MultiString([legacy.Values[0], apoClsid]);
                deleteValues.Add(EqApoConstants.PkeyFxStreamEffectClsid);
            }
            else
            {
                setValues[EqApoConstants.PkeyCompositeFxStreamEffectClsidList] = FxPropertyValue.MultiString([apoClsid]);
            }

            EnsureDefaultProcessingMode(endpoint, setValues);

            Dictionary<string, FxPropertyValue?> original = new(StringComparer.OrdinalIgnoreCase);
            foreach (var key in TrackedKeys)
            {
                original[key] = endpoint.Values.TryGetValue(key, out var val) ? val : null;
            }

            edits.Add(new FxEndpointEdit(endpoint.EndpointGuid, setValues, deleteValues));
            backups.Add(new FxEndpointBackup(endpoint.EndpointGuid, endpoint.FriendlyName, endpoint.HasFxKey, original));
        }

        return new FxInstallPlan(edits, backups, alreadyInstalled, skipped);
    }

    public static List<FxEndpointEdit> PlanRestore(IReadOnlyList<FxEndpointBackup> backups)
    {
        List<FxEndpointEdit> edits = [];
        foreach (var backup in backups)
        {
            Dictionary<string, FxPropertyValue> setValues = new(StringComparer.OrdinalIgnoreCase);
            List<string> deleteValues = [];

            foreach (var (key, value) in backup.OriginalValues)
            {
                if (value is null)
                {
                    deleteValues.Add(key);
                }
                else
                {
                    setValues[key] = value;
                }
            }

            edits.Add(new FxEndpointEdit(backup.EndpointGuid, setValues, deleteValues));
        }

        return edits;
    }

    private static void EnsureDefaultProcessingMode(EndpointFxSnapshot endpoint, Dictionary<string, FxPropertyValue> setValues)
    {
        if (endpoint.Values.TryGetValue(EqApoConstants.PkeySfxProcessingModes, out var modes))
        {
            if (!modes.Values.Any(v => string.Equals(v, EqApoConstants.DefaultProcessingModeGuid, StringComparison.OrdinalIgnoreCase)))
            {
                setValues[EqApoConstants.PkeySfxProcessingModes] = FxPropertyValue.MultiString(
                    modes.Values.Append(EqApoConstants.DefaultProcessingModeGuid));
            }
        }
        else
        {
            setValues[EqApoConstants.PkeySfxProcessingModes] = FxPropertyValue.MultiString([EqApoConstants.DefaultProcessingModeGuid]);
        }
    }
}
