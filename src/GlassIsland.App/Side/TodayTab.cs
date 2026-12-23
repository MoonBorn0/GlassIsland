
namespace GlassIsland.App.Side;

internal sealed class TodayTab : System.Windows.Controls.UserControl, ISideTab
{
    public TodayTab(SideContext context) { }
    public void Shown() { }
    public void Hidden() { }
    public void SetWide(bool wide) { }
    public bool Back() => false;
}
