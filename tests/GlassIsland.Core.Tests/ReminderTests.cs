using GlassIsland.Core;

namespace GlassIsland.Core.Tests;

public sealed class ReminderTests : IDisposable
{
    static readonly DateTime Now = new(2026, 12, 22, 14, 0, 0, DateTimeKind.Local);
    readonly string _dir = Directory.CreateTempSubdirectory("hatirlatma").FullName;
    NoteList Open() => new(Path.Combine(_dir, "notes.json"));

    [Theory]
    [InlineData("süt al @18:30", "süt al", "2026-12-22 18:30")]
    [InlineData("@18.30 süt al", "süt al", "2026-12-22 18:30")]
    [InlineData("süt @9:05 al", "süt al", "2026-12-23 09:05")]
    [InlineData("süt al @14:00", "süt al", "2026-12-23 14:00")]
    [InlineData("süt al @yarın 9:00", "süt al", "2026-12-23 09:00")]
    [InlineData("süt al @YARIN 21", "süt al", "2026-12-23 21:00")]
    [InlineData("süt al @yarin 9.15", "süt al", "2026-12-23 09:15")]
    [InlineData("çay @10dk", "çay", "2026-12-22 14:10")]
    [InlineData("çay @2 saat", "çay", "2026-12-22 16:00")]
    [InlineData("@18:30", "Hatırlatma", "2026-12-22 18:30")]
    [InlineData("tea @tomorrow 9:00", "tea", "2026-12-23 09:00")]
    [InlineData("tea @tomorrow 21", "tea", "2026-12-23 21:00")]
    [InlineData("tea @10min", "tea", "2026-12-22 14:10")]
    [InlineData("tea @10 mins", "tea", "2026-12-22 14:10")]
    [InlineData("tea @2h", "tea", "2026-12-22 16:00")]
    [InlineData("tea @2 hours", "tea", "2026-12-22 16:00")]
    [InlineData("tea @1 hour", "tea", "2026-12-22 15:00")]
    [InlineData("süt al", "süt al", null)]
    [InlineData("ali@18.30.com yaz", "ali@18.30.com yaz", null)]
    [InlineData("@25:00 @12:60", "@25:00 @12:60", null)]
    [InlineData("çay @0dk", "çay @0dk", null)]
    [InlineData("çay @99999999999dk", "çay @99999999999dk", null)]
    [InlineData("@9 kişi", "@9 kişi", null)]
    public void ParsesTimeInNote(string typed, string text, string? at)
    {
        var parsed = ReminderTime.Parse(typed, Now);
        Assert.Equal(text, parsed.Text);
        Assert.Equal(at, parsed.At?.ToString("yyyy-MM-dd HH:mm"));
    }

    [Fact]
    public void FormatsDay()
    {
        Assert.Equal("18:30", ReminderTime.Format(Now.Date.AddHours(18.5), Now));
        Assert.Equal("yarın 09:00", ReminderTime.Format(Now.Date.AddDays(1).AddHours(9), Now));
        Assert.Equal("24 Ara 09:00", ReminderTime.Format(Now.Date.AddDays(2).AddHours(9), Now));
    }

    [Fact]
    public void DueNoteIsReportedOnceEvenAfterRestart()
    {
        var now = Now.ToUniversalTime();
        var notes = Open();
        notes.Add("sonra", now.AddHours(1));
        notes.Add("biten", now);
        notes.Toggle(notes.Items[0]);
        notes.Add("şimdi", now);
        notes.Add("saatsiz");
        Assert.Empty(notes.TakeDue(now.AddSeconds(-1)));
        // Uygulama o saatte kapalıydı: açılınca bir kez haber verilir.
        notes = Open();
        Assert.Equal(new[] { "şimdi" }, notes.TakeDue(now));
        Assert.Empty(notes.TakeDue(now));
        Assert.Empty(Open().TakeDue(now));
        Assert.True(notes.Items.Single(i => i.Text == "şimdi").Reminded);
        Assert.Equal(new[] { "sonra" }, Open().TakeDue(now.AddHours(1)));
    }

    [Fact]
    public void ReminderCanBeMovedAndRemoved()
    {
        var now = Now.ToUniversalTime();
        var notes = Open();
        notes.Add("a", now);
        notes.TakeDue(now);
        notes.SetReminder(notes.Items[0], now.AddMinutes(10));
        Assert.Equal(now.AddMinutes(10), Open().Items[0].RemindAt);
        Assert.Single(notes.TakeDue(now.AddMinutes(10)));
        notes.SetReminder(notes.Items[0], null);
        Assert.Empty(notes.TakeDue(now.AddYears(1)));
        Assert.Equal(new NoteItem("a"), Open().Items[0]);
    }

    [Fact]
    public void AlertsUnderDoNotDisturbOneAfterAnother()
    {
        var now = Now.ToUniversalTime();
        var m = new IslandStateMachine { DoNotDisturb = true };
        m.Remind("bir");
        m.Remind("iki");
        m.ShowLevel(LevelKind.Volume, 0.5, now);
        Assert.Equal(IslandViewKind.Level, m.Current(now).Kind);
        // Süre ekrana geldiği anda başlar, araya giren görünüm yemez.
        now += IslandStateMachine.LevelDuration;
        var v = m.Current(now);
        Assert.Equal((IslandViewKind.Reminder, "bir", false), (v.Kind, v.Reminder, v.Tucked));
        Assert.Equal("bir", m.Current(now + IslandStateMachine.ReminderDuration - TimeSpan.FromSeconds(1)).Reminder);
        now += IslandStateMachine.ReminderDuration;
        Assert.Equal("iki", m.Current(now).Reminder);
        m.DismissReminder();
        Assert.Equal(IslandViewKind.Idle, m.Current(now).Kind);
    }

    public void Dispose() => Directory.Delete(_dir, true);
}
