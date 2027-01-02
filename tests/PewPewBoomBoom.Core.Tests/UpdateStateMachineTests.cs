using PewPewBoomBoom.Core.Updates;

namespace PewPewBoomBoom.Tests;

public class UpdateStateMachineTests
{
    [Fact]
    public void Manual_check_offers_updates_and_answers_when_up_to_date()
    {
        var machine = new UpdateStateMachine();
        Assert.Equal(UpdateStatus.None, machine.Status);
        Assert.True(machine.TryBeginManualCheck());
        Assert.False(machine.TryBeginManualCheck());
        Assert.Equal(UpdateStage.Checking, machine.Status.Stage);

        Assert.True(machine.TryFinishManualCheck(succeeded: true, out var answer));
        Assert.Equal(UpdateStage.UpToDate, answer.Stage);
        Assert.True(machine.TryClearAnswer(answer));
        Assert.Equal(UpdateStatus.None, machine.Status);
    }

    [Fact]
    public void Pulled_release_clears_failed_status_and_scheduled_check_skips_offer()
    {
        var machine = new UpdateStateMachine(lastFailed: true);
        Assert.Equal(UpdateStage.Failed, machine.Status.Stage);
        Assert.False(machine.TryBeginManualCheck());

        Assert.True(machine.TryApplyCheckResult(hasUpdate: false, offer: false));
        Assert.Equal(UpdateStatus.None, machine.Status);

        Assert.False(machine.TryApplyCheckResult(hasUpdate: true, offer: false));
        Assert.True(machine.TryBeginInstall(requireOffer: false));
        Assert.False(machine.TryBeginInstall(requireOffer: false));
        Assert.False(machine.TryReportProgress(0));
        Assert.True(machine.TryReportProgress(50));
        Assert.Equal(new UpdateStatus(UpdateStage.Downloading, 50), machine.Status);
    }

    [Fact]
    public void Handover_blocks_further_checks_and_installs()
    {
        var machine = new UpdateStateMachine();
        Assert.False(machine.TryBeginInstall(requireOffer: true));
        Assert.True(machine.TryApplyCheckResult(hasUpdate: true, offer: true));
        Assert.True(machine.TryBeginInstall(requireOffer: true));
        machine.MarkHandedOver();
        Assert.True(machine.HasHandedOver);
        Assert.False(machine.TryBeginManualCheck());
        Assert.False(machine.TryBeginInstall(requireOffer: false));
    }

    [Fact]
    public void Mark_failed_allows_manual_retry_and_ignores_stale_answer_clear()
    {
        var machine = new UpdateStateMachine();
        Assert.True(machine.TryBeginManualCheck());
        Assert.True(machine.TryFinishManualCheck(succeeded: false, out var answer));
        Assert.Equal(UpdateStage.CheckFailed, answer.Stage);
        machine.MarkFailed();
        Assert.False(machine.TryClearAnswer(answer));
        Assert.True(machine.TryBeginInstall(requireOffer: true));
    }
}
