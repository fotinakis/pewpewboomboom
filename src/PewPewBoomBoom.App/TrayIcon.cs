using System.Windows;
using PewPewBoomBoom.Core;
using Forms = System.Windows.Forms;

namespace PewPewBoomBoom.App;

/// <summary>Keeps the mixer reachable while its window is closed.</summary>
public sealed class TrayIcon : IDisposable
{
    private const int MaximumTextLength = 127;

    private readonly System.Drawing.Icon _trayIcon;
    private readonly Forms.NotifyIcon _icon;

    public TrayIcon(Action open, Action quit)
    {
        var menu = new Forms.ContextMenuStrip();
        menu.Items.Add("Open", null, (_, _) => open());
        menu.Items.Add("Quit", null, (_, _) => quit());
        using var image = Application.GetResourceStream(new Uri("pack://application:,,,/PewPewBoomBoom;component/Assets/app.ico")).Stream;
        _trayIcon = new System.Drawing.Icon(image, Forms.SystemInformation.SmallIconSize);
        _icon = new Forms.NotifyIcon
        {
            Icon = _trayIcon,
            Text = TextFor([]),
            ContextMenuStrip = menu,
            Visible = true,
        };
        _icon.MouseClick += (_, e) =>
        {
            if (e.Button == Forms.MouseButtons.Left)
            {
                open();
            }
        };
    }

    /// <summary>What the icon says when the mouse rests on it.</summary>
    public static string TextFor(IReadOnlyList<BatteryView> batteries)
    {
        var text = batteries.Count == 0 ? "PewPewBoomBoom" : $"PewPewBoomBoom\nBattery {string.Join(", ", batteries.Select(b => $"{b.Percent}%"))}";
        return text.Length <= MaximumTextLength ? text : string.Concat(text.AsSpan(0, MaximumTextLength - 1), "…");
    }

    public void ShowBatteries(IReadOnlyList<BatteryView> batteries) => _icon.Text = TextFor(batteries);

    public void Dispose()
    {
        _icon.Visible = false;
        _icon.ContextMenuStrip?.Dispose();
        _icon.Dispose();
        _trayIcon.Dispose();
    }
}
