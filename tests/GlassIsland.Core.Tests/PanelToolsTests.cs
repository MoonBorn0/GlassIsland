using GlassIsland.Core;

namespace GlassIsland.Core.Tests;

public class IslandTimerTests
{
    static readonly DateTime Now = new(2026, 12, 22, 10, 0, 0, DateTimeKind.Utc);

    [Fact]
    public void CountdownPausesExtendsAndFinishesOnce()
    {
        var timer = new IslandTimer();
        int finished = 0;
        timer.Finished += _ => finished++;
        timer.StartCountdown(TimeSpan.FromMinutes(5), Now);
        Assert.Equal("5:00", timer.Display(Now));
        Assert.Equal("4:59", timer.Display(Now.AddSeconds(1)));
        timer.TogglePause(Now.AddMinutes(1));
        Assert.True(timer.Paused);
        timer.Update(Now.AddHours(1));
        Assert.Equal("4:00", timer.Display(Now.AddHours(1)));
        timer.TogglePause(Now.AddHours(1));
        timer.Extend(TimeSpan.FromMinutes(1));
        timer.Update(Now.AddHours(1).AddMinutes(4));
        Assert.Equal(0, finished);
        var end = Now.AddHours(1).AddMinutes(5);
        timer.Update(end);
        timer.Update(end);
        Assert.Equal(1, finished);
        Assert.Equal(TimerMode.Off, timer.Mode);
        Assert.Equal("Süre doldu · 6:00", timer.Alert(end));
        Assert.Null(timer.Alert(end + IslandTimer.AlertDuration));
    }

    [Fact]
    public void PomodoroAlternates()
    {
        var timer = new IslandTimer();
        timer.StartPomodoro(Now);
        var t = Now + IslandTimer.FocusLength;
        timer.Update(t);
        Assert.Equal(TimerMode.Break, timer.Mode);
        t += IslandTimer.BreakLength;
        timer.Update(t);
        Assert.Equal((TimerMode.Focus, 2), (timer.Mode, timer.Round));
    }

    [Fact]
    public void StopwatchCountsUpAndIgnoresClockGoingBack()
    {
        var timer = new IslandTimer();
        timer.StartStopwatch(Now);
        Assert.Equal("1:01:05", timer.Display(Now.AddSeconds(3665)));
        Assert.Equal("0:00", timer.Display(Now.AddMinutes(-5)));
    }

    [Fact]
    public void IslandShowsTimerEvenInDoNotDisturb()
    {
        var machine = new IslandStateMachine();
        var idle = IslandLayout.SizeFor(machine.Current(Now), false, false).Width;
        machine.Timer.StartCountdown(TimeSpan.FromMinutes(1), Now);
        var view = machine.Current(Now);
        Assert.Equal((IslandViewKind.Idle, "1:00"), (view.Kind, view.TimerText));
        Assert.True(IslandLayout.SizeFor(view, false, false).Width > idle);
        Assert.Equal(IslandViewKind.Timer, machine.Current(Now.AddMinutes(1)).Kind);
        // Süreyi kullanıcı kurdu: Rahatsız Etmeyin'de de görünür.
        machine.DoNotDisturb = true;
        var alert = machine.Current(Now.AddMinutes(1));
        Assert.Equal((IslandViewKind.Timer, false), (alert.Kind, alert.Tucked));
    }
}

public class FileShelfTests : IDisposable
{
    readonly string _folder = Path.Combine(Path.GetTempPath(), "gi-raf-" + Guid.NewGuid().ToString("N"));

    public void Dispose()
    {
        if (Directory.Exists(_folder)) Directory.Delete(_folder, true);
    }

    FileShelf Temp(params string[] paths)
    {
        var shelf = new FileShelf(Path.Combine(_folder, "shelf.json"));
        shelf.Add(paths);
        return shelf;
    }

    [Fact]
    public void DragSet_IsTheSelectionOnlyWhenTheDraggedFileIsInIt()
    {
        var shelf = Temp("a", "b", "c");
        shelf.Toggle("c");
        shelf.Toggle("A");
        Assert.Equal(new[] { "a", "c" }, shelf.Selected); // raf sırasıyla
        Assert.Equal(new[] { "a", "c" }, shelf.DragSet("c"));
        Assert.Equal(new[] { "b" }, shelf.DragSet("b"));
        shelf.Toggle("a");
        Assert.Equal(new[] { "c" }, shelf.Selected);
    }

    [Fact]
    public void Selection_ForgetsRemovedFilesAndIgnoresUnknownOnes()
    {
        var shelf = Temp("a", "b", "c");
        shelf.Toggle("yok");
        Assert.Empty(shelf.Selected);
        shelf.Toggle("a");
        shelf.Remove("a");
        shelf.Add(new[] { "a" });
        Assert.Empty(shelf.Selected);
        shelf.Toggle("b");
        shelf.Clear();
        shelf.Add(new[] { "b" });
        Assert.Empty(shelf.Selected);
    }

    [Fact]
    public void RemoveSelected_KeepsTheRest()
    {
        var shelf = Temp("a", "b", "c");
        shelf.Toggle("a");
        shelf.Toggle("c");
        shelf.RemoveSelected();
        Assert.Equal(new[] { "b" }, shelf.Paths);
        Assert.Empty(shelf.Selected);
    }

    [Fact]
    public void KeepsNewestFirstWithoutDuplicatesAndPersists()
    {
        var file = Path.Combine(Path.GetTempPath(), Guid.NewGuid().ToString("N"), "shelf.json");
        try
        {
            var shelf = new FileShelf(file);
            shelf.Add(["a", "b"]);
            shelf.Add(["B", "c", "C"]);
            Assert.Equal(new[] { "B", "c", "a" }, shelf.Paths);
            Assert.Equal(shelf.Paths, new FileShelf(file).Paths);
            shelf.Add(Enumerable.Range(0, 60).Select(i => $"f{i}"));
            Assert.Equal(FileShelf.Max, shelf.Paths.Count);
            shelf.Clear();
            Assert.Empty(new FileShelf(file).Paths);
            File.WriteAllText(file, "{bozuk");
            Assert.Empty(new FileShelf(file).Paths);
        }
        finally { Directory.Delete(Path.GetDirectoryName(file)!, true); }
    }
}

public class ClipboardHistoryTests
{
    [Fact]
    public void PinnedStayOnTopAndSurviveClear()
    {
        var history = new ClipboardHistory();
        history.Add("a");
        history.Add("b");
        history.Add("a");
        Assert.Equal(new[] { "a", "b" }, history.Items.Select(i => i.Text));
        history.TogglePin(history.Items[1]);
        history.Add("c");
        history.Add("b");
        Assert.Equal(new[] { "b", "c", "a" }, history.Items.Select(i => i.Text));
        for (int i = 0; i < 30; i++) history.Add("x" + i);
        Assert.Equal(ClipboardHistory.MaxRecent + 1, history.Items.Count);
        history.Clear();
        Assert.Equal("b", Assert.Single(history.Items).Text);
        history.Clear(keepPinned: false);
        Assert.Empty(history.Items);
    }

    [Fact]
    public void SkipsBlankAndHugeText()
    {
        var history = new ClipboardHistory();
        history.Add(null);
        history.Add(" \n");
        history.Add(new string('x', ClipboardHistory.MaxText + 1));
        Assert.Empty(history.Items);
        Assert.Equal("a b", ClipboardHistory.Preview("  a\r\n\tb "));
    }
}

public class CaptureUseTests
{
    [Fact]
    public void Describes() =>
        Assert.Equal("Mikrofon: Zoom\nKamera: Zoom, Teams", new CaptureUse(["Zoom", "zoom"], ["Zoom", "Teams"]).Describe());
}
