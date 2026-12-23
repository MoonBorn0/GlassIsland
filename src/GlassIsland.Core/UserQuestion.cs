using System.Text.Json;
using System.Text.Json.Nodes;

namespace GlassIsland.Core;

/// <param name="Text">Seçeneğin açıklaması; varsa önizlemesiyle birlikte.</param>
public sealed record QuestionOption(string Label, string Text);

/// <summary>Claude'un AskUserQuestion aracıyla sorduğu tek bir soru.</summary>
public sealed record UserQuestion(string Header, string Text, bool MultiSelect, IReadOnlyList<QuestionOption> Options)
{
    /// <summary>tool_input'taki soruları okur. Eksik ya da belirsiz bir şey varsa null: soru terminalde yanıtlanır.</summary>
    internal static IReadOnlyList<UserQuestion>? Read(JsonElement input)
    {
        if (input.Field("questions") is not { ValueKind: JsonValueKind.Array } list) return null;
        var questions = new List<UserQuestion>();
        int length = 0;
        foreach (var item in list.EnumerateArray())
        {
            if (Str(item, "question") is not { Length: > 0 } text || item.Field("options") is not { ValueKind: JsonValueKind.Array } options) return null;
            var choices = new List<QuestionOption>();
            foreach (var option in options.EnumerateArray())
            {
                if (Str(option, "label") is not { Length: > 0 } label) return null;
                var detail = string.Join("\n", new[] { Str(option, "description"), Str(option, "preview") }.Where(s => !string.IsNullOrWhiteSpace(s)));
                choices.Add(new(label, detail));
                length += label.Length + detail.Length;
            }
            // Yanıt, seçeneğin adıyla gönderilir; aynı adlı iki seçenek ayırt edilemez.
            if (choices.Count == 0 || choices.DistinctBy(c => c.Label).Count() != choices.Count) return null;
            questions.Add(new(Str(item, "header") ?? "", text, item.Field("multiSelect").ValueKind == JsonValueKind.True, choices));
            length += text.Length;
        }
        // Yanıtlar soru metnine göre eşlenir.
        bool clear = questions.Count > 0 && questions.DistinctBy(q => q.Text).Count() == questions.Count;
        return clear && length <= PermissionRequest.MaxText ? questions : null;
    }

    static string? Str(JsonElement obj, string key) => obj.Field(key) is { ValueKind: JsonValueKind.String } v ? v.GetString() : null;

    /// <summary>Seçim soruya uyuyor mu: tek seçimlide tam bir, çok seçimlide en az bir seçenek.</summary>
    public bool Accepts(IReadOnlyCollection<int> choice) =>
        choice.Count > 0 && (MultiSelect || choice.Count == 1) && choice.All(i => i >= 0 && i < Options.Count);

    /// <summary>Terminalin kendi yazımı: adlar virgülle ayrılır, içinde virgül olan ad tırnağa alınır.</summary>
    string Answer(IReadOnlyCollection<int> choice) => MultiSelect
        ? string.Join(", ", choice.Distinct().Order().Select(i => Options[i].Label).Select(l => l.Contains(',') ? $"\"{l}\"" : l))
        : Options[choice.First()].Label;

    /// <summary>Kancanın yanıtı: sorular aynen, yanına seçilen yanıtlar.</summary>
    internal static string Reply(PermissionRequest request, IReadOnlyList<IReadOnlyCollection<int>> choices)
    {
        var input = (JsonObject)JsonNode.Parse(request.Input)!;
        var answers = new JsonObject();
        for (int i = 0; i < choices.Count; i++) answers[request.Questions![i].Text] = request.Questions[i].Answer(choices[i]);
        input["answers"] = answers;
        return new JsonObject
        {
            ["hookSpecificOutput"] = new JsonObject
            {
                ["hookEventName"] = "PermissionRequest",
                ["decision"] = new JsonObject { ["behavior"] = "allow", ["updatedInput"] = input },
            },
        }.ToJsonString();
    }
}
