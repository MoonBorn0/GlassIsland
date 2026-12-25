using GlassIsland.Core;

namespace GlassIsland.Core.Tests;

public class AiProgressTests
{
    static readonly DateTime T0 = new(2026, 12, 23, 10, 0, 0, DateTimeKind.Utc);

    static string ToolUse(string name, string inputJson, string id = "tu1") =>
        "{\"type\":\"assistant\",\"message\":{\"stop_reason\":\"tool_use\",\"content\":[{\"type\":\"tool_use\",\"id\":\"" + id + "\",\"name\":\"" + name + "\",\"input\":" + inputJson + "}]}}";

    [Fact]
    public void ResumedTurn_KeepsTheActiveStep()
    {
        var t = new TranscriptAccumulator();
        t.Add(ToolUse("update_plan", """{"items":[{"content":"Bir","status":"in_progress"},{"content":"İki","status":"pending"}]}"""));
        t.Add("""{"type":"assistant","message":{"stop_reason":"end_turn","content":[{"type":"text","text":"Arka planda sürüyor."}]}}""");
        Assert.Equal([AiStepState.Done, AiStepState.Pending], t.Progress.Steps.Select(s => s.State));

        // Arka plandaki iş bitti, tur kendiliğinden sürüyor
        t.Add("""{"type":"user","origin":{"kind":"task-notification"},"message":{"content":"<task-notification>"}}""");
        Assert.Equal([AiStepState.Active, AiStepState.Pending], t.Progress.Steps.Select(s => s.State));
        t.Add(ToolUse("update_plan", """{"advance":true}"""));
        Assert.Equal([AiStepState.Done, AiStepState.Active], t.Progress.Steps.Select(s => s.State));
    }

    [Fact]
    public void UpdatePlan_ItemsAdvanceDoneStartAndEndTurn()
    {
        var t = new TranscriptAccumulator();
        t.Add("""{"type":"user","timestamp":"2026-12-23T13:00:00+03:00","origin":{"kind":"human"},"message":{"content":"Plan yap"}}""");
        Assert.Equal(T0, t.Progress.StartedAt);
        Assert.Equal(AiActivity.None, t.Progress.Activity);
        Assert.Empty(t.Progress.Steps);

        t.Add(ToolUse("mcp__plan__update_plan", """{"items":[{"content":"Bir","status":"in_progress"},{"content":"   ","status":"pending"},{"content":"İki","status":"pending"},{"content":"Üç","status":"pending"},{"content":"Dört","status":"pending"}]}"""));
        Assert.Equal<AiStep>([
            new AiStep("Bir", AiStepState.Active),
            new AiStep("İki", AiStepState.Pending),
            new AiStep("Üç", AiStepState.Pending),
            new AiStep("Dört", AiStepState.Pending),
        ], t.Progress.Steps);
        Assert.Equal("1/4", t.Progress.Count);

        t.Add(ToolUse("mcp__plan__update_plan", """{"advance":true}"""));
        Assert.Equal([AiStepState.Done, AiStepState.Active, AiStepState.Pending, AiStepState.Pending],
            t.Progress.Steps.Select(s => s.State));

        t.Add(ToolUse("update_plan", """{"done":[2],"start":4}"""));
        Assert.Equal([AiStepState.Done, AiStepState.Done, AiStepState.Pending, AiStepState.Active],
            t.Progress.Steps.Select(s => s.State));

        // start tek başına gelince önceki Active adım Pending'e döner
        t.Add(ToolUse("update_plan", """{"start":3}"""));
        Assert.Equal([AiStepState.Done, AiStepState.Done, AiStepState.Active, AiStepState.Pending],
            t.Progress.Steps.Select(s => s.State));

        // Aralık dışı sayılar yok sayılır; done tek başına gelebilir
        var beforeBad = t.Progress;
        t.Add(ToolUse("update_plan", """{"done":[0,99,-1],"start":99}"""));
        Assert.Same(beforeBad, t.Progress);
        t.Add(ToolUse("update_plan", """{"done":[3],"start":4}"""));
        Assert.Equal([AiStepState.Done, AiStepState.Done, AiStepState.Done, AiStepState.Active],
            t.Progress.Steps.Select(s => s.State));

        // end_turn update_plan'ın son Active adımını Done yapar
        t.Add("""{"type":"assistant","message":{"stop_reason":"end_turn","content":[{"type":"text","text":"Bitti."}]}}""");
        Assert.All(t.Progress.Steps, s => Assert.Equal(AiStepState.Done, s.State));
    }

    [Fact]
    public void Snapshot_IsImmutableAndReusedWhenUnchanged()
    {
        var t = new TranscriptAccumulator();
        var initial = t.Progress;
        t.Add("""{"type":"system","message":"yok"}""");
        Assert.Same(initial, t.Progress);

        t.Add(ToolUse("Read", "{}"));
        var reading = t.Progress;
        Assert.Equal(AiActivity.Reading, reading.Activity);
        t.Add(ToolUse("Grep", "{}"));
        Assert.Same(reading, t.Progress);

        t.Add(ToolUse("update_plan", """{"items":[{"content":"İlk","status":"in_progress"}]}"""));
        var snap = t.Progress;
        Assert.Equal(AiActivity.Reading, snap.Activity); // plan aracı etkinliği değiştirmez
        t.Add(ToolUse("update_plan", """{"advance":true}"""));
        Assert.Equal(AiStepState.Active, snap.Steps[0].State); // eski anlık görüntü değişmedi
        Assert.Equal(AiStepState.Done, t.Progress.Steps[0].State);
    }

    [Fact]
    public void TodoWrite_ReplacesStepsAndIgnoresEndTurn()
    {
        var t = new TranscriptAccumulator();
        t.Add(ToolUse("TodoWrite", """{"todos":[{"content":"A","status":"completed"},{"content":"","status":"pending"},{"content":"B","status":"in_progress"}]}"""));
        Assert.Equal<AiStep>([new AiStep("A", AiStepState.Done), new AiStep("B", AiStepState.Active)], t.Progress.Steps);

        t.Add("""{"type":"assistant","message":{"stop_reason":"end_turn","content":[{"type":"text","text":"Tamam"}]}}""");
        Assert.Equal(AiStepState.Active, t.Progress.Steps[1].State);

        // Yeni gerçek istem TodoWrite adımlarını temizler
        t.Add("""{"type":"user","timestamp":"2026-12-23T10:05:00Z","message":{"content":"Yeni iş"}}""");
        Assert.Empty(t.Progress.Steps);
        Assert.Equal(T0.AddMinutes(5), t.Progress.StartedAt);
    }

    [Fact]
    public void TaskCreateAndUpdate_StartsNewListSurvivesPromptUntilAllDoneAndDeletes()
    {
        var t = new TranscriptAccumulator();
        t.Add(ToolUse("Edit", "{}"));
        t.Add(ToolUse("update_plan", """{"items":[{"content":"Eski","status":"in_progress"}]}"""));

        var beforeCreate = t.Progress;
        t.Add(ToolUse("TaskCreate", """{"subject":"Görev 1"}""", id: "c1"));
        Assert.Same(beforeCreate, t.Progress); // id henüz gelmedi, etkinlik de değişmedi

        t.Add("""{"type":"user","message":{"content":[{"type":"tool_result","tool_use_id":"c1","content":"ok"}]},"toolUseResult":{"task":{"id":"1","subject":"Görev 1"}}}""");
        Assert.Equal<AiStep>([new AiStep("Görev 1", AiStepState.Pending)], t.Progress.Steps);
        Assert.Equal(AiActivity.Editing, t.Progress.Activity);

        t.Add(ToolUse("TaskCreate", """{"subject":"Görev 2"}""", id: "c2"));
        t.Add("""{"type":"user","message":{"content":[{"type":"tool_result","tool_use_id":"c2","content":"ok"}]},"toolUseResult":{"task":{"id":"2","subject":"Görev 2"}}}""");
        Assert.Equal(2, t.Progress.Steps.Count);

        t.Add(ToolUse("TaskUpdate", """{"taskId":"1","status":"in_progress"}"""));
        Assert.Equal(AiStepState.Active, t.Progress.Steps[0].State);

        // status yoksa değişiklik olmaz
        var beforeNoStatus = t.Progress;
        t.Add(ToolUse("TaskUpdate", """{"taskId":"1"}"""));
        Assert.Same(beforeNoStatus, t.Progress);

        t.Add(ToolUse("TaskUpdate", """{"taskId":"1","status":"completed"}"""));
        Assert.Equal(AiStepState.Done, t.Progress.Steps[0].State);

        // Henüz hepsi Done değil: gerçek istem adımları korur, StartedAt ve Activity güncellenir
        t.Add("""{"type":"user","timestamp":"2026-12-23T10:10:00Z","origin":{"kind":"human"},"message":{"content":"Devam et"}}""");
        Assert.Equal(2, t.Progress.Steps.Count);
        Assert.Equal(T0.AddMinutes(10), t.Progress.StartedAt);
        Assert.Equal(AiActivity.None, t.Progress.Activity);

        // Silinen adım listeden çıkar; kalanların hepsi Done olunca sonraki gerçek istem temizler
        t.Add(ToolUse("TaskUpdate", """{"taskId":"2","status":"deleted"}"""));
        Assert.Equal<AiStep>([new AiStep("Görev 1", AiStepState.Done)], t.Progress.Steps);
        t.Add("""{"type":"user","timestamp":"2026-12-23T10:15:00Z","origin":{"kind":"human"},"message":{"content":"Başka konu"}}""");
        Assert.Empty(t.Progress.Steps);
    }

    [Fact]
    public void NonRealUserLines_DoNotClearProgress()
    {
        var t = new TranscriptAccumulator();
        t.Add("""{"type":"user","timestamp":"2026-12-23T10:00:00Z","message":{"content":[{"type":"text","text":"Başla"}]}}""");
        t.Add(ToolUse("Bash", "{}"));
        t.Add(ToolUse("update_plan", """{"items":[{"content":"Adım","status":"in_progress"}]}"""));
        var snap = t.Progress;

        t.Add("""{"type":"user","timestamp":"2026-12-23T10:01:00Z","isCompactSummary":true,"origin":{"kind":"human"},"message":{"content":"Özet"}}""");
        t.Add("""{"type":"user","timestamp":"2026-12-23T10:01:00Z","isMeta":true,"message":{"content":"Meta"}}""");
        t.Add("""{"type":"user","timestamp":"2026-12-23T10:01:00Z","isSidechain":true,"message":{"content":"Yan"}}""");
        t.Add("""{"type":"user","timestamp":"2026-12-23T10:01:00Z","origin":{"kind":"task-notification"},"message":{"content":"Alt ajan bitti"}}""");
        t.Add("""{"type":"user","timestamp":"2026-12-23T10:01:00Z","message":{"content":"<task-notification>bitti</task-notification>"}}""");
        t.Add("""{"type":"user","timestamp":"2026-12-23T10:01:00Z","origin":null,"message":{"content":[{"type":"text","text":"<local-command-stdout>ok</local-command-stdout>"}]}}""");
        t.Add("""{"type":"user","timestamp":"2026-12-23T10:01:00Z","message":{"content":[{"type":"tool_result","tool_use_id":"x","content":"ok"}]}}""");
        t.Add("""{"type":"user","timestamp":"2026-12-23T10:01:00Z","message":{"content":[{"type":"text","text":"[Request interrupted by user]"}]}}""");

        Assert.Same(snap, t.Progress);
        Assert.Equal(T0, t.Progress.StartedAt);
        Assert.Equal(AiActivity.Command, t.Progress.Activity);
        Assert.Single(t.Progress.Steps);

        // origin.kind == "human" metin "<" ile başlasa bile gerçek istemdir
        t.Add("""{"type":"user","timestamp":"2026-12-23T10:02:00Z","origin":{"kind":"human"},"message":{"content":"<div> düzelt"}}""");
        Assert.Equal(T0.AddMinutes(2), t.Progress.StartedAt);
        Assert.Equal(AiActivity.None, t.Progress.Activity);
        Assert.Empty(t.Progress.Steps);
    }

    [Theory]
    [InlineData("Read", AiActivity.Reading)]
    [InlineData("Grep", AiActivity.Reading)]
    [InlineData("Glob", AiActivity.Reading)]
    [InlineData("WebFetch", AiActivity.Reading)]
    [InlineData("WebSearch", AiActivity.Reading)]
    [InlineData("Edit", AiActivity.Editing)]
    [InlineData("Write", AiActivity.Editing)]
    [InlineData("NotebookEdit", AiActivity.Editing)]
    [InlineData("Bash", AiActivity.Command)]
    [InlineData("PowerShell", AiActivity.Command)]
    [InlineData("Agent", AiActivity.None)]
    public void Tools_MapToExpectedActivity(string tool, AiActivity expected)
    {
        var t = new TranscriptAccumulator();
        t.Add(ToolUse("Read", "{}"));
        t.Add(ToolUse(tool, "{}"));
        Assert.Equal(expected, t.Progress.Activity);
    }

    [Fact]
    public void MalformedJsonShapes_NeverThrow()
    {
        var claude = new TranscriptAccumulator();
        var codex = new CodexTranscript();
        string[] lines =
        [
            "", "{bozuk", "null", "[]", "123",
            """{"type":123}""",
            """{"type":"user","message":42,"origin":123,"timestamp":99,"isMeta":"evet"}""",
            """{"type":"user","message":{"content":[{"type":"tool_result","tool_use_id":5}]},"toolUseResult":"hata"}""",
            """{"type":"user","message":{"content":[{"type":"tool_result"}]},"toolUseResult":{"task":{"id":null,"subject":123}}}""",
            """{"type":"assistant","message":{"content":"dizi-değil","stop_reason":123}}""",
            """{"type":"assistant","message":{"content":[null,{"type":"tool_use","name":"update_plan","input":"bozuk"}]}}""",
            """{"type":"assistant","message":{"content":[{"type":"tool_use","name":"update_plan","input":{"items":[null,{"content":1,"status":2}]}}]}}""",
            """{"type":"assistant","message":{"content":[{"type":"tool_use","name":"update_plan","input":{"done":["a",999999999999],"start":"x"}}]}}""",
            """{"type":"assistant","message":{"content":[{"type":"tool_use","name":"TodoWrite","input":{"todos":null}}]}}""",
            """{"type":"assistant","message":{"content":[{"type":"tool_use","name":"TaskCreate","input":[]}]}}""",
            """{"type":"assistant","message":{"content":[{"type":"tool_use","name":"TaskUpdate","input":{"taskId":null,"status":42}}]}}""",
            """{"timestamp":123,"type":"response_item","payload":123}""",
            """{"type":"event_msg","payload":{"type":"item_completed","item":null}}""",
            """{"type":"event_msg","payload":{"type":42}}""",
        ];
        foreach (var line in lines)
        {
            claude.Add(line);
            codex.Add(line);
        }
        Assert.NotNull(claude.Progress);
        Assert.NotNull(codex.Progress);
    }

    [Fact]
    public void CodexTranscript_TracksStartedAtAndActivity()
    {
        var c = new CodexTranscript();
        c.Add("""{"timestamp":"2026-12-23T10:00:00Z","type":"event_msg","payload":{"type":"task_started"}}""");
        var s = c.ReadSession("c1", T0, T0)!;
        Assert.NotNull(s.Progress);
        Assert.Empty(s.Progress.Steps);
        Assert.Equal(((DateTime?)T0, AiActivity.None), (s.Progress.StartedAt, s.Progress.Activity));

        c.Add("""{"timestamp":"2026-12-23T10:00:05Z","type":"response_item","payload":{"type":"custom_tool_call","name":"exec_command"}}""");
        Assert.Equal(AiActivity.Command, c.ReadSession("c1", T0, T0)!.Progress!.Activity);

        c.Add("""{"timestamp":"2026-12-23T10:00:10Z","type":"event_msg","payload":{"type":"item_completed","item":{"type":"FileChange"}}}""");
        Assert.Equal(AiActivity.Editing, c.ReadSession("c1", T0, T0)!.Progress!.Activity);

        // wait çağrısı etkinliği değiştirmez
        c.Add("""{"timestamp":"2026-12-23T10:00:12Z","type":"response_item","payload":{"type":"function_call","name":"wait"}}""");
        c.Add("""{"timestamp":"2026-12-23T10:00:13Z","type":"response_item","payload":{"type":"custom_tool_call","name":"wait"}}""");
        Assert.Equal(AiActivity.Editing, c.ReadSession("c1", T0, T0)!.Progress!.Activity);

        c.Add("""{"timestamp":"2026-12-23T10:00:15Z","type":"event_msg","payload":{"type":"item_completed","item":{"type":"CommandExecution"}}}""");
        Assert.Equal(AiActivity.Command, c.ReadSession("c1", T0, T0)!.Progress!.Activity);

        // Yeni task_started etkinliği sıfırlar
        c.Add("""{"timestamp":"2026-12-23T10:01:00Z","type":"event_msg","payload":{"type":"task_started"}}""");
        Assert.Equal(((DateTime?)T0.AddMinutes(1), AiActivity.None), (c.Progress.StartedAt, c.Progress.Activity));
    }

    [Fact]
    public void ClaudeActivityTracker_ForwardsProgress()
    {
        var progress = new AiProgress([new AiStep("Adım", AiStepState.Active)], AiActivity.Editing, T0);
        var sessions = new Dictionary<string, ClaudeSession> { ["a"] = new(T0, true, 10, "p", null, progress) };
        var listed = ClaudeActivityTracker.List(sessions, new ClaudeHookTracker(), T0).Single();
        Assert.Same(progress, listed.Progress);
    }

    [Fact]
    public void SessionBook_UnseenLifecycleAndMarkSeen()
    {
        var book = new AiSessionBook();
        AiSession S(string id, AiState state, string? msg = null, DateTime? at = null) => new("Claude", id, "p", state, at ?? T0, msg);

        // İlk kez Done ya da Error görülen oturum asla unseen olmaz
        book.Update("Claude", [S("eski", AiState.Done, "Tamam"), S("bos", AiState.Done), S("hata", AiState.Error)], T0);
        Assert.Equal(AiMark.None, book.Mark(T0));
        book.Update("Claude", [S("bos", AiState.Done, "Sonradan geldi")], T0);
        Assert.Equal(AiMark.None, book.Mark(T0));
        book.MarkSeen(T0); // unseen yokken Seen başlatmaz
        Assert.Equal(AiMark.None, book.Mark(T0));

        // Running -> Done (mesajlı) -> Unseen -> MarkSeen -> 3 sn Seen -> None
        book.Update("Claude", [S("a", AiState.Running)], T0);
        book.Update("Claude", [S("a", AiState.Done, "Bitti")], T0.AddSeconds(1));
        Assert.Equal(AiMark.Unseen, book.Mark(T0.AddSeconds(1)));

        book.MarkSeen(T0.AddSeconds(2));
        Assert.Equal(AiMark.Seen, book.Mark(T0.AddSeconds(2)));
        Assert.Equal(AiMark.Seen, book.Mark(T0.AddSeconds(4)));
        Assert.Equal(AiMark.None, book.Mark(T0.AddSeconds(5)));

        // Aynı bitmiş oturum tekrar gelince yeniden Unseen olmaz
        book.Update("Claude", [S("a", AiState.Done, "Bitti")], T0.AddSeconds(6));
        Assert.Equal(AiMark.None, book.Mark(T0.AddSeconds(6)));

        // Running -> Done (mesaj henüz null) -> sonraki Update'te mesaj gelince Unseen
        book.Update("Claude", [S("b", AiState.Running)], T0.AddSeconds(10));
        book.Update("Claude", [S("b", AiState.Done)], T0.AddSeconds(11));
        Assert.Equal(AiMark.None, book.Mark(T0.AddSeconds(11)));
        book.Update("Claude", [S("b", AiState.Done, "Geldi")], T0.AddSeconds(12));
        Assert.Equal(AiMark.Unseen, book.Mark(T0.AddSeconds(12)));

        // Tekrar Running olursa unseen'den düşer
        book.Update("Claude", [S("b", AiState.Running)], T0.AddSeconds(13));
        Assert.Equal(AiMark.None, book.Mark(T0.AddSeconds(13)));

        // Waiting -> Error -> Unseen; süresi dolup defterden çıkınca düşer
        book.Update("Claude", [S("c", AiState.Waiting, at: T0)], T0.AddSeconds(14));
        book.Update("Claude", [S("c", AiState.Error, at: T0)], T0.AddSeconds(15));
        Assert.Equal(AiMark.Unseen, book.Mark(T0.AddSeconds(15)));
        book.Update("Claude", [], T0 + AiSessionBook.KeepFinished + TimeSpan.FromSeconds(1));
        Assert.Equal(AiMark.None, book.Mark(T0 + AiSessionBook.KeepFinished + TimeSpan.FromSeconds(1)));

        // Kaybolan açık oturum sonradan mesajıyla dönünce Unseen olur; Clear her şeyi sıfırlar
        book = new AiSessionBook();
        book.Update("Claude", [S("d", AiState.Running)], T0);
        book.Update("Claude", [], T0.AddSeconds(1));
        Assert.Equal(AiMark.None, book.Mark(T0.AddSeconds(1)));
        book.Update("Claude", [S("d", AiState.Done, "Sonuç")], T0.AddSeconds(2));
        Assert.Equal(AiMark.Unseen, book.Mark(T0.AddSeconds(2)));
        book.MarkSeen(T0.AddSeconds(3));
        book.Clear();
        Assert.Equal(AiMark.None, book.Mark(T0.AddSeconds(3)));
        Assert.Null(book.Working());
    }

    [Fact]
    public void SessionBook_WorkingPicksLatestStartedAtThenIdAndNullLast()
    {
        var book = new AiSessionBook();
        AiProgress P(DateTime? started) => new(Array.Empty<AiStep>(), AiActivity.None, started);

        // Progress olmayan, Waiting ve Done sayılmaz
        book.Update("Claude", [
            new("Claude", "yok", "p", AiState.Running, T0),
            new("Claude", "bekler", "p", AiState.Waiting, T0, Progress: P(T0.AddMinutes(9))),
            new("Claude", "bitti", "p", AiState.Done, T0, Progress: P(T0.AddMinutes(9))),
        ], T0);
        Assert.Null(book.Working());

        // Yalnızca null StartedAt varsa seçilir, eşitlikte Id ordinal
        book.Update("Claude", [
            new("Claude", "b", "p", AiState.Running, T0, Progress: P(null)),
            new("Claude", "a", "p", AiState.Running, T0, Progress: P(null)),
        ], T0);
        Assert.Equal("a", book.Working()!.Id);

        // Başlangıcı belli olan null'dan önce gelir; en yeni başlangıç kazanır; eşitlikte Id ordinal
        book.Update("Claude", [
            new("Claude", "null-id", "p", AiState.Running, T0, Progress: P(null)),
            new("Claude", "eski", "p", AiState.Running, T0, Progress: P(T0.AddMinutes(1))),
            new("Claude", "yeni-z", "p", AiState.Running, T0, Progress: P(T0.AddMinutes(5))),
            new("Claude", "yeni-b", "p", AiState.Running, T0, Progress: P(T0.AddMinutes(5))),
        ], T0);
        Assert.Equal("yeni-b", book.Working()!.Id);

        // Adım listesi olan, sonradan başlayan listesiz oturumun önünde kalır
        book.Update("Codex", [new("Codex", "x", "p", AiState.Running, T0, Progress: P(T0.AddMinutes(9)))], T0);
        book.Update("Claude", [new("Claude", "adimli", "p", AiState.Running, T0,
            Progress: new([new AiStep("Kodu yaz", AiStepState.Active)], AiActivity.None, T0))], T0);
        Assert.Equal("adimli", book.Working()!.Id);
    }

    [Fact]
    public void StateMachine_WorkAndMarkObeyShowAiAndStayInDoNotDisturb()
    {
        var m = new IslandStateMachine();
        var work = new AiSession("Claude", "a", "p", AiState.Running, T0, Progress: new(Array.Empty<AiStep>(), AiActivity.Reading, T0));
        m.Sessions.Update("Claude", [work, new("Claude", "b", "p", AiState.Running, T0)], T0);
        m.Sessions.Update("Claude", [work, new("Claude", "b", "p", AiState.Done, T0.AddSeconds(1), "Tamam")], T0.AddSeconds(1));

        var normal = m.Current(T0.AddSeconds(1));
        Assert.Equal("a", normal.Work?.Id);
        Assert.Equal(AiMark.Unseen, normal.Mark);

        m.DoNotDisturb = true;
        var dnd = m.Current(T0.AddSeconds(1));
        Assert.Equal("a", dnd.Work?.Id);
        Assert.Equal(AiMark.Unseen, dnd.Mark);

        m.DoNotDisturb = false;
        m.ShowAi = false;
        var hidden = m.Current(T0.AddSeconds(1));
        Assert.Null(hidden.Work);
        Assert.Equal(AiMark.None, hidden.Mark);
    }

    [Fact]
    public void Layout_SizesIdleAndMediaForWorkAndMarkAndCapsIdle()
    {
        var work = new AiSession("Claude", "a", "p", AiState.Running, T0, Progress: new(Array.Empty<AiStep>(), AiActivity.Command, T0));
        var media = new MediaInfo("Parça", "Sanatçı", IsPlaying: true);
        var dl = new DownloadInfo("dosya.zip", 50, 100, false);

        Assert.Equal((340.0, 32.0), IslandLayout.SizeFor(new IslandView(IslandViewKind.Idle, Work: work), false, false));
        Assert.Equal((242.0, 32.0), IslandLayout.SizeFor(new IslandView(IslandViewKind.Idle, Work: work, TimerText: "01:00"), false, false));
        Assert.Equal((264.0, 32.0), IslandLayout.SizeFor(new IslandView(IslandViewKind.Idle, Work: work, Download: dl), false, false));
        Assert.Equal((162.0, 32.0), IslandLayout.SizeFor(new IslandView(IslandViewKind.Idle, Mark: AiMark.Unseen), false, false));
        Assert.Equal((352.0, 32.0), IslandLayout.SizeFor(new IslandView(IslandViewKind.Idle, Work: work, Mark: AiMark.Seen), false, false));
        Assert.Equal((56.0, 6.0), IslandLayout.SizeFor(new IslandView(IslandViewKind.Idle, Work: work, Mark: AiMark.Unseen), false, fullscreen: true));

        var crowded = new IslandView(IslandViewKind.Idle, Media: media, Capture: new CaptureUse(["app"], []), Work: work, Mark: AiMark.Unseen);
        Assert.True(IslandLayout.SizeFor(crowded, false, false, pet: true).Width <= IslandLayout.PanelWidth);

        // Media: Secondary yokken +12, varken eklenmez
        var mPlain = new IslandView(IslandViewKind.Media, Media: media, Mark: AiMark.Unseen);
        Assert.Equal((312.0, 40.0), IslandLayout.SizeFor(mPlain, false, false));
        Assert.Equal((412.0, 40.0), IslandLayout.SizeFor(mPlain with { Lyrics = true }, false, false));
        var mWithSec = mPlain with { Secondary = new IslandSecondary(Ai: new AiStatus("Claude", AiState.Running, "", null, T0)) };
        Assert.Equal((334.0, 40.0), IslandLayout.SizeFor(mWithSec, false, false));

        // Tuck, Work ve Mark alanlarını korur
        var tuckedIdle = IslandLayout.Tuck(new IslandView(IslandViewKind.Ai, Work: work, Mark: AiMark.Unseen), media, lyrics: false);
        Assert.Equal((work, AiMark.Unseen), (tuckedIdle.Work, tuckedIdle.Mark));
        var tuckedLyrics = IslandLayout.Tuck(new IslandView(IslandViewKind.Ai, Work: work, Mark: AiMark.Seen), media, lyrics: true);
        Assert.Equal((work, AiMark.Seen), (tuckedLyrics.Work, tuckedLyrics.Mark));
    }
}
