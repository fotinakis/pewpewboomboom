using PewPewBoomBoom.Windows;

namespace PewPewBoomBoom.Windows.Tests;

public class FxPropertiesPlannerTests
{
    private const string Apo = EqApoConstants.ApoClsidBraced;

    [Fact]
    public void Plans_all_pc_topologies_safely_and_restores_exact_original_state()
    {
        var spdif = new EndpointFxSnapshot(
            "{df8fa451-9994-422f-8d0f-cc4bdc6b8931}",
            FxPropertiesPlanner.DeviceStateActive,
            "SPDIF Interface",
            "USB SPDIF Adapter",
            HasFxKey: false,
            new Dictionary<string, FxPropertyValue>(StringComparer.OrdinalIgnoreCase));

        var nova5x = new EndpointFxSnapshot(
            "{b89177cf-ffee-47ba-a79b-303d915b7d8a}",
            FxPropertiesPlanner.DeviceStateActive,
            "Headphones",
            "SteelSeries Arctis Nova 5X",
            HasFxKey: true,
            new Dictionary<string, FxPropertyValue>(StringComparer.OrdinalIgnoreCase)
            {
                [EqApoConstants.PkeyFxStreamEffectClsid] = FxPropertyValue.Text("{C9453E73-8C5C-4463-9984-AF8BAB2F5447}"),
                ["{d04e05a6-594b-4fb6-a80d-01af5eed7d1d},6"] = FxPropertyValue.Text("{13AB3EBD-137E-4903-9D89-60BE8277FD17}"),
                [EqApoConstants.PkeySfxProcessingModes] = FxPropertyValue.MultiString([EqApoConstants.DefaultProcessingModeGuid]),
            });

        var realtek = new EndpointFxSnapshot(
            "{6f4e19a8-043e-455c-9f98-bfce61d95213}",
            FxPropertiesPlanner.DeviceStateActive,
            "Realtek Digital Output",
            "Realtek USB Audio",
            HasFxKey: true,
            new Dictionary<string, FxPropertyValue>(StringComparer.OrdinalIgnoreCase)
            {
                [EqApoConstants.PkeyCompositeFxStreamEffectClsidList] = FxPropertyValue.MultiString(["{DDD6EC70-B6A2-460b-BEB2-BB8138FE9CE9}"]),
                [EqApoConstants.PkeySfxProcessingModes] = FxPropertyValue.MultiString([EqApoConstants.DefaultProcessingModeGuid]),
            });

        var sonar = new EndpointFxSnapshot(
            "{7a819536-f9f5-4ba0-9e79-0858591901a0}",
            FxPropertiesPlanner.DeviceStateActive,
            "SteelSeries Sonar - Gaming",
            "SteelSeries Sonar Virtual Audio Device",
            HasFxKey: true,
            new Dictionary<string, FxPropertyValue>(StringComparer.OrdinalIgnoreCase)
            {
                [EqApoConstants.PkeyFxEndpointEffectClsid] = FxPropertyValue.Text("{4B7758E3-9361-4F88-83E9-44D8F05184EF}"),
            });

        var handsFree = new EndpointFxSnapshot(
            "{1fcbf4b9-a093-4e9c-aa86-8f13a2af2b8a}",
            FxPropertiesPlanner.DeviceStateUnplugged,
            "Headset",
            "soundcore Sleep A20 Hands-Free",
            HasFxKey: true,
            new Dictionary<string, FxPropertyValue>(StringComparer.OrdinalIgnoreCase)
            {
                [EqApoConstants.PkeyFxEndpointEffectClsid] = FxPropertyValue.Text("{889C03C8-ABAD-4004-BF0A-BC7BB825E166}"),
            });

        var notPresent = new EndpointFxSnapshot(
            "{dc82e859-cd99-4afe-88f3-5e8d52698ceb}",
            4,
            "Digital Output",
            "AMD High Definition Audio Device",
            HasFxKey: false,
            new Dictionary<string, FxPropertyValue>(StringComparer.OrdinalIgnoreCase));

        var all = new[] { spdif, nova5x, realtek, sonar, handsFree, notPresent };
        var plan = FxPropertiesPlanner.PlanInstall(all, Apo);

        Assert.Equal([spdif.EndpointGuid, nova5x.EndpointGuid, realtek.EndpointGuid], plan.Edits.Select(e => e.EndpointGuid));
        Assert.Equal([sonar.EndpointGuid, handsFree.EndpointGuid, notPresent.EndpointGuid], plan.SkippedGuids);

        // SPDIF (empty) -> composite = [APO] + default processing mode
        var spdifEdit = plan.Edits[0];
        Assert.Equal([Apo], spdifEdit.SetValues[EqApoConstants.PkeyCompositeFxStreamEffectClsidList].Values);
        Assert.Equal([EqApoConstants.DefaultProcessingModeGuid], spdifEdit.SetValues[EqApoConstants.PkeySfxProcessingModes].Values);
        Assert.Empty(spdifEdit.DeleteValues);

        // Nova 5X (legacy ,5) -> composite = [existing, APO] and deletes ,5
        var novaEdit = plan.Edits[1];
        Assert.Equal(["{C9453E73-8C5C-4463-9984-AF8BAB2F5447}", Apo], novaEdit.SetValues[EqApoConstants.PkeyCompositeFxStreamEffectClsidList].Values);
        Assert.Equal([EqApoConstants.PkeyFxStreamEffectClsid], novaEdit.DeleteValues);

        // Realtek (composite ,13) -> appends APO
        var realtekEdit = plan.Edits[2];
        Assert.Equal(["{DDD6EC70-B6A2-460b-BEB2-BB8138FE9CE9}", Apo], realtekEdit.SetValues[EqApoConstants.PkeyCompositeFxStreamEffectClsidList].Values);
        Assert.Empty(realtekEdit.DeleteValues);

        // Apply edits and verify idempotency + exact restore
        var afterInstall = all.Select(ep =>
        {
            var edit = plan.Edits.FirstOrDefault(e => e.EndpointGuid == ep.EndpointGuid);
            return edit is null ? ep : Apply(ep, edit);
        }).ToArray();

        var secondPlan = FxPropertiesPlanner.PlanInstall(afterInstall, Apo);
        Assert.Empty(secondPlan.Edits);
        Assert.Equal([spdif.EndpointGuid, nova5x.EndpointGuid, realtek.EndpointGuid], secondPlan.AlreadyInstalledGuids);

        var restoreEdits = FxPropertiesPlanner.PlanRestore(plan.Backups);
        foreach (var original in new[] { spdif, nova5x, realtek })
        {
            var installed = afterInstall.Single(e => e.EndpointGuid == original.EndpointGuid);
            var restored = Apply(installed, restoreEdits.Single(e => e.EndpointGuid == original.EndpointGuid));
            Assert.Equal(original.Values.Count, restored.Values.Count);
            foreach (var (key, value) in original.Values)
            {
                Assert.True(restored.Values[key].ValueEquals(value));
            }
        }
    }

    private static EndpointFxSnapshot Apply(EndpointFxSnapshot ep, FxEndpointEdit edit)
    {
        var copy = new Dictionary<string, FxPropertyValue>(ep.Values, StringComparer.OrdinalIgnoreCase);
        foreach (var del in edit.DeleteValues)
        {
            copy.Remove(del);
        }

        foreach (var (key, value) in edit.SetValues)
        {
            copy[key] = value;
        }

        return ep with { Values = copy };
    }
}
