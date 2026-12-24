using PewPewBoomBoom.Core.Updates;
using PewPewBoomBoom.Updates;

namespace PewPewBoomBoom.App.Setup;

/// <param name="arguments">What this version was started with.</param>
public sealed class UpdateStarter(IReadOnlyList<string> arguments) : IUpdateStarter
{
    private static readonly TimeSpan Patience = TimeSpan.FromSeconds(120);

    public Task StartAsync(string program, CancellationToken cancel) => Task.Run(
        () =>
        {
            if (!SignaledProcess.Start(program, name => SetupCommand.ForUpdate(Environment.ProcessId, name, arguments), Patience, settle: TimeSpan.Zero, cancel))
            {
                throw new InvalidOperationException("The new version couldn't get ready to install.");
            }
        },
        cancel);
}
