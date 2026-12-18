using Microsoft.Data.Sqlite;
namespace Statistika;
public sealed record LogRow(string Key,DateTime At,string Location,string Fish,string Bait,string EventType,string Coordinates,int WeightGrams,string Evidence);
public sealed class Store
{
    private readonly string _connection;
    public Store(string path)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        _connection=new SqliteConnectionStringBuilder{DataSource=path}.ToString();
        using var c=new SqliteConnection(_connection);c.Open();
        using var q=c.CreateCommand();q.CommandText="CREATE TABLE IF NOT EXISTS events(event_key TEXT PRIMARY KEY,at TEXT NOT NULL,location TEXT NOT NULL,fish TEXT NOT NULL,bait TEXT NOT NULL,event_type TEXT NOT NULL,coordinates TEXT NOT NULL,weight INTEGER NOT NULL,evidence TEXT NOT NULL)";q.ExecuteNonQuery();
    }
    public bool Add(LogRow r)
    {
        using var c=new SqliteConnection(_connection);c.Open();using var q=c.CreateCommand();
        q.CommandText="INSERT OR IGNORE INTO events VALUES($k,$at,$l,$f,$b,$t,$c,$w,$e)";
        q.Parameters.AddWithValue("$k",r.Key);q.Parameters.AddWithValue("$at",r.At.ToString("O"));q.Parameters.AddWithValue("$l",r.Location);q.Parameters.AddWithValue("$f",r.Fish);q.Parameters.AddWithValue("$b",r.Bait);q.Parameters.AddWithValue("$t",r.EventType);q.Parameters.AddWithValue("$c",r.Coordinates);q.Parameters.AddWithValue("$w",r.WeightGrams);q.Parameters.AddWithValue("$e",r.Evidence);
        return q.ExecuteNonQuery()>0;
    }
    public List<LogRow> GetAll()
    {
        var rows=new List<LogRow>();using var c=new SqliteConnection(_connection);c.Open();using var q=c.CreateCommand();
        q.CommandText="SELECT event_key,at,location,fish,bait,event_type,coordinates,weight,evidence FROM events ORDER BY at DESC";
        using var r=q.ExecuteReader();while(r.Read())rows.Add(new(r.GetString(0),DateTime.Parse(r.GetString(1)),r.GetString(2),r.GetString(3),r.GetString(4),r.GetString(5),r.GetString(6),r.GetInt32(7),r.GetString(8)));
        return rows;
    }
}