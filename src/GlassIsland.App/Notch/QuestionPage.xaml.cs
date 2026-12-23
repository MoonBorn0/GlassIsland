using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using GlassIsland.Core;

namespace GlassIsland.App.Notch;

internal partial class QuestionPage : UserControl
{
    public event Action<PermissionTicket, IReadOnlyList<IReadOnlyCollection<int>>>? Answered;
    public event Action<PermissionTicket>? TerminalRequested;

    PermissionTicket? _ticket;
    HashSet<int>[] _selections = [];
    int _index;
    int _count;
    DateTime _guardUntil;

    UserQuestion Question => _ticket!.Request.Questions![_index];
    bool Last => _index == _selections.Length - 1;

    public QuestionPage()
    {
        InitializeComponent();
        Lang.Changed += UpdateTexts;
    }

    public void Update(PermissionTicket ticket, int count, bool canAnswer)
    {
        if (_ticket != ticket)
        {
            _ticket = ticket;
            _count = count;
            _index = 0;
            _guardUntil = default;
            _selections = ticket.Request.Questions!.Select(_ => new HashSet<int>()).ToArray();
            ShowQuestion();
        }
        else if (_count != count)
        {
            _count = count;
            UpdateTexts();
        }
        Actions.IsEnabled = Options.IsEnabled = canAnswer && DateTime.UtcNow >= _guardUntil;
    }

    void UpdateTexts()
    {
        if (_ticket == null) return;
        var request = _ticket.Request;
        TitleText.Text = Lang.F("{0} soruyor", request.Source) +
            (request.Folder is { Length: > 0 } folder ? $" · {folder}" : "");
        var position = _selections.Length > 1 ? $"{_index + 1}/{_selections.Length}" : "";
        CountText.Text = _count > 1
            ? (position.Length > 0 ? position + " · " : "") + Lang.F("{0} istek bekliyor", _count)
            : position;
        NextButton.Content = Last ? Lang.T("Gönder") : Lang.T("Sonraki");
    }

    void ShowQuestion()
    {
        UpdateTexts();
        var question = Question;
        var selection = _selections[_index];
        QuestionText.Text = question.Text;
        Hint.Visibility = question.MultiSelect ? Visibility.Visible : Visibility.Collapsed;
        BackButton.Visibility = _index > 0 ? Visibility.Visible : Visibility.Collapsed;
        NextButton.IsEnabled = question.Accepts(selection);
        Options.Children.Clear();
        for (int i = 0; i < question.Options.Count; i++)
        {
            var row = new ToggleButton
            {
                Style = (Style)Resources["Option"],
                DataContext = question.Options[i],
                Tag = question.MultiSelect ? "Multi" : null,
                IsChecked = selection.Contains(i),
            };
            row.Click += Option_Click;
            Options.Children.Add(row);
        }
        Scroll.ScrollToTop();
    }

    void Option_Click(object sender, RoutedEventArgs e)
    {
        var row = (ToggleButton)sender;
        int index = Options.Children.IndexOf(row);
        var selection = _selections[_index];
        if (row.IsChecked == true)
        {
            if (!Question.MultiSelect && selection.Count > 0)
            {
                ((ToggleButton)Options.Children[selection.Single()]).IsChecked = false;
                selection.Clear();
            }
            selection.Add(index);
        }
        else selection.Remove(index);
        NextButton.IsEnabled = Question.Accepts(selection);
    }

    void Move(int step)
    {
        _guardUntil = DateTime.UtcNow + PermissionQueue.ClickGuard;
        Actions.IsEnabled = Options.IsEnabled = false;
        _index += step;
        ShowQuestion();
    }

    void Back_Click(object sender, RoutedEventArgs e) => Move(-1);

    void Next_Click(object sender, RoutedEventArgs e)
    {
        if (!Last) Move(1);
        else if (_ticket is { } ticket) Answered?.Invoke(ticket, _selections.Select(s => s.ToArray()).ToArray());
    }

    void Terminal_Click(object sender, RoutedEventArgs e)
    {
        if (_ticket is { } ticket) TerminalRequested?.Invoke(ticket);
    }
}
