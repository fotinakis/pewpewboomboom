using System.Windows.Controls;
using System.Windows.Input;

namespace PewPewBoomBoom.App;

/// <summary>The equalizer of the channel that the user opened. It fits anywhere on the main screen.</summary>
public partial class EqPanel : UserControl
{
    public EqPanel() => InitializeComponent();

    private void OnWheel(object sender, MouseWheelEventArgs e)
    {
        ((Slider)sender).Value += Math.Sign(e.Delta);
        e.Handled = true;
    }
}
