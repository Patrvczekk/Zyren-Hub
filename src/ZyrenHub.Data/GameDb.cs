using Microsoft.Data.Sqlite;
using ZyrenHub.Core;

namespace ZyrenHub.Data;

public sealed class GameDb
{
    private readonly string _cs;

    public GameDb(string file)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(file)!);
        _cs = $"Data Source={file}";
        Run("""
            CREATE TABLE IF NOT EXISTS Game(id TEXT PRIMARY KEY, name TEXT NOT NULL, source TEXT NOT NULL, path TEXT NOT NULL);
            CREATE TABLE IF NOT EXISTS Session(id TEXT PRIMARY KEY, game_id TEXT NOT NULL, start INTEGER NOT NULL, end INTEGER NOT NULL);
            CREATE TABLE IF NOT EXISTS Benchmark(time INTEGER PRIMARY KEY, cpu REAL, ram REAL, disk REAL, threads INTEGER);
            PRAGMA user_version = 2;
            """);
    }

    public void Save(Game g) => Run(
        "INSERT INTO Game VALUES($a,$b,$c,$d) ON CONFLICT(id) DO UPDATE SET name=$b, path=$d",
        g.Id, g.Name, g.Source, g.Path);

    public void Save(Session s) => Run(
        "INSERT INTO Session VALUES($a,$b,$c,$d) ON CONFLICT(id) DO UPDATE SET end=$d",
        s.Id, s.GameId, s.Start.Ticks, s.End.Ticks);

    public List<Game> Games() => Query("SELECT id,name,source,path FROM Game ORDER BY name",
        r => new Game(r.GetString(0), r.GetString(1), r.GetString(2), r.GetString(3)));

    public Dictionary<string, (TimeSpan Total, DateTime Last)> Totals() =>
        Query("SELECT game_id, SUM(end-start), MAX(end) FROM Session GROUP BY game_id",
            r => (Id: r.GetString(0), Total: TimeSpan.FromTicks(r.GetInt64(1)), Last: new DateTime(r.GetInt64(2), DateTimeKind.Utc)))
        .ToDictionary(x => x.Id, x => (x.Total, x.Last));

    public List<Session> Sessions() => Query("SELECT id,game_id,start,end FROM Session",
        r => new Session(r.GetString(0), r.GetString(1), new DateTime(r.GetInt64(2), DateTimeKind.Utc), new DateTime(r.GetInt64(3), DateTimeKind.Utc)));

    public void Delete(Session s) => Run("DELETE FROM Session WHERE id=$a", s.Id);

    public void Save(BenchmarkResult b) => Run("INSERT INTO Benchmark VALUES($a,$b,$c,$d,$e)", b.Time.Ticks, b.Cpu, b.Ram, b.Disk, b.Threads);

    public List<BenchmarkResult> Benchmarks() => Query("SELECT time,cpu,ram,disk,threads FROM Benchmark ORDER BY time DESC LIMIT 10",
        r => new BenchmarkResult(new DateTime(r.GetInt64(0), DateTimeKind.Utc), r.GetDouble(1), r.GetDouble(2), r.GetDouble(3), r.GetInt32(4)));

    public void DeleteHistory() => Run("DELETE FROM Session; DELETE FROM Benchmark;");

    private void Run(string sql, params object[] args)
    {
        using var c = new SqliteConnection(_cs);
        c.Open();
        using var cmd = c.CreateCommand();
        cmd.CommandText = sql;
        for (var i = 0; i < args.Length; i++) cmd.Parameters.AddWithValue("$" + (char)('a' + i), args[i]);
        cmd.ExecuteNonQuery();
    }

    private List<T> Query<T>(string sql, Func<SqliteDataReader, T> map)
    {
        using var c = new SqliteConnection(_cs);
        c.Open();
        using var cmd = c.CreateCommand();
        cmd.CommandText = sql;
        using var r = cmd.ExecuteReader();
        var list = new List<T>();
        while (r.Read()) list.Add(map(r));
        return list;
    }
}
