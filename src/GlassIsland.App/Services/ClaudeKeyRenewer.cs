using System;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;

namespace GlassIsland.App.Services;

/// <summary>
/// Süresi dolan Claude girişini Claude Code'un kendisine yeniletir: `claude -p /usage` token harcamaz ama
/// anahtarı yenileyip dosyaya yazar. Masaüstü uygulaması bu dosyayı yenilemediği için gerekir.
/// </summary>
internal static class ClaudeKeyRenewer
{
    static string? ClaudePath()
    {
        var home = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
        var npm = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "npm");
        var dirs = new[] { Path.Combine(home, ".local", "bin"), npm }
            .Concat((Environment.GetEnvironmentVariable("PATH") ?? "").Split(Path.PathSeparator, StringSplitOptions.RemoveEmptyEntries));
        return dirs
            .SelectMany(d => new[]
            {
                Path.Combine(d.Trim(), "claude.exe"),
                Path.Combine(d.Trim(), "node_modules", "@anthropic-ai", "claude-code", "bin", "claude.exe"),
            })
            .FirstOrDefault(File.Exists);
    }

    /// <summary>Komut başarıyla bittiyse true. Claude Code kurulu değilse false.</summary>
    public static async Task<bool> RunAsync()
    {
        if (ClaudePath() is not { } claude) return false;
        var psi = new ProcessStartInfo(claude, "-p /usage --safe-mode --no-session-persistence")
        {
            UseShellExecute = false, CreateNoWindow = true, WorkingDirectory = Path.GetTempPath(),
            RedirectStandardInput = true, RedirectStandardOutput = true, RedirectStandardError = true,
        };
        // GlassIsland bir Claude oturumundan başlatıldıysa o oturumun giriş ayarları dosyadaki girişin yerine geçmesin.
        foreach (var name in psi.Environment.Keys.Where(k =>
                     (k.StartsWith("CLAUDE", StringComparison.OrdinalIgnoreCase) || k.StartsWith("ANTHROPIC", StringComparison.OrdinalIgnoreCase)) &&
                     !k.Equals("CLAUDE_CONFIG_DIR", StringComparison.OrdinalIgnoreCase)).ToList())
            psi.Environment.Remove(name);
        psi.Environment["DISABLE_AUTOUPDATER"] = "1";

        using var p = Process.Start(psi);
        if (p == null) return false;
        p.StandardInput.Close();
        _ = p.StandardOutput.ReadToEndAsync();
        _ = p.StandardError.ReadToEndAsync();
        using var cts = new CancellationTokenSource(TimeSpan.FromSeconds(60));
        try { await p.WaitForExitAsync(cts.Token); }
        catch (OperationCanceledException) { try { p.Kill(true); } catch (InvalidOperationException) { } return false; }
        return p.ExitCode == 0;
    }
}
