using GlassIsland.Core;

namespace GlassIsland.Core.Tests;

public class CountdownTests
{
    static readonly DateTime Now = new(2026, 12, 23, 12, 0, 0); // Çarşamba

    [Fact]
    public void NextLessonSoonWinsEvenWhileAnotherLessonIsRunning()
    {
        var lessons = new[]
        {
            new Lesson("Süren", DayOfWeek.Wednesday, new(11, 0), new(13, 0)),
            new Lesson("Sonraki", DayOfWeek.Wednesday, new(12, 30), new(14, 0)),
        };
        Assert.Equal(new Countdown("Sonraki", "30 dk", true), LessonPlan.CountdownFor(lessons, Array.Empty<Exam>(), Now));
    }

    [Fact]
    public void TimedExamWinsSoonTieAndLongerSoonRoundsUp()
    {
        var lessons = new[] { new Lesson("Ders", DayOfWeek.Wednesday, new(12, 30), new(14, 0)) };
        var exams = new[] { new Exam("Sınav", Now.AddMinutes(30), true) };
        Assert.Equal(new Countdown("Sınav", "30 dk", true), LessonPlan.CountdownFor(lessons, exams, Now));
        Assert.Equal("1 dk", LessonPlan.CountdownFor(Array.Empty<Lesson>(), new[] { new Exam("Sınav", Now.AddSeconds(1), true) }, Now)!.Left);
    }

    [Fact]
    public void ExamCountdownCoversTodayTomorrowDaysAndWeekWrap()
    {
        Assert.Equal(new Countdown("Saatli", "2 sa 30 dk", false), LessonPlan.CountdownFor(Array.Empty<Lesson>(), new[] { new Exam("Saatli", Now.AddHours(2.5), true) }, Now));
        Assert.Equal(new Countdown("Bugün", "bugün", false), LessonPlan.CountdownFor(Array.Empty<Lesson>(), new[] { new Exam("Bugün", Now.Date, false) }, Now));
        Assert.Equal(new Countdown("Yarın", "yarın", false), LessonPlan.CountdownFor(Array.Empty<Lesson>(), new[] { new Exam("Yarın", Now.Date.AddDays(1), false) }, Now));
        var monday = new Exam("Pazartesi", Now.Date.AddDays(5), false);
        Assert.Equal(new Countdown("Pazartesi", "5 gün", false), LessonPlan.CountdownFor(Array.Empty<Lesson>(), new[] { monday }, Now));
    }

    [Fact]
    public void PassedTimedExamIsSkippedAndFourteenDayEdgeIsIncluded()
    {
        var exams = new[]
        {
            new Exam("Geçti", Now.AddMinutes(-1), true),
            new Exam("Sınır", Now.Date.AddDays(14), false),
            new Exam("Dışarıda", Now.Date.AddDays(15), false),
        };
        Assert.Equal(new Countdown("Sınır", "14 gün", false), LessonPlan.CountdownFor(Array.Empty<Lesson>(), exams, Now));
        Assert.Null(LessonPlan.CountdownFor(Array.Empty<Lesson>(), new[] { exams[0], exams[2] }, Now));
    }

    [Fact]
    public void SoonExamWithinCalendarWindowTakesPriorityOverDayCountdown()
    {
        var exam = new Exam("Sınav", Now.AddMinutes(60), true);
        Assert.Equal(new Countdown("Sınav", "60 dk", true), LessonPlan.CountdownFor(Array.Empty<Lesson>(), new[] { exam }, Now));
    }
}
