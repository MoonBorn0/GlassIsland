using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using System.Windows.Controls;
using GlassIsland.App.Notch;

namespace GlassIsland.App.Dock;

/// <summary>Ses çıkışı ve mikrofon seçimi.</summary>
internal sealed class QuickSound(QuickLook look) : QuickSection(look, "\uE7F5", "Ses aygıtı", 3)
{
    (IReadOnlyList<(string Id, string Name)> List, string? Current) _outputs, _inputs;
    bool _drawn;

    protected override void OnExpanded(bool expanded) => _drawn = false;

    protected override async Task ReadAsync()
    {
        var (outputs, inputs) = await Task.Run(() =>
        {
            var all = AudioMixer.Read();
            var microphones = AudioMixer.ReadInputs();
            return ((all.Outputs, all.DefaultId), (microphones.Inputs, microphones.DefaultId));
        });
        if (!Alive) return;
        SetState(outputs.Outputs.FirstOrDefault(o => o.Id == outputs.DefaultId).Name ?? "Ses çıkışı yok");
        if (!Expanded || _drawn && Same(_outputs, outputs) && Same(_inputs, inputs)) return;
        (_outputs, _inputs, _drawn) = (outputs, inputs, true);
        Body.Children.Clear();
        Add("Çıkış", _outputs, AudioMixer.SetDefaultOutput);
        Add("Mikrofon", _inputs, AudioMixer.SetDefaultInput);
    }

    static bool Same((IReadOnlyList<(string, string)> List, string? Current) a, (IReadOnlyList<(string, string)> List, string? Current) b) =>
        a.Current == b.Current && a.List.SequenceEqual(b.List);

    void Add(string title, (IReadOnlyList<(string Id, string Name)> List, string? Current) devices, Func<string, bool> select)
    {
        Body.Children.Add(Caption(title));
        if (devices.List.Count == 0) Body.Children.Add(Note("Bağlı aygıt yok."));
        foreach (var (id, name) in devices.List)
            Body.Children.Add(Item(null, name, null, id == devices.Current ? Icon("\uE73E") : null, async () =>
            {
                await Task.Run(() => select(id));
                Update();
            }));
    }
}
