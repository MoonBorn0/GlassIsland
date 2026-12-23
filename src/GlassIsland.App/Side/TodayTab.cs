using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Threading;
using GlassIsland.Core;
using Color = System.Windows.Media.Color;
using Orientation = System.Windows.Controls.Orientation;
using Panel = System.Windows.Controls.Panel;
using TextBox = System.Windows.Controls.TextBox;
using UserControl = System.Windows.Controls.UserControl;

namespace GlassIsland.App.Side;

/// <summary>Kenar çubuğunun Bugün sekmesi: sıradaki ders, sınavlar, yapışkan notlar, takvim, notlar ve ders programı.</summary>
internal sealed class TodayTab : UserControl, ISideTab
{
    static readonly SolidColorBrush WarningDark = Freeze(Color.FromRgb(0xFF, 0xB5, 0x47));
    static readonly SolidColorBrush WarningLight = Freeze(Color.FromRgb(0xB8, 0x6B, 0x00));
    static readonly DayOfWeek[] WeekOrder =
    [
        DayOfWeek.Monday, DayOfWeek.Tuesday, DayOfWeek.Wednesday,
        DayOfWeek.Thursday, DayOfWeek.Friday, DayOfWeek.Saturday, DayOfWeek.Sunday,
    ];

    readonly SideContext _context;
    readonly DispatcherTimer _timer = new() { Interval = TimeSpan.FromSeconds(15) };

    readonly Border _addInput, _noteInput;
    readonly TextBox _addBox, _noteBox;
    readonly TextBlock _addExamples, _addError, _notesHeading;

    readonly StackPanel _addSection = new(), _nextSection = new(), _examsSection = new(),
        _calendarSection = new(), _notesSection = new(), _notesList = new(), _lessonsSection = new();

    readonly StickySection _sticky;

    readonly StackPanel _narrowStack = new(), _wideLeft = new(), _wideRight = new();
    readonly ScrollViewer _narrowScroll;
    readonly Grid _wideGrid = new();

    IReadOnlyList<Exam> _shownExams = Array.Empty<Exam>();
    IReadOnlyList<CalendarEvent> _calendarEvents = Array.Empty<CalendarEvent>();
    string? _calendarLabel, _calendarError;
    DateTime _lastDay;
    int _calendarGen;
    bool _shown, _layoutSet, _wide;
    bool _storeStale = true, _notesStale = true, _calendarStale = true;

    public TodayTab(SideContext context)
    {
        _context = context;
        _sticky = new StickySection(context);

        _addInput = SideUi.Input(Lang.T("Ders ya da sınav ekle"), SubmitAdd, out _addBox);
        _addInput.Margin = new Thickness(0, 0, 0, 2);
        _addExamples = SideUi.Hint(Lang.T("Örnek: Matematik pazartesi 09:00-10:30 B204 · Fizik 12 Ocak 14:00"));
        _addExamples.FontSize = 11.5;
        _addExamples.Opacity = 0.55;
        _addExamples.Margin = new Thickness(8, 2, 8, 6);
        _addError = SideUi.Hint("");
        _addError.Visibility = Visibility.Collapsed;
        _addError.Margin = new Thickness(8, 0, 8, 8);
        _addBox.TextChanged += (_, _) => _addError.Visibility = Visibility.Collapsed;
        _addSection.Children.Add(_addInput);
        _addSection.Children.Add(_addExamples);
        _addSection.Children.Add(_addError);

        _notesHeading = SideUi.Heading(Lang.T("Notlar"));
        _noteInput = SideUi.Input(Lang.T("Not ekle. Hatırlatma için sonuna @18:30 yaz"), SubmitNote, out _noteBox);
        _noteInput.Margin = new Thickness(0, 6, 0, 8);
        _notesSection.Children.Add(_notesHeading);
        _notesSection.Children.Add(_notesList);
        _notesSection.Children.Add(_noteInput);

        _narrowScroll = SideUi.Scroll(_narrowStack);
        _wideGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(45, GridUnitType.Star) });
        _wideGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(16) });
        _wideGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(55, GridUnitType.Star) });
        var leftScroll = SideUi.Scroll(_wideLeft);
        var rightScroll = SideUi.Scroll(_wideRight);
        Grid.SetColumn(leftScroll, 0);
        Grid.SetColumn(rightScroll, 2);
        _wideGrid.Children.Add(leftScroll);
        _wideGrid.Children.Add(rightScroll);

        _timer.Tick += (_, _) => OnTick();
        _context.Store.Changed += OnStoreChanged;
        _context.Notes.Changed += OnNotesChanged;
        // Takvim olayı arka plan iş parçacığından gelebilir.
        _context.Calendar.Changed += () => Dispatcher.BeginInvoke(OnCalendarChanged);
    }

    public void Shown()
    {
        _shown = true;
        _sticky.Start();
        _timer.Start();
        var now = DateTime.Now;
        if (_lastDay != now.Date)
        {
            _storeStale = _notesStale = _calendarStale = true;
            _lastDay = now.Date;
        }
        if (_storeStale) RebuildStore(now);
        else RefreshTimes(now);
        if (_notesStale) RebuildNotes(now);
        if (_calendarStale) RefreshCalendarAsync(now);
    }

    public void Hidden()
    {
        _shown = false;
        _sticky.Stop();
        _timer.Stop();
    }

    public void SetWide(bool wide)
    {
        if (_layoutSet && _wide == wide) return;
        _layoutSet = true;
        _wide = wide;
        var focused = _addBox.IsKeyboardFocused ? _addBox : _noteBox.IsKeyboardFocused ? _noteBox : null;
        Detach(_addSection, _nextSection, _examsSection, _sticky, _calendarSection, _notesSection, _lessonsSection);
        if (wide)
        {
            Add(_wideLeft, _addSection, _nextSection, _examsSection, _lessonsSection);
            Add(_wideRight, _sticky, _calendarSection, _notesSection);
            Content = _wideGrid;
        }
        else
        {
            Add(_narrowStack, _addSection, _nextSection, _examsSection, _sticky, _calendarSection, _notesSection, _lessonsSection);
            Content = _narrowScroll;
        }
        focused?.Focus();
    }

    public bool Back() => _sticky.Back();

    void OnStoreChanged()
    {
        if (!Dispatcher.CheckAccess()) { Dispatcher.BeginInvoke(OnStoreChanged); return; }
        _storeStale = true;
        if (_shown) RebuildStore(DateTime.Now);
    }

    void OnNotesChanged()
    {
        if (!Dispatcher.CheckAccess()) { Dispatcher.BeginInvoke(OnNotesChanged); return; }
        _notesStale = true;
        if (_shown) RebuildNotes(DateTime.Now);
    }

    void OnCalendarChanged()
    {
        _calendarStale = true;
        if (_shown) RefreshCalendarAsync(DateTime.Now);
    }

    void OnTick()
    {
        if (!_shown) return;
        var now = DateTime.Now;
        if (now.Date != _lastDay)
        {
            _lastDay = now.Date;
            RebuildStore(now);
            RebuildNotes(now);
            RefreshCalendarAsync(now);
            return;
        }
        RefreshTimes(now);
    }

    void RefreshTimes(DateTime now)
    {
        RebuildNext(now);
        var upcoming = LessonPlan.Upcoming(_context.Store.Data.Exams, now);
        if (upcoming.Count != _shownExams.Count || !upcoming.SequenceEqual(_shownExams))
            RebuildExams(now);
    }

    void RebuildStore(DateTime now)
    {
        _storeStale = false;
        RebuildNext(now);
        RebuildExams(now);
        RebuildLessons(now);
    }

    void RebuildNext(DateTime now)
    {
        _nextSection.Children.Clear();
        if (LessonPlan.Next(_context.Store.Data.Lessons, now) is not { } next)
        {
            _nextSection.Visibility = Visibility.Collapsed;
            return;
        }
        _nextSection.Visibility = Visibility.Visible;

        var body = new StackPanel();
        body.Children.Add(SideUi.Text(next.Lesson.Name, 17, bold: true));

        var range = string.Format(Lang.Culture, "{0:HH:mm}-{1:HH:mm}", next.Lesson.Start, next.Lesson.End);
        var detail = string.IsNullOrEmpty(next.Lesson.Place) ? range : $"{range} · {next.Lesson.Place}";
        var detailBlock = SideUi.Text(detail, 12.5, 0.72);
        detailBlock.Margin = new Thickness(0, 3, 0, 0);
        body.Children.Add(detailBlock);

        var statusText = next.Running
            ? Lang.F("Şu an, {0:HH:mm} biter", next.End)
            : LessonPlan.RemainingText(next.Start, now);
        var status = SideUi.Text(statusText, 12.5, next.Running ? 1 : 0.85, bold: next.Running);
        status.Margin = new Thickness(0, 6, 0, 0);
        if (next.Running) status.SetResourceReference(TextBlock.ForegroundProperty, "AccentBrush");
        body.Children.Add(status);

        _nextSection.Children.Add(SideUi.Card(body));
    }

    void RebuildExams(DateTime now)
    {
        _examsSection.Children.Clear();
        _examsSection.Children.Add(SideUi.Heading(Lang.T("Sınavlar")));
        var upcoming = LessonPlan.Upcoming(_context.Store.Data.Exams, now);
        _shownExams = upcoming;
        if (upcoming.Count == 0)
        {
            _examsSection.Children.Add(SideUi.Hint(Lang.T("Yaklaşan sınav yok")));
            return;
        }
        var warn = WarningBrush();
        foreach (var exam in upcoming)
        {
            int days = LessonPlan.DaysLeft(exam, now);
            string format = exam.At.Year == now.Year
                ? (exam.HasTime ? "d MMMM ddd HH:mm" : "d MMMM ddd")
                : (exam.HasTime ? "d MMM yyyy HH:mm" : "d MMM yyyy");
            var right = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
            var leftText = SideUi.Text(LessonPlan.ExamDaysText(days), 12.5, bold: true);
            leftText.Margin = new Thickness(8, 0, 6, 0);
            if (days <= 3) leftText.Foreground = warn;
            right.Children.Add(leftText);
            right.Children.Add(SideUi.IconButton("\uE711", Lang.T("Kaldır"), () => RemoveExam(exam)));
            _examsSection.Children.Add(SideUi.Row(exam.Name, exam.At.ToString(format, Lang.Culture), null, right, null));
        }
    }

    void RefreshCalendarAsync(DateTime now)
    {
        _calendarStale = false;
        int gen = ++_calendarGen;
        if (_context.Calendar.Label == null)
        {
            _calendarLabel = null;
            _calendarError = null;
            _calendarEvents = Array.Empty<CalendarEvent>();
            RenderCalendar(now);
            return;
        }
        if (_calendarSection.Children.Count == 0)
            _calendarSection.Children.Add(SideUi.Heading(Lang.T("Takvim")));

        var from = now.Date;
        var to = from.AddDays(2);
        _ = Task.Run(() =>
        {
            IReadOnlyList<CalendarEvent> events;
            string? label, error;
            try
            {
                label = _context.Calendar.Label;
                events = label != null ? _context.Calendar.Events(from, to) : Array.Empty<CalendarEvent>();
                error = _context.Calendar.Error;
            }
            catch
            {
                label = _context.Calendar.Label;
                events = Array.Empty<CalendarEvent>();
                error = null;
            }
            Dispatcher.BeginInvoke(() =>
            {
                if (gen != _calendarGen) return;
                _calendarLabel = label;
                _calendarError = error;
                _calendarEvents = events;
                RenderCalendar(DateTime.Now);
            });
        });
    }

    void RenderCalendar(DateTime now)
    {
        _calendarSection.Children.Clear();
        _calendarSection.Children.Add(SideUi.Heading(Lang.T("Takvim")));
        if (_calendarLabel == null)
        {
            _calendarSection.Children.Add(SideUi.Hint(Lang.T("Takvim bağlı değil. Adanın takvim sayfasından bağlayabilirsin.")));
            return;
        }
        if (_calendarEvents.Count == 0)
        {
            _calendarSection.Children.Add(SideUi.Hint(string.IsNullOrEmpty(_calendarError)
                ? Lang.T("Bugün ve yarın etkinlik yok")
                : _calendarError));
            return;
        }
        foreach (var ev in _calendarEvents)
        {
            var day = ev.Start.Date <= now.Date ? Lang.T("Bugün") : Lang.T("Yarın");
            var time = ev.AllDay
                ? Lang.T("Tüm gün")
                : ev.End > ev.Start
                    ? string.Format(Lang.Culture, "{0:HH:mm}-{1:HH:mm}", ev.Start, ev.End)
                    : ev.Start.ToString("HH:mm", Lang.Culture);
            var location = ev.Location?.Trim();
            var subtitle = string.IsNullOrEmpty(location) ? $"{day} · {time}" : $"{day} · {time} · {location}";
            var row = SideUi.Row(ev.Title, subtitle, null, null, null);
            if (!ev.AllDay && ev.End <= now) row.Opacity = 0.55;
            _calendarSection.Children.Add(row);
        }
    }

    void RebuildNotes(DateTime now)
    {
        _notesStale = false;
        _notesList.Children.Clear();
        var open = _context.Notes.Items.Where(n => !n.Done).ToList();
        if (open.Count == 0)
        {
            _notesList.Children.Add(SideUi.Hint(Lang.T("Açık not yok")));
            return;
        }
        var warn = WarningBrush();
        foreach (var item in open)
        {
            var check = SideUi.IconButton("\uEA3A", Lang.T("Yapıldı"), () => _context.Notes.Toggle(item));
            UIElement? right = null;
            if (item.RemindAt is { } at)
            {
                var time = SideUi.Text(ReminderTime.Format(at.ToLocalTime(), now), 11.5, item.Reminded ? 1 : 0.65);
                time.Margin = new Thickness(8, 0, 2, 0);
                if (item.Reminded) time.Foreground = warn;
                right = time;
            }
            var row = SideUi.Row(item.Text, null, check, right, null);
            row.ToolTip = item.Text;
            _notesList.Children.Add(row);
        }
    }

    void RebuildLessons(DateTime now)
    {
        _lessonsSection.Children.Clear();
        _lessonsSection.Children.Add(SideUi.Heading(Lang.T("Ders programı")));
        var lessons = _context.Store.Data.Lessons;
        if (lessons.Count == 0)
        {
            _lessonsSection.Children.Add(SideUi.Hint(Lang.T("Henüz ders eklenmedi")));
            return;
        }
        foreach (var day in WeekOrder)
        {
            var ofDay = lessons.Where(l => l.Day == day).OrderBy(l => l.Start).ThenBy(l => l.End).ToList();
            if (ofDay.Count == 0) continue;
            var dayName = Lang.Culture.DateTimeFormat.GetDayName(day);
            if (dayName.Length > 0) dayName = char.ToUpper(dayName[0], Lang.Culture) + dayName[1..];
            var dayHeader = SideUi.Text(dayName, 11.5, day == now.DayOfWeek ? 0.95 : 0.55, bold: true);
            dayHeader.Margin = new Thickness(8, 8, 8, 2);
            if (day == now.DayOfWeek) dayHeader.SetResourceReference(TextBlock.ForegroundProperty, "AccentBrush");
            _lessonsSection.Children.Add(dayHeader);
            foreach (var lesson in ofDay)
            {
                var range = string.Format(Lang.Culture, "{0:HH:mm}-{1:HH:mm}", lesson.Start, lesson.End);
                var subtitle = string.IsNullOrEmpty(lesson.Place) ? range : $"{range} · {lesson.Place}";
                var remove = SideUi.IconButton("\uE711", Lang.T("Kaldır"), () => RemoveLesson(lesson));
                _lessonsSection.Children.Add(SideUi.Row(lesson.Name, subtitle, null, remove, null));
            }
        }
    }

    bool SubmitAdd(string text)
    {
        if (string.IsNullOrWhiteSpace(text)) return false;
        if (LessonPlan.ParseLesson(text) is { } lesson)
        {
            _addError.Visibility = Visibility.Collapsed;
            _context.Store.Update(d => d.Lessons.Add(lesson));
            return true;
        }
        if (LessonPlan.ParseExam(text, DateTime.Now) is { } exam)
        {
            _addError.Visibility = Visibility.Collapsed;
            _context.Store.Update(d => d.Exams.Add(exam));
            return true;
        }
        _addError.Text = Lang.T("Anlaşılamadı. Ders için gün ve saat (pazartesi 09:00-10:30), sınav için tarih (12 Ocak 14:00) yaz.");
        _addError.Foreground = WarningBrush();
        _addError.Visibility = Visibility.Visible;
        return false;
    }

    bool SubmitNote(string text)
    {
        var (note, at) = ReminderTime.Parse(text, DateTime.Now);
        return _context.Notes.Add(note, at?.ToUniversalTime());
    }

    void RemoveExam(Exam exam) => _context.Store.Update(d =>
    {
        int i = d.Exams.FindIndex(x => ReferenceEquals(x, exam));
        if (i >= 0) d.Exams.RemoveAt(i);
        else d.Exams.Remove(exam);
    });

    void RemoveLesson(Lesson lesson) => _context.Store.Update(d =>
    {
        int i = d.Lessons.FindIndex(x => ReferenceEquals(x, lesson));
        if (i >= 0) d.Lessons.RemoveAt(i);
        else d.Lessons.Remove(lesson);
    });

    SolidColorBrush WarningBrush() =>
        Window.GetWindow(this)?.Foreground is SolidColorBrush b && b.Color.R < 128 ? WarningLight : WarningDark;

    static SolidColorBrush Freeze(Color color)
    {
        var brush = new SolidColorBrush(color);
        brush.Freeze();
        return brush;
    }

    static void Detach(params FrameworkElement[] elements)
    {
        foreach (var element in elements)
            if (element.Parent is Panel parent) parent.Children.Remove(element);
    }

    static void Add(Panel target, params UIElement[] elements)
    {
        foreach (var element in elements) target.Children.Add(element);
    }
}
