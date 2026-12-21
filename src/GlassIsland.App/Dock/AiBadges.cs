using System;
using System.Collections.Generic;
using System.Linq;
using GlassIsland.Core;

namespace GlassIsland.App.Dock;

internal sealed class AiBadges
{
    // Tüm ekranlar aynı tamamlanma ve okundu bilgisini paylaşır.
    readonly Dictionary<string, AiStatus> _finished = new(StringComparer.OrdinalIgnoreCase);
    readonly Dictionary<string, DateTime> _seen = new(StringComparer.OrdinalIgnoreCase);

    internal IReadOnlyDictionary<string, AiState> Update(IReadOnlyList<AiStatus> statuses,
        IReadOnlyList<DockItem> items, DateTime now)
    {
        var live = new List<AiStatus>();
        foreach (var status in statuses)
        {
            if (status.State is AiState.Done or AiState.Error)
            {
                if (status.UpdatedAt > _seen.GetValueOrDefault(status.Source))
                    _finished[status.Source] = status;
            }
            else
            {
                _finished.Remove(status.Source);
                live.Add(status);
            }
        }

        var result = new Dictionary<string, AiState>(StringComparer.OrdinalIgnoreCase);
        foreach (var status in live.Concat(_finished.Values.OrderByDescending(s => s.UpdatedAt)))
        {
            var target = Match(status.Source, items);
            if (status.State is AiState.Done or AiState.Error &&
                (target?.Active == true || now - status.UpdatedAt >= TimeSpan.FromMinutes(5)))
            {
                _finished.Remove(status.Source);
                _seen[status.Source] = status.UpdatedAt;
                continue;
            }
            if (target != null) result.TryAdd(target.Id, status.State);
        }
        return result;
    }

    static DockItem? Match(string source, IReadOnlyList<DockItem> items)
    {
        static bool Has(string name, string part) => name.Contains(part, StringComparison.OrdinalIgnoreCase);
        var candidates = items.OrderByDescending(i => i.Running).ThenByDescending(i => i.Active);
        DockItem? Named(string name) => candidates.FirstOrDefault(i => Has(i.Name, name));
        DockItem? Terminal() => candidates.FirstOrDefault(i => Has(i.Name, "Terminal") ||
            Has(i.Name, "PowerShell") || Has(i.Name, "cmd") || Has(i.Id, "WindowsTerminal") ||
            Has(i.Id, @"\cmd.exe") || Has(i.Id, @"\pwsh.exe") || Has(i.Id, @"\powershell.exe"));
        return source.ToUpperInvariant() switch
        {
            "CLAUDE" => Named("Claude"),
            // Codex masaüstü uygulamasının görünen adı "ChatGPT"; kimliği hâlâ OpenAI.Codex_...
            "CODEX" => Named("Codex") ?? candidates.FirstOrDefault(i => Has(i.Id, "OpenAI.Codex")) ?? Terminal(),
            "GEMINI" => Named("Antigravity") ?? Named("Gemini") ?? Terminal(),
            _ => null
        };
    }
}
