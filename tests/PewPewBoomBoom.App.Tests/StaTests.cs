namespace PewPewBoomBoom.App.Tests;

[Trait("Category", "Integration")]
public class StaTests
{
    [Fact]
    public async Task Tests_dont_run_in_the_middle_of_each_other()
    {
        var isRunning = false;
        var overlapped = false;
        Task? second = null;
        Sta.Run(() =>
        {
            isRunning = true;
            using var asked = new ManualResetEventSlim();
            second = Task.Run(() =>
            {
                asked.Set();
                Sta.Run(() => overlapped = isRunning);
            });
            asked.Wait();
            for (var i = 0; i < 20; i++)
            {
                Thread.Sleep(5);
                Sta.Settle();
            }

            isRunning = false;
        });
        await second!;
        Assert.False(overlapped);
    }
}
