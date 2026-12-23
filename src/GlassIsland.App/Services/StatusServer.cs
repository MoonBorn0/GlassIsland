using System;
using System.IO;
using System.Net;
using System.Text;
using System.Threading.Tasks;
using GlassIsland.Core;

namespace GlassIsland.App.Services;

/// <summary>
/// http://localhost:47821/status adresine gelen durumları adada gösterir.
/// Örnek: POST {"source":"Codex","state":"running","text":"Test yazıyor","tokens":1200}
/// </summary>
internal sealed class StatusServer : IDisposable
{
    public const int Port = 47821;
    const int MaxBody = 64 * 1024, MaxHookBody = 1024 * 1024;
    const string Help = "GlassIsland durum adresi.\nPOST /status  {\"source\":\"Araç\",\"state\":\"running|done|error\",\"text\":\"...\",\"tokens\":123}\n";

    readonly IslandWindow _window;
    HttpListener? _listener;

    readonly ClaudeWatcher _claude;

    readonly AppSettings _settings;

    public StatusServer(IslandWindow window, ClaudeWatcher claude, AppSettings settings) =>
        (_window, _claude, _settings) = (window, claude, settings);

    public void Start()
    {
        try
        {
            _listener = new HttpListener();
            _listener.Prefixes.Add($"http://localhost:{Port}/");
            // Yalnızca "localhost": 127.0.0.1 öneki yönetici izni (URL ACL) ister.
            _listener.Start();
            _ = Task.Run(LoopAsync);
        }
        catch { _listener = null; /* port dolu ya da izin yok: özellik kapalı */ }
    }

    async Task LoopAsync()
    {
        while (_listener is { IsListening: true } l)
        {
            HttpListenerContext ctx;
            try { ctx = await l.GetContextAsync(); }
            catch { return; }
            _ = Task.Run(() => HandleAsync(ctx));
        }
    }

    /// <summary>İzin isteğini adada gösterir ve yanıtlanana kadar bekler. Boş yanıt: araç kendi sorusunu sorsun.</summary>
    async Task AskAsync(HttpListenerContext ctx, string source)
    {
        var req = ctx.Request;
        if (_settings.HookKey == "" || req.Headers[ClaudeHookInstaller.KeyHeader] != _settings.HookKey)
        {
            Reply(ctx, 403, "Geçersiz anahtar.\n");
            return;
        }
        // Rahatsız Etmeyin açıkken ya da yapay zekâ sayfası çıkarılmışken kart çıkmaz; isteği bekletmek yalnızca aracı oyalardı.
        if (_window.Machine.DoNotDisturb || !_window.Machine.ShowAi || ReadBody(req, MaxHookBody) is not { } body
            || !PermissionRequest.TryParse(source, body, out var request))
        {
            Reply(ctx, 200, "");
            return;
        }
        var queue = _window.Machine.Permissions;
        var ticket = queue.Add(request, DateTime.UtcNow);
        try { await ticket.Answered.WaitAsync(PermissionQueue.AnswerWindow); }
        catch (TimeoutException) { queue.Dismiss(ticket); }
        var answer = await ticket.Answered;
        if (answer != PermissionAnswer.None && source == "Claude") _claude.PermissionAnswered(request.SessionId);
        Reply(ctx, 200, PermissionRequest.Reply(ticket, answer), "application/json; charset=utf-8");
    }

    /// <summary>Gövde sınırı aşarsa null.</summary>
    static string? ReadBody(HttpListenerRequest req, int max)
    {
        if (req.ContentLength64 > max) return null;
        using var reader = new StreamReader(req.InputStream, Encoding.UTF8);
        var buf = new char[max + 1];
        int n = reader.ReadBlock(buf, 0, buf.Length);
        return n > max ? null : new string(buf, 0, n);
    }

    async Task HandleAsync(HttpListenerContext ctx)
    {
        try
        {
            var req = ctx.Request;
            string path = req.Url?.AbsolutePath.TrimEnd('/') ?? "";
            if (req.HttpMethod == "POST" && path is "/claude-permission" or "/codex-permission")
            {
                await AskAsync(ctx, path == "/claude-permission" ? "Claude" : "Codex");
                return;
            }
            if (req.HttpMethod == "POST" && path is "/status" or "/claude-hook" or "/claude-statusline")
            {
                if (ReadBody(req, path == "/claude-hook" ? MaxHookBody : MaxBody) is not { } body) { Reply(ctx, 413, "Gövde çok büyük\n"); return; }
                if (path == "/claude-statusline")
                {
                    var line = ClaudeStatusLine.Parse(body, DateTime.UtcNow, out var limits);
                    if (limits != null)
                        _ = _window.Dispatcher.BeginInvoke(() => { _window.Machine.SetLimits(limits); _window.Refresh(); });
                    Reply(ctx, 200, line);
                    return;
                }
                if (path == "/claude-hook")
                {
                    if (_claude.HandleHook(body)) Reply(ctx, 200, "");
                    else Reply(ctx, 400, "Geçersiz kanca.\n");
                    return;
                }
                if (!AiStatus.TryParse(body, DateTime.UtcNow, out var status))
                {
                    Reply(ctx, 400, "Geçersiz gövde.\n" + Help);
                    return;
                }
                _ = _window.Dispatcher.BeginInvoke(() => { _window.Machine.SetAi(status); _window.Refresh(); });
                Reply(ctx, 200, "ok\n");
            }
            else if (req.HttpMethod == "GET" && (path == "" || path == "/status"))
                Reply(ctx, 200, Help);
            else
                Reply(ctx, 404, Help);
        }
        catch { try { ctx.Response.Abort(); } catch { } }
    }

    static void Reply(HttpListenerContext ctx, int code, string text, string type = "text/plain; charset=utf-8")
    {
        var bytes = Encoding.UTF8.GetBytes(text);
        ctx.Response.StatusCode = code;
        ctx.Response.ContentType = type;
        ctx.Response.ContentLength64 = bytes.Length;
        ctx.Response.OutputStream.Write(bytes, 0, bytes.Length);
        ctx.Response.Close();
    }

    public void Dispose()
    {
        try { _listener?.Stop(); _listener?.Close(); } catch { }
        _listener = null;
    }
}
