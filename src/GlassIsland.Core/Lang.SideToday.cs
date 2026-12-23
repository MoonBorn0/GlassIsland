namespace GlassIsland.Core;

// Kenar çubuğu: TodayTab.
public static partial class Lang
{
    static Dictionary<string, string> SideToday => new()
    {
        ["{0} dk sonra"] = "in {0} min",
        ["{0} sa sonra"] = "in {0} h",
        ["{0} sa {1} dk sonra"] = "in {0} h {1} min",
        ["{0} gün sonra"] = "in {0} days",
        ["Şu an, {0:HH:mm} biter"] = "Now, ends at {0:HH:mm}",
        ["Ders ya da sınav ekle"] = "Add a lesson or exam",
        ["Örnek: Matematik pazartesi 09:00-10:30 B204 · Fizik 12 Ocak 14:00"] = "Example: Maths monday 09:00-10:30 B204 · Physics 12 January 14:00",
        ["Anlaşılamadı. Ders için gün ve saat (pazartesi 09:00-10:30), sınav için tarih (12 Ocak 14:00) yaz."] = "Couldn’t read that. For a lesson give a day and times (monday 09:00-10:30); for an exam give a date (12 January 14:00).",
        ["Sınavlar"] = "Exams",
        ["Yaklaşan sınav yok"] = "No upcoming exams",
        ["Takvim bağlı değil. Adanın takvim sayfasından bağlayabilirsin."] = "No calendar connected. You can connect one on the island’s calendar page.",
        ["Bugün ve yarın etkinlik yok"] = "No events today or tomorrow",
        ["Açık not yok"] = "No open notes",
        ["Yapışkan notlar"] = "Sticky notes",
        ["Yapılacaklar yazan bir .md dosyası seç. İşaretsiz maddeleri (- [ ]) burada görünür."] = "Choose an .md file with to-dos. Its unchecked items (- [ ]) appear here.",
        ["Not dosyası ekle"] = "Add note file",
        ["Markdown notu"] = "Markdown note",
        ["Dosyayı aç"] = "Open the file",
        ["Açık madde yok"] = "Nothing open",
        ["Kartı aç"] = "Unfold",
        ["Kartı katla"] = "Fold",
        ["Daha az göster"] = "Show less",
        ["{0} tane daha"] = "{0} more",
        ["Tamamlandı"] = "Done",
        ["Not aynı anda değişti, yeniden dene."] = "The note changed at the same time, try again.",
        ["İşaretlenemedi."] = "Could not tick it off.",
        ["Ders programı"] = "Timetable",
        ["Henüz ders eklenmedi"] = "No lessons added yet",
    };
}
