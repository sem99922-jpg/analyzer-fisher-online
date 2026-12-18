using System.Text.Json;
namespace Statistika;
public sealed class LocalCatalog
{
    private readonly Dictionary<int,string> _locations = new();
    private readonly Dictionary<int,string> _fish = new();
    private readonly Dictionary<int,(string Name,string Kind)> _baits = new();
    private readonly Dictionary<long,int> _uidToItem = new();
    public LocalCatalog(string root)
    {
        LoadLocations(Path.Combine(root,"location_map.json"));
        LoadFish(Path.Combine(root,"fish_full_database.json"));
        LoadBaits(Path.Combine(root,"baits_map.json"));
    }
    public string Location(int id) => _locations.TryGetValue(id,out var n) ? n : $"Локация ID {id}";
    public string Fish(int id) => _fish.TryGetValue(id,out var n) ? n : $"Рыба ID {id}";
    public (string Name,string Kind) Bait(long uid)
    {
        if (_uidToItem.TryGetValue(uid,out int item) && _baits.TryGetValue(item,out var b)) return b;
        if (uid <= int.MaxValue && _baits.TryGetValue((int)uid,out var direct)) return direct;
        return ($"Предмет UID {uid}","Не определено");
    }
    public void AddInventory(long uid,int itemId) { if(uid>0 && itemId>0) _uidToItem[uid]=itemId; }
    private void LoadLocations(string path)
    {
        if(!File.Exists(path)) return;
        using var d=JsonDocument.Parse(File.ReadAllText(path));
        foreach(var x in d.RootElement.GetProperty("locations").EnumerateArray())
            if(x.TryGetProperty("id",out var id)&&x.TryGetProperty("name",out var n)) _locations[id.GetInt32()]=n.GetString()??"";
    }
    private void LoadFish(string path)
    {
        if(!File.Exists(path)) return;
        using var d=JsonDocument.Parse(File.ReadAllText(path));
        foreach(var x in d.RootElement.GetProperty("fish").EnumerateArray())
            if(x.TryGetProperty("id",out var id)&&x.TryGetProperty("name_ru",out var n)) _fish[id.GetInt32()]=n.GetString()??"";
    }
    private void LoadBaits(string path)
    {
        if(!File.Exists(path)) return;
        using var d=JsonDocument.Parse(File.ReadAllText(path));
        foreach(var p in d.RootElement.GetProperty("baits").EnumerateObject())
        {
            if(!int.TryParse(p.Name,out int id)) continue;
            string name=p.Value.TryGetProperty("name",out var n)?n.GetString()??$"Предмет {id}":$"Предмет {id}";
            string kind=p.Value.TryGetProperty("type_name",out var t)?t.GetString()??"Предмет": "Предмет";
            _baits[id]=(name,kind);
        }
    }
}