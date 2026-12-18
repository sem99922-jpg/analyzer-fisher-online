namespace Statistika;
public sealed class CatchRecord
{
    public long Id { get; set; }
    public DateTime At { get; set; }
    public string Location { get; set; } = "Не определена";
    public int LocationId { get; set; }
    public string Fish { get; set; } = "Не определена";
    public int FishId { get; set; }
    public string Bait { get; set; } = "Не определена";
    public long BaitUid { get; set; }
    public string BaitKind { get; set; } = "Не определено";
    public string Coordinates { get; set; } = "Не определены";
    public int WeightGrams { get; set; }
    public string EventType { get; set; } = "Поимка";
    public string Evidence { get; set; } = "Сетевое событие";
}