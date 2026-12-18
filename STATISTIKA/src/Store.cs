using Microsoft.Data.Sqlite;
namespace Statistika;
public sealed class Store
{
    private readonly string _connection;
    public Store(string file)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(file)!);
        _connection=$"Data Source={file}";
        using var c=new SqliteConnection(_connection); c.Open();
        using var cmd=c.CreateCommand();
        cmd.CommandText="""
        CREATE TABLE IF NOT EXISTS events(
          id INTEGER PRIMARY KEY AUTOINCREMENT, at TEXT NOT NULL, location TEXT, location_id INTEGER,
          fish TEXT, fish_id INTEGER, bait TEXT, bait_uid INTEGER, bait_kind TEXT,
          coordinates TEXT, weight_grams INTEGER, event_type TEXT, evidence TEXT);
        """;
        cmd.ExecuteNonQuery();
    }
    public void Add(CatchRecord r)
    {
        using var c=new SqliteConnection(_connection); c.Open(); using var cmd=c.CreateCommand();
        cmd.CommandText="INSERT INTO events(at,location,location_id,fish,fish_id,bait,bait_uid,bait_kind,coordinates,weight_grams,event_type,evidence) VALUES($at,$l,$li,$f,$fi,$b,$bu,$bk,$co,$w,$e,$ev)";
        cmd.Parameters.AddWithValue("$at",r.At.ToString("O")); cmd.Parameters.AddWithValue("$l",r.Location); cmd.Parameters.AddWithValue("$li",r.LocationId);
        cmd.Parameters.AddWithValue("$f",r.Fish); cmd.Parameters.AddWithValue("$fi",r.FishId); cmd.Parameters.AddWithValue("$b",r.Bait);
        cmd.Parameters.AddWithValue("$bu",r.BaitUid); cmd.Parameters.AddWithValue("$bk",r.BaitKind); cmd.Parameters.AddWithValue("$co",r.Coordinates);
        cmd.Parameters.AddWithValue("$w",r.WeightGrams); cmd.Parameters.AddWithValue("$e",r.EventType); cmd.Parameters.AddWithValue("$ev",r.Evidence); cmd.ExecuteNonQuery();
    }
    public List<CatchRecord> GetAll()
    {
        var rows=new List<CatchRecord>(); using var c=new SqliteConnection(_connection); c.Open(); using var cmd=c.CreateCommand();
        cmd.CommandText="SELECT id,at,location,location_id,fish,fish_id,bait,bait_uid,bait_kind,coordinates,weight_grams,event_type,evidence FROM events ORDER BY id DESC";
        using var r=cmd.ExecuteReader();
        while(r.Read()) rows.Add(new CatchRecord{Id=r.GetInt64(0),At=DateTime.Parse(r.GetString(1)),Location=r.GetString(2),LocationId=r.GetInt32(3),Fish=r.GetString(4),FishId=r.GetInt32(5),Bait=r.GetString(6),BaitUid=r.GetInt64(7),BaitKind=r.GetString(8),Coordinates=r.GetString(9),WeightGrams=r.GetInt32(10),EventType=r.GetString(11),Evidence=r.GetString(12)});
        return rows;
    }
}