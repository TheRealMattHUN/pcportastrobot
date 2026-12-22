using Avalonia.Controls;

namespace AstroHybrid.App.Avalonia.Views;

/// <summary>Read-only process output that follows its last line until the user scrolls back.</summary>
public partial class LogBox : UserControl
{
    public LogBox() => InitializeComponent();

    public void Show(string text)
    {
        if ((Lines.Text ?? "") == text)
        {
            return;
        }

        var follow = Scroller.Offset.Y >= Scroller.ScrollBarMaximum.Y - 1;
        Lines.Text = text;
        if (follow)
        {
            Scroller.UpdateLayout();
            Scroller.Offset = Scroller.Offset.WithY(Scroller.ScrollBarMaximum.Y);
        }
    }
}
