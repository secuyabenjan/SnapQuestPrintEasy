using System.Runtime.InteropServices;
using System.Text.Json;

namespace SnapQuestPhotoPrint.Core;

/// <summary>Small wrapper over the Windows inbox winsqlite3 library; no network or package restore is needed.</summary>
public sealed class LocalStore : IDisposable
{
    private IntPtr _db;
    private const int SQLITE_OK = 0;
    private const int SQLITE_OPEN_READWRITE = 0x2, SQLITE_OPEN_CREATE = 0x4;
    public string DatabasePath { get; }
    public LocalStore()
    {
        var dir = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "SnapQuest", "PhotoPrint");
        Directory.CreateDirectory(dir); DatabasePath = Path.Combine(dir, "snapquest.db");
        var rc = sqlite3_open_v2(DatabasePath, out _db, SQLITE_OPEN_READWRITE | SQLITE_OPEN_CREATE, IntPtr.Zero);
        if (rc != SQLITE_OK) throw new InvalidOperationException("Could not open the local project database: " + Error);
        Exec("PRAGMA journal_mode=WAL; PRAGMA foreign_keys=ON; CREATE TABLE IF NOT EXISTS jobs(id TEXT PRIMARY KEY, name TEXT NOT NULL, updated TEXT NOT NULL, data TEXT NOT NULL); CREATE TABLE IF NOT EXISTS settings(key TEXT PRIMARY KEY, value TEXT NOT NULL);");
    }
    public string Error => Marshal.PtrToStringUTF8(sqlite3_errmsg(_db)) ?? "SQLite error";
    private void Exec(string sql)
    {
        var rc = sqlite3_exec(_db, sql, null, IntPtr.Zero, out var err);
        if (rc != SQLITE_OK) { var message = Marshal.PtrToStringUTF8(err) ?? Error; sqlite3_free(err); throw new InvalidOperationException(message); }
    }
    private static string Q(string s) => "'" + s.Replace("'", "''") + "'";
    public void Save(PrintJob job)
    {
        job.UpdatedAt = DateTime.Now;
        var data = JsonSerializer.Serialize(job);
        Exec($"INSERT OR REPLACE INTO jobs(id,name,updated,data) VALUES({Q(job.Id)},{Q(job.Name)},{Q(job.UpdatedAt.ToString("O"))},{Q(data)});");
    }
    public List<(string Id, string Name, string Updated)> ListJobs()
    {
        var rows = new List<(string, string, string)>();
        Query("SELECT id,name,updated FROM jobs ORDER BY updated DESC LIMIT 100;", (s, n) => rows.Add((s[0] ?? "", s[1] ?? "", s[2] ?? "")));
        return rows;
    }
    public PrintJob? Load(string id)
    {
        PrintJob? job = null;
        Query($"SELECT data FROM jobs WHERE id={Q(id)} LIMIT 1;", (s, n) => job = JsonSerializer.Deserialize<PrintJob>(s[0] ?? ""));
        return job;
    }
    public void SetSetting(string key, string value) => Exec($"INSERT OR REPLACE INTO settings(key,value) VALUES({Q(key)},{Q(value)});");
    public string? GetSetting(string key)
    {
        string? value = null; Query($"SELECT value FROM settings WHERE key={Q(key)} LIMIT 1;", (s, n) => value = s[0]); return value;
    }
    private void Query(string sql, Action<string?[], int> row)
    {
        Callback cb = (user, count, values, names) =>
        {
            var cols = new string?[count];
            for (int i = 0; i < count; i++) cols[i] = Marshal.PtrToStringUTF8(Marshal.ReadIntPtr(values, i * IntPtr.Size));
            row(cols, count); return 0;
        };
        var rc = sqlite3_exec(_db, sql, cb, IntPtr.Zero, out var err);
        GC.KeepAlive(cb);
        if (rc != SQLITE_OK) { var message = Marshal.PtrToStringUTF8(err) ?? Error; sqlite3_free(err); throw new InvalidOperationException(message); }
    }
    public void Dispose() { if (_db != IntPtr.Zero) { sqlite3_close(_db); _db = IntPtr.Zero; } }
    private delegate int Callback(IntPtr user, int count, IntPtr values, IntPtr names);
    [DllImport("winsqlite3.dll", CallingConvention = CallingConvention.Cdecl)] private static extern int sqlite3_open_v2([MarshalAs(UnmanagedType.LPUTF8Str)] string filename, out IntPtr db, int flags, IntPtr vfs);
    [DllImport("winsqlite3.dll", CallingConvention = CallingConvention.Cdecl)] private static extern int sqlite3_close(IntPtr db);
    [DllImport("winsqlite3.dll", CallingConvention = CallingConvention.Cdecl)] private static extern int sqlite3_exec(IntPtr db, [MarshalAs(UnmanagedType.LPUTF8Str)] string sql, Callback? callback, IntPtr arg, out IntPtr error);
    [DllImport("winsqlite3.dll", CallingConvention = CallingConvention.Cdecl)] private static extern IntPtr sqlite3_errmsg(IntPtr db);
    [DllImport("winsqlite3.dll", CallingConvention = CallingConvention.Cdecl)] private static extern void sqlite3_free(IntPtr ptr);
}
