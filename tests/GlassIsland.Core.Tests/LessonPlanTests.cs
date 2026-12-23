using GlassIsland.Core;

namespace GlassIsland.Core.Tests;

public sealed class LessonPlanTests
{
    static readonly DateTime Now = new(2026, 12, 23, 13, 30, 0); // Çarşamba

    [Fact]
    public void ParseLesson_ParsesStandardTurkishWithPlace()
    {
        var lesson = LessonPlan.ParseLesson("Matematik pazartesi 09:00-10:30 B204");
        Assert.Equal(new Lesson("Matematik", DayOfWeek.Monday, new(9, 0), new(10, 30), "B204"), lesson);
    }

    [Fact]
    public void ParseLesson_WithoutPlaceDefaultsToEmpty()
    {
        var lesson = LessonPlan.ParseLesson("Lineer Cebir cuma 14:00-15:45");
        Assert.Equal(new Lesson("Lineer Cebir", DayOfWeek.Friday, new(14, 0), new(15, 45), ""), lesson);
    }

    [Theory]
    [InlineData("Matematik pazartesi 9:00-10:30", DayOfWeek.Monday)]
    [InlineData("Matematik PAZARTESİ 9:00-10:30", DayOfWeek.Monday)]
    [InlineData("Matematik pzt 9:00-10:30", DayOfWeek.Monday)]
    [InlineData("Matematik monday 9:00-10:30", DayOfWeek.Monday)]
    [InlineData("Matematik Mon 9:00-10:30", DayOfWeek.Monday)]
    [InlineData("Matematik salı 9:00-10:30", DayOfWeek.Tuesday)]
    [InlineData("Matematik sali 9:00-10:30", DayOfWeek.Tuesday)]
    [InlineData("Matematik SALI 9:00-10:30", DayOfWeek.Tuesday)]
    [InlineData("Matematik sal 9:00-10:30", DayOfWeek.Tuesday)]
    [InlineData("Matematik Tuesday 9:00-10:30", DayOfWeek.Tuesday)]
    [InlineData("Matematik tue 9:00-10:30", DayOfWeek.Tuesday)]
    [InlineData("Matematik çarşamba 9:00-10:30", DayOfWeek.Wednesday)]
    [InlineData("Matematik carsamba 9:00-10:30", DayOfWeek.Wednesday)]
    [InlineData("Matematik ÇARŞAMBA 9:00-10:30", DayOfWeek.Wednesday)]
    [InlineData("Matematik çar 9:00-10:30", DayOfWeek.Wednesday)]
    [InlineData("Matematik car 9:00-10:30", DayOfWeek.Wednesday)]
    [InlineData("Matematik wednesday 9:00-10:30", DayOfWeek.Wednesday)]
    [InlineData("Matematik wed 9:00-10:30", DayOfWeek.Wednesday)]
    [InlineData("Matematik perşembe 9:00-10:30", DayOfWeek.Thursday)]
    [InlineData("Matematik persembe 9:00-10:30", DayOfWeek.Thursday)]
    [InlineData("Matematik per 9:00-10:30", DayOfWeek.Thursday)]
    [InlineData("Matematik Thursday 9:00-10:30", DayOfWeek.Thursday)]
    [InlineData("Matematik thu 9:00-10:30", DayOfWeek.Thursday)]
    [InlineData("Matematik cuma 9:00-10:30", DayOfWeek.Friday)]
    [InlineData("Matematik cum 9:00-10:30", DayOfWeek.Friday)]
    [InlineData("Matematik FRİDAY 9:00-10:30", DayOfWeek.Friday)]
    [InlineData("Matematik fri 9:00-10:30", DayOfWeek.Friday)]
    [InlineData("Matematik cumartesi 9:00-10:30", DayOfWeek.Saturday)]
    [InlineData("Matematik CUMARTESİ 9:00-10:30", DayOfWeek.Saturday)]
    [InlineData("Matematik cmt 9:00-10:30", DayOfWeek.Saturday)]
    [InlineData("Matematik saturday 9:00-10:30", DayOfWeek.Saturday)]
    [InlineData("Matematik sat 9:00-10:30", DayOfWeek.Saturday)]
    [InlineData("Matematik pazar 9:00-10:30", DayOfWeek.Sunday)]
    [InlineData("Matematik paz 9:00-10:30", DayOfWeek.Sunday)]
    [InlineData("Matematik Sunday 9:00-10:30", DayOfWeek.Sunday)]
    [InlineData("Matematik sun 9:00-10:30", DayOfWeek.Sunday)]
    public void ParseLesson_RecognizesAllTurkishAndEnglishDays(string input, DayOfWeek expected)
    {
        var lesson = LessonPlan.ParseLesson(input);
        Assert.NotNull(lesson);
        Assert.Equal(expected, lesson.Day);
    }

    [Theory]
    [InlineData("Fizik pzt 9.00-10.30 Lab 2", 9, 0, 10, 30, "Lab 2")]
    [InlineData("Fizik pzt 09:00 - 10:30 Amfi", 9, 0, 10, 30, "Amfi")]
    [InlineData("Fizik pzt 9:05–11:15", 9, 5, 11, 15, "")]
    [InlineData("Fizik pzt 09.00 – 10.00   A  101  ", 9, 0, 10, 0, "A 101")]
    [InlineData("Salı Pazarı cuma 13:00-14:00 B1", 13, 0, 14, 0, "B1")]
    public void ParseLesson_HandlesTimeSeparatorsSpacesAndDayWordInName(
        string input, int sh, int sm, int eh, int em, string place)
    {
        var lesson = LessonPlan.ParseLesson(input);
        Assert.NotNull(lesson);
        Assert.Equal(new TimeOnly(sh, sm), lesson.Start);
        Assert.Equal(new TimeOnly(eh, em), lesson.End);
        Assert.Equal(place, lesson.Place);
    }

    [Fact]
    public void ParseLesson_EnforcesMaxLength()
    {
        var okName = new string('A', 60);
        var okPlace = new string('B', 60);
        Assert.NotNull(LessonPlan.ParseLesson($"{okName} pzt 09:00-10:00 {okPlace}"));

        var longName = new string('A', 61);
        var longPlace = new string('B', 61);
        Assert.Null(LessonPlan.ParseLesson($"{longName} pzt 09:00-10:00 B204"));
        Assert.Null(LessonPlan.ParseLesson($"Matematik pzt 09:00-10:00 {longPlace}"));
    }

    [Theory]
    [InlineData("")]
    [InlineData("   ")]
    [InlineData("pazartesi 09:00-10:30 B204")]
    [InlineData("Matematik 09:00-10:30 B204")]
    [InlineData("Matematik bugun 09:00-10:30")]
    [InlineData("Matematik pazartesi 10:30-10:30")]
    [InlineData("Matematik pazartesi 11:00-10:00")]
    [InlineData("Matematik pazartesi 24:00-25:00")]
    [InlineData("Matematik pazartesi 09:60-10:30")]
    [InlineData("Matematik pazartesi 9:0-10:30")]
    [InlineData("Matematik pazartesi 09:00")]
    [InlineData("Matematik pazartesi 09:00-10:30-11:00")]
    [InlineData("Matematik pazartesi 09:00-10:30abc")]
    public void ParseLesson_RejectsInvalidInput(string input)
    {
        Assert.Null(LessonPlan.ParseLesson(input));
    }

    [Fact]
    public void ParseExam_ParsesTurkishEnglishAndNumericDates()
    {
        Assert.Equal(new Exam("Fizik", new(2027, 1, 12, 14, 0, 0), true),
            LessonPlan.ParseExam("Fizik 12 Ocak 14:00", Now));
        Assert.Equal(new Exam("Fizik", new(2027, 1, 12, 0, 0, 0), false),
            LessonPlan.ParseExam("Fizik 12 Ocak", Now));
        Assert.Equal(new Exam("Fizik", new(2027, 1, 12, 0, 0, 0), false),
            LessonPlan.ParseExam("Fizik 12.01.2027", Now));
        Assert.Equal(new Exam("Fizik", new(2027, 1, 12, 14, 0, 0), true),
            LessonPlan.ParseExam("Fizik 12.01.2027 14:00", Now));
        Assert.Equal(new Exam("Physics", new(2027, 1, 12, 0, 0, 0), false),
            LessonPlan.ParseExam("Physics 12 January", Now));
        Assert.Equal(new Exam("Matematik 2", new(2027, 5, 15, 9, 30, 0), true),
            LessonPlan.ParseExam("Matematik 2 15 mayis 9.30", Now));
    }

    [Theory]
    [InlineData("Sınav 15 subat", 2)]
    [InlineData("Sınav 15 ŞUBAT", 2)]
    [InlineData("Sınav 15 NİSAN", 4)]
    [InlineData("Sınav 15 agustos", 8)]
    [InlineData("Sınav 15 eylul", 9)]
    [InlineData("Sınav 15 kasim", 11)]
    [InlineData("Sınav 15 aralik", 12)]
    [InlineData("Exam 15 FEB", 2)]
    [InlineData("Exam 15 sept", 9)]
    [InlineData("Exam 15 December", 12)]
    public void ParseExam_RecognizesTurkishAsciiAndEnglishMonths(string input, int expectedMonth)
    {
        var exam = LessonPlan.ParseExam(input, new DateTime(2026, 1, 1, 10, 0, 0));
        Assert.NotNull(exam);
        Assert.Equal(expectedMonth, exam.At.Month);
    }

    [Fact]
    public void ParseExam_WithoutYearCountsTodayAndRollsPastToNextYear()
    {
        // Bugün saat olmadan: bugün alınır.
        Assert.Equal(new Exam("Kimya", new(2026, 12, 23, 0, 0, 0), false),
            LessonPlan.ParseExam("Kimya 23 Aralık", Now));
        // Bugün ileriki saat: bugün alınır.
        Assert.Equal(new Exam("Kimya", new(2026, 12, 23, 16, 0, 0), true),
            LessonPlan.ParseExam("Kimya 23 Aralık 16:00", Now));
        // Bugün geçmiş saat (yıl yok): gelecek yıla taşınır.
        Assert.Equal(new Exam("Kimya", new(2027, 12, 23, 10, 0, 0), true),
            LessonPlan.ParseExam("Kimya 23 Aralık 10:00", Now));
        // Dün (yıl yok): gelecek yıl.
        Assert.Equal(new Exam("Kimya", new(2027, 12, 22, 0, 0, 0), false),
            LessonPlan.ParseExam("Kimya 22 Aralık", Now));
        // Bu yıl ileriki gün: bu yıl.
        Assert.Equal(new Exam("Kimya", new(2026, 12, 30, 0, 0, 0), false),
            LessonPlan.ParseExam("Kimya 30 Aralık", Now));
    }

    [Fact]
    public void ParseExam_Feb29WithoutYearFindsNextLeapYear()
    {
        // Artık yıl değil -> 2028.
        Assert.Equal(new Exam("Biyoloji", new(2028, 2, 29, 0, 0, 0), false),
            LessonPlan.ParseExam("Biyoloji 29 Şubat", Now));
        // 29 Şubat günü -> bugün sayılır.
        Assert.Equal(new Exam("Biyoloji", new(2028, 2, 29, 0, 0, 0), false),
            LessonPlan.ParseExam("Biyoloji 29 Şubat", new DateTime(2028, 2, 29, 15, 0, 0)));
        // 29 Şubat geçtikten sonra -> 2032.
        Assert.Equal(new Exam("Biyoloji", new(2032, 2, 29, 0, 0, 0), false),
            LessonPlan.ParseExam("Biyoloji 29 Şubat", new DateTime(2028, 3, 1, 9, 0, 0)));
        // 2100 artık yıl değil -> 2104.
        Assert.Equal(new Exam("Biyoloji", new(2104, 2, 29, 0, 0, 0), false),
            LessonPlan.ParseExam("Biyoloji 29 Şubat", new DateTime(2096, 3, 1, 9, 0, 0)));
    }

    [Theory]
    [InlineData("")]
    [InlineData("   ")]
    [InlineData("12 Ocak 14:00")]
    [InlineData("12.01.2027")]
    [InlineData("Fizik 31 Şubat")]
    [InlineData("Fizik 30 Şubat 2028")]
    [InlineData("Fizik 29 Şubat 2027")]
    [InlineData("Fizik 29.02.2027")]
    [InlineData("Fizik 31 Nisan")]
    [InlineData("Fizik 0 Ocak")]
    [InlineData("Fizik 32 Ocak")]
    [InlineData("Fizik 12.13.2027")]
    [InlineData("Fizik 12.00.2027")]
    [InlineData("Fizik 12.01.2026")]
    [InlineData("Fizik 22.12.2026")]
    [InlineData("Fizik 23.12.2026 10:00")]
    [InlineData("Fizik 12 Ocak 2026")]
    [InlineData("Fizik 12 Ocak 25:00")]
    [InlineData("Fizik 12 Ocak 14:60")]
    [InlineData("Fizik 12 BilinmeyenAy")]
    [InlineData("Fizik 12 Ocak 14:00 B204")]
    public void ParseExam_RejectsInvalidAndPastExplicitYearDates(string input)
    {
        Assert.Null(LessonPlan.ParseExam(input, Now));
    }

    [Fact]
    public void ParseExam_AcceptsTodayWithExplicitYearAndRejectsTooLongName()
    {
        Assert.Equal(new Exam("Fizik", new(2026, 12, 23, 0, 0, 0), false),
            LessonPlan.ParseExam("Fizik 23.12.2026", Now));
        Assert.Equal(new Exam("Fizik", new(2026, 12, 23, 14, 0, 0), true),
            LessonPlan.ParseExam("Fizik 23.12.2026 14:00", Now));
        Assert.Null(LessonPlan.ParseExam($"{new string('A', 61)} 12 Ocak", Now));
    }

    [Fact]
    public void Next_ReturnsNullWhenEmptyOrInvalid()
    {
        Assert.Null(LessonPlan.Next([], Now));
        Assert.Null(LessonPlan.Next([new("Bozuk", DayOfWeek.Wednesday, new(15, 0), new(14, 0))], Now));
    }

    [Fact]
    public void Next_PicksRunningLessonEndingFirst()
    {
        var longLesson = new Lesson("Uzun", DayOfWeek.Wednesday, new(13, 0), new(15, 0));
        var shortLesson = new Lesson("Kısa", DayOfWeek.Wednesday, new(13, 15), new(14, 0));
        var laterLesson = new Lesson("Sonraki", DayOfWeek.Wednesday, new(14, 0), new(15, 0));

        var next = LessonPlan.Next([longLesson, shortLesson, laterLesson], Now);
        Assert.NotNull(next);
        Assert.Equal(shortLesson, next!.Value.Lesson);
        Assert.True(next.Value.Running);
        Assert.Equal(new DateTime(2026, 12, 23, 13, 15, 0), next.Value.Start);
        Assert.Equal(new DateTime(2026, 12, 23, 14, 0, 0), next.Value.End);
    }

    [Fact]
    public void Next_ExactStartIsRunningAndExactEndMovesOn()
    {
        var first = new Lesson("Birinci", DayOfWeek.Wednesday, new(13, 30), new(14, 30));
        var second = new Lesson("İkinci", DayOfWeek.Wednesday, new(14, 30), new(15, 30));

        var atStart = LessonPlan.Next([first, second], new DateTime(2026, 12, 23, 13, 30, 0));
        Assert.Equal(first, atStart!.Value.Lesson);
        Assert.True(atStart.Value.Running);

        var atBoundary = LessonPlan.Next([first, second], new DateTime(2026, 12, 23, 14, 30, 0));
        Assert.Equal(second, atBoundary!.Value.Lesson);
        Assert.True(atBoundary.Value.Running);
    }

    [Fact]
    public void Next_WrapsToSameWeekdayNextWeekWhenPassedToday()
    {
        var morning = new Lesson("Sabah", DayOfWeek.Wednesday, new(9, 0), new(10, 30));
        var next = LessonPlan.Next([morning], Now);
        Assert.NotNull(next);
        Assert.Equal(morning, next!.Value.Lesson);
        Assert.False(next.Value.Running);
        Assert.Equal(new DateTime(2026, 12, 30, 9, 0, 0), next.Value.Start);
        Assert.Equal(new DateTime(2026, 12, 30, 10, 30, 0), next.Value.End);
    }

    [Fact]
    public void Next_FindsSoonestAcrossWeekBoundary()
    {
        var sunday = new DateTime(2026, 12, 27, 20, 0, 0);
        var monday = new Lesson("Pazartesi", DayOfWeek.Monday, new(9, 0), new(10, 0));
        var friday = new Lesson("Cuma", DayOfWeek.Friday, new(9, 0), new(10, 0));

        var next = LessonPlan.Next([friday, monday], sunday);
        Assert.Equal(monday, next!.Value.Lesson);
        Assert.Equal(new DateTime(2026, 12, 28, 9, 0, 0), next.Value.Start);
    }

    [Fact]
    public void DaysLeft_UsesWholeCalendarDays()
    {
        var lateNight = new DateTime(2026, 12, 23, 23, 50, 0);
        Assert.Equal(0, LessonPlan.DaysLeft(new Exam("A", new(2026, 12, 23, 23, 59, 0), true), lateNight));
        Assert.Equal(1, LessonPlan.DaysLeft(new Exam("B", new(2026, 12, 24, 8, 0, 0), true), lateNight));
        Assert.Equal(5, LessonPlan.DaysLeft(new Exam("C", new(2026, 12, 28, 0, 0, 0), false), lateNight));
        Assert.Equal(-1, LessonPlan.DaysLeft(new Exam("D", new(2026, 12, 22, 0, 0, 0), false), lateNight));
    }

    [Fact]
    public void Upcoming_FiltersPastAndSortsSoonestFirst()
    {
        var pastTimedToday = new Exam("Geçti", new(2026, 12, 23, 12, 0, 0), true);
        var pastUntimedYesterday = new Exam("Dün", new(2026, 12, 22, 0, 0, 0), false);
        var todayUntimed = new Exam("Bugün saatsiz", new(2026, 12, 23, 0, 0, 0), false);
        var todayLater = new Exam("Bugün sonra", new(2026, 12, 23, 16, 0, 0), true);
        var nextMonth = new Exam("Gelecek ay", new(2027, 1, 10, 10, 0, 0), true);

        var result = LessonPlan.Upcoming([nextMonth, pastTimedToday, todayLater, pastUntimedYesterday, todayUntimed], Now);
        Assert.Equal(new[] { todayUntimed, todayLater, nextMonth }, result);
    }
}

[Collection("Dil")]
public sealed class LessonPlanTextTests : IDisposable
{
    static readonly DateTime Now = new(2026, 12, 23, 13, 30, 0);

    public void Dispose() => Lang.Use("");

    [Fact]
    public void RemainingText_FormatsTurkishAndEnglish()
    {
        Lang.Use("");
        Assert.Equal("1 dk sonra", LessonPlan.RemainingText(Now.AddSeconds(20), Now));
        Assert.Equal("25 dk sonra", LessonPlan.RemainingText(Now.AddMinutes(25), Now));
        Assert.Equal("2 sa sonra", LessonPlan.RemainingText(Now.AddHours(2), Now));
        Assert.Equal("1 sa 30 dk sonra", LessonPlan.RemainingText(Now.AddMinutes(90), Now));
        Assert.Equal("Yarın", LessonPlan.RemainingText(Now.AddHours(26), Now));
        Assert.Equal("3 gün sonra", LessonPlan.RemainingText(Now.AddDays(3), Now));

        Lang.Use("en");
        Assert.Equal("in 25 min", LessonPlan.RemainingText(Now.AddMinutes(25), Now));
        Assert.Equal("in 2 h", LessonPlan.RemainingText(Now.AddHours(2), Now));
        Assert.Equal("in 1 h 30 min", LessonPlan.RemainingText(Now.AddMinutes(90), Now));
        Assert.Equal("Tomorrow", LessonPlan.RemainingText(Now.AddHours(26), Now));
        Assert.Equal("in 3 days", LessonPlan.RemainingText(Now.AddDays(3), Now));
    }

    [Fact]
    public void ExamDaysText_FormatsTurkishAndEnglish()
    {
        Lang.Use("");
        Assert.Equal("Bugün", LessonPlan.ExamDaysText(0));
        Assert.Equal("Yarın", LessonPlan.ExamDaysText(1));
        Assert.Equal("5 gün", LessonPlan.ExamDaysText(5));

        Lang.Use("en");
        Assert.Equal("Today", LessonPlan.ExamDaysText(0));
        Assert.Equal("Tomorrow", LessonPlan.ExamDaysText(1));
        Assert.Equal("5 d", LessonPlan.ExamDaysText(5));
    }
}
