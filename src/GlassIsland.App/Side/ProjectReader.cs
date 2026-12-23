using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Text;
using System.Threading;
using System.Threading.Tasks;

namespace GlassIsland.App.Side;

internal sealed record ProjectEntry(string Path, string Name, bool IsGit, DateTime ActivityUtc);

/// <summary>Proje klasörlerini bulur ve git'e yalnızca okuma komutları verir.</summary>
internal static class ProjectReader
{
    const int Max = 200;
    static readonly SemaphoreSlim Gate = new(3);

    internal static readonly string? Code = new[] { Environment.SpecialFolder.LocalApplicationData, Environment.SpecialFolder.ProgramFiles }
        .Select((f, i) => Path.Combine(Environment.GetFolderPath(f), i == 0 ? "Programs" : "", "Microsoft VS Code", "Code.exe")).FirstOrDefault(File.Exists);
    internal static readonly string? Terminal = Find("wt.exe");
    internal static readonly bool HasClaude = Find("claude.exe", "claude.cmd") != null;

    static string? Find(params string[] names)
    {
        var folders = (Environment.GetEnvironmentVariable("PATH") ?? "").Split(';', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
        // wt.exe bir uygulama takma adıdır; File.Exists onu da bulur.
        return folders.SelectMany(f => names.Select(n => Path.Combine(f, n))).FirstOrDefault(File.Exists);
    }

    /// <summary>Kök klasörlerin alt klasörleri: önce git projeleri, son çalışılan üstte. Bağlı çalışma kopyaları ana projenin altında görünür.</summary>
    internal static IReadOnlyList<ProjectEntry> Read(IEnumerable<string> roots)
    {
        var found = new Dictionary<string, ProjectEntry>(StringComparer.OrdinalIgnoreCase);
        foreach (var root in roots)
        {
            try
            {
                var folder = new DirectoryInfo(root);
                if (Directory.Exists(Path.Combine(root, ".git"))) Add(folder);
                else foreach (var child in folder.EnumerateDirectories())
                    if ((child.Attributes & (FileAttributes.Hidden | FileAttributes.System)) == 0 && !child.Name.StartsWith('.')) Add(child);
            }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException or ArgumentException) { }
        }
        return found.Values.OrderByDescending(p => p.IsGit).ThenByDescending(p => p.ActivityUtc).Take(Max).ToArray();

        void Add(DirectoryInfo folder)
        {
            try
            {
                var git = Path.Combine(folder.FullName, ".git");
                // .git bir dosyaysa bağlı çalışma kopyası ya da alt modül.
                if (File.Exists(git)) return;
                bool isGit = Directory.Exists(git);
                if (!isGit && !folder.EnumerateFileSystemInfos().Any()) return;
                found[folder.FullName] = new(folder.FullName, folder.Name, isGit, isGit ? Activity(git) : folder.LastWriteTimeUtc);
            }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException) { }
        }
    }

    /// <summary>Son commit, dal değiştirme vb.; bağlı çalışma kopyalarındakiler de sayılır.</summary>
    static DateTime Activity(string git)
    {
        var folders = new List<string> { git };
        var trees = Path.Combine(git, "worktrees");
        if (Directory.Exists(trees)) folders.AddRange(Directory.GetDirectories(trees));
        var logs = folders.Select(f => Path.Combine(f, "logs", "HEAD")).Where(File.Exists).ToArray();
        return logs.Length > 0 ? logs.Max(File.GetLastWriteTimeUtc) : Directory.GetLastWriteTimeUtc(git);
    }

    /// <returns>git yoksa, hata verdiyse ya da 8 saniyede bitmediyse null.</returns>
    internal static async Task<string?> GitAsync(string folder, params string[] command)
    {
        await Gate.WaitAsync();
        try { return await Task.Run(() => RunAsync(folder, command)); }
        finally { Gate.Release(); }
    }

    static async Task<string?> RunAsync(string folder, string[] command)
    {
        var start = new ProcessStartInfo("git")
        {
            UseShellExecute = false, CreateNoWindow = true, RedirectStandardOutput = true, RedirectStandardError = true, StandardOutputEncoding = Encoding.UTF8,
        };
        // Kilit alma ve projenin tanımladığı izleme programını çalıştırma: aynı klasörde başka araçlar çalışıyor olabilir.
        foreach (var argument in new[] { "--no-optional-locks", "-c", "core.fsmonitor=false", "-C", folder }.Concat(command)) start.ArgumentList.Add(argument);
        start.Environment["GIT_TERMINAL_PROMPT"] = "0";
        try
        {
            using var process = Process.Start(start);
            if (process == null) return null;
            using var limit = new CancellationTokenSource(TimeSpan.FromSeconds(8));
            var output = process.StandardOutput.ReadToEndAsync(limit.Token);
            var errors = process.StandardError.ReadToEndAsync(limit.Token);
            try
            {
                await Task.WhenAll(output, errors, process.WaitForExitAsync(limit.Token));
                return process.ExitCode == 0 ? output.Result : null;
            }
            catch (OperationCanceledException)
            {
                try { process.Kill(true); } catch (Exception e) when (e is InvalidOperationException or Win32Exception) { }
                return null;
            }
        }
        catch (Exception e) when (e is Win32Exception or IOException or InvalidOperationException) { return null; }
    }
}
