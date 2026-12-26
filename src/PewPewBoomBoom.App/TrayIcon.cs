using System.Windows;
using PewPewBoomBoom.Core;
using Forms = System.Windows.Forms;

namespace PewPewBoomBoom.App;

/// <summary>Keeps the mixer reachable while its window is closed.</summary>
public sealed class TrayIcon : IDisposable
{
    /// <summary>Windows refuses longer text.</summary>
    private const int LongestText = 127;

    private readonly Forms.NotifyIcon _icon;

    public TrayIcon(Action open, Action quit)
    {
        var menu = new Forms.ContextMenuStrip();
        menu.Items.Add("Open", null, (_, _) => open());
        menu.Items.Add("Quit", null, (_, _) => quit());
        using var image = Application.GetResourceStream(new Uri("pack://application:,,,/PewPewBoomBoom;component/Assets/app.ico")).Stream;
        _icon = new Forms.NotifyIcon
        {
            Icon = new System.Drawing.Icon(image, Forms.SystemInformation.SmallIconSize),
            Text = TextFor(null),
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
    public static string TextFor(BatteryView? battery)
    {
        if (battery is null)
        {
            return "PewPewBoomBoom";
        }

        var level = $" {battery.Percent}%";
        var text = $"PewPewBoomBoom\n{battery.Name}";
        return text[..Math.Min(text.Length, LongestText - level.Length)] + level;
    }

    public void ShowBattery(BatteryView? battery) => _icon.Text = TextFor(battery);

    public void Dispose()
    {
        _icon.Visible = false;
        _icon.ContextMenuStrip?.Dispose();
        _icon.Dispose();
    }
}
