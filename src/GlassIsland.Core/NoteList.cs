using System.Text.Json;

namespace GlassIsland.Core;

public sealed record NoteItem(string Text, bool Done = false);

/// <summary>Notlar ve yapılacaklar: önce açıklar, sonra bitenler; ikisi de en yeni önce.</summary>
public sealed class NoteList
{
    public const int Max = 100, MaxText = 500;
    readonly string _file;
    readonly List<NoteItem> _items = new();
    bool _unreadable;

    public event Action? Changed;
    public IReadOnlyList<NoteItem> Items => _items;
    public int OpenCount => _items.Count(i => !i.Done);

    public static string DefaultPath => Path.Combine(Path.GetDirectoryName(AppSettings.DefaultPath)!, "notes.json");

    public NoteList(string file)
    {
        _file = file;
        try
        {
            if (File.Exists(file) && JsonSerializer.Deserialize<NoteItem?[]>(File.ReadAllText(file)) is { } saved)
                _items.AddRange(saved.OfType<NoteItem>().Where(i => !string.IsNullOrWhiteSpace(i.Text)));
        }
        catch (Exception e) when (e is JsonException or IOException or UnauthorizedAccessException) { _unreadable = true; }
    }

    /// <summary>false: metin boş ya da liste dolu. Eski notlar yer açmak için silinmez.</summary>
    public bool Add(string text)
    {
        text = string.Join(' ', text.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries));
        if (text.Length == 0 || _items.Count >= Max) return false;
        _items.Insert(0, new(text.Length > MaxText ? text[..MaxText] : text));
        Save();
        return true;
    }

    public void Toggle(NoteItem item)
    {
        if (!Take(item)) return;
        _items.Insert(item.Done ? 0 : OpenCount, item with { Done = !item.Done });
        Save();
    }

    public void Remove(NoteItem item)
    {
        if (Take(item)) Save();
    }

    public void ClearDone()
    {
        if (_items.RemoveAll(i => i.Done) > 0) Save();
    }

    // Aynı metin iki kez yazılabilir; kayıt eşitliği yanlış olanı bulurdu.
    bool Take(NoteItem item)
    {
        int index = _items.FindIndex(i => ReferenceEquals(i, item));
        if (index >= 0) _items.RemoveAt(index);
        return index >= 0;
    }

    void Save()
    {
        try
        {
            Directory.CreateDirectory(Path.GetDirectoryName(_file)!);
            // Okunamayan dosyada kullanıcının notları olabilir: üzerine yazmadan önce kenara koy.
            if (_unreadable && File.Exists(_file)) File.Copy(_file, _file + ".bozuk", overwrite: true);
            _unreadable = false;
            // Yazarken kapanırsa eski dosya sağlam kalsın.
            var temp = _file + ".tmp";
            File.WriteAllText(temp, JsonSerializer.Serialize(_items));
            File.Move(temp, _file, overwrite: true);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { /* notlar bu oturumda durur */ }
        Changed?.Invoke();
    }
}
