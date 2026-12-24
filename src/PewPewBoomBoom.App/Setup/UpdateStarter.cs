using PewPewBoomBoom.Core.Updates;
using PewPewBoomBoom.Updates;

namespace PewPewBoomBoom.App.Setup;

/// <param name="restartArguments">What the new version is started with. Asked for when the download is done.</param>
public sealed class UpdateStarter(Func<IReadOnlyList<string>> restartArguments) : IUpdateStarter
{
    private static readonly TimeSpan Patience = TimeSpan.FromSeconds(120);

    public Task StartAsync(string program, CancellationToken cancel) => Task.Run(
        () =>
        {
            var arguments = restartArguments();
            if (!SignaledProcess.Start(program, name => SetupCommand.ForUpdate(Environment.ProcessId, name, arguments), Patience, settle: TimeSpan.Zero, cancel))
            {
                throw new InvalidOperationException("The new version couldn't get ready to install.");
            }
        },
        cancel);
}
