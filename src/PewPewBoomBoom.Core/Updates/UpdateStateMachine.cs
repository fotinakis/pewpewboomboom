namespace PewPewBoomBoom.Core.Updates;

/// <summary>
/// Pure state transitions for update checks, progress, failures, and handover.
/// Not thread-safe on its own; callers synchronize access.
/// </summary>
public sealed class UpdateStateMachine(bool lastFailed = false)
{
    public UpdateStatus Status { get; private set; } = lastFailed ? new(UpdateStage.Failed) : UpdateStatus.None;

    public bool HasHandedOver { get; private set; }

    public bool TryBeginManualCheck()
    {
        if (HasHandedOver || Status.HasUpdate || Status.Stage == UpdateStage.Checking)
        {
            return false;
        }

        Status = new(UpdateStage.Checking);
        return true;
    }

    public bool TryFinishManualCheck(bool succeeded, out UpdateStatus answer)
    {
        answer = new(succeeded ? UpdateStage.UpToDate : UpdateStage.CheckFailed);
        if (Status.Stage != UpdateStage.Checking)
        {
            return false;
        }

        Status = answer;
        return true;
    }

    public bool TryClearAnswer(UpdateStatus answer)
    {
        if (!ReferenceEquals(Status, answer))
        {
            return false;
        }

        Status = UpdateStatus.None;
        return true;
    }

    public bool TryApplyCheckResult(bool hasUpdate, bool offer)
    {
        if (hasUpdate && offer && !Status.HasUpdate)
        {
            Status = new(UpdateStage.Available);
            return true;
        }

        if (!hasUpdate && Status.Stage == UpdateStage.Failed)
        {
            Status = UpdateStatus.None;
            return true;
        }

        return false;
    }

    public bool TryBeginInstall(bool requireOffer)
    {
        if (HasHandedOver || Status.Stage == UpdateStage.Downloading || (requireOffer && Status.Stage is not (UpdateStage.Available or UpdateStage.Failed)))
        {
            return false;
        }

        Status = new(UpdateStage.Downloading);
        return true;
    }

    public bool TryReportProgress(int progress)
    {
        if (Status.Stage == UpdateStage.Downloading && Status.Progress == progress)
        {
            return false;
        }

        Status = new(UpdateStage.Downloading, progress);
        return true;
    }

    public void MarkHandedOver() => HasHandedOver = true;

    public void MarkFailed() => Status = new(UpdateStage.Failed);
}
