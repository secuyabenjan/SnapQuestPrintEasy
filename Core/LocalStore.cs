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
    public LocalStore() : this(DefaultPath()) { }
    private static string DefaultPath()
    {
        var dir = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "SnapQuest", "PhotoPrint");
        Directory.CreateDirectory(dir); return Path.Combine(dir, "snapquest.db");
    }
    internal LocalStore(string path)
    {
        DatabasePath = path;
        var rc = sqlite3_open_v2(DatabasePath, out _db, SQLITE_OPEN_READWRITE | SQLITE_OPEN_CREATE, IntPtr.Zero);
        if (rc != SQLITE_OK) throw new InvalidOperationException("Could not open the local project database: " + Error);
        Exec("PRAGMA journal_mode=WAL; PRAGMA foreign_keys=ON; CREATE TABLE IF NOT EXISTS jobs(id TEXT PRIMARY KEY, name TEXT NOT NULL, updated TEXT NOT NULL, data TEXT NOT NULL); CREATE TABLE IF NOT EXISTS settings(key TEXT PRIMARY KEY, value TEXT NOT NULL);");
        Upgrade();
    }
    // Additive steps only: existing jobs and settings are never rewritten.
    private void Upgrade()
    {
        int version = 0; Query("PRAGMA user_version;", (s, n) => version = int.Parse(s[0] ?? "0"));
        if (version < 1) Exec("BEGIN; CREATE TABLE IF NOT EXISTS printer_profiles(id TEXT PRIMARY KEY, name TEXT NOT NULL, updated TEXT NOT NULL, data TEXT NOT NULL); PRAGMA user_version=1; COMMIT;");
        if (version < 2)
        {
            Exec("BEGIN; CREATE TABLE IF NOT EXISTS templates(id TEXT PRIMARY KEY, name TEXT NOT NULL, updated TEXT NOT NULL, data TEXT NOT NULL);");
            // Examples are added once, so staff can change or delete them for good.
            foreach (var t in SheetTemplate.Examples()) SaveTemplate(t);
            Exec("PRAGMA user_version=2; COMMIT;");
        }
    }
    public string Error => Marshal.PtrToStringUTF8(sqlite3_errmsg(_db)) ?? "SQLite error";
    internal void Exec(string sql)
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
    public void SaveProfile(PrinterProfile p) => SaveRow("printer_profiles", p.Id, p.Name, JsonSerializer.Serialize(p));
    public void DeleteProfile(string id) => Exec($"DELETE FROM printer_profiles WHERE id={Q(id)};");
    public List<PrinterProfile> ListProfiles() => ListRows<PrinterProfile>("printer_profiles");
    public void SaveTemplate(SheetTemplate t) => SaveRow("templates", t.Id, t.Name, JsonSerializer.Serialize(t));
    public void DeleteTemplate(string id) => Exec($"DELETE FROM templates WHERE id={Q(id)};");
    public List<SheetTemplate> ListTemplates() => ListRows<SheetTemplate>("templates");
    private void SaveRow(string table, string id, string name, string data) =>
        Exec($"INSERT OR REPLACE INTO {table}(id,name,updated,data) VALUES({Q(id)},{Q(name)},{Q(DateTime.Now.ToString("O"))},{Q(data)});");
    private List<T> ListRows<T>(string table) where T : class
    {
        var rows = new List<T>();
        Query($"SELECT data FROM {table} ORDER BY name COLLATE NOCASE;", (s, n) => { if (JsonSerializer.Deserialize<T>(s[0] ?? "null") is T row) rows.Add(row); });
        return rows;
    }
    /// <summary>ID guides are remembered per photo size, so every photo of that size starts with the same ranges.</summary>
    public IdGuide GetIdGuide(double w, double h)
    {
        IdGuide? saved = null; try { saved = JsonSerializer.Deserialize<IdGuide>(GetSetting("id-guide:" + IdGuide.Key(w, h)) ?? "null"); } catch (JsonException) { }
        return saved is { IsValid: true } ? saved : IdGuide.Standard(w, h);
    }
    public void SaveIdGuide(double w, double h, IdGuide guide) => SetSetting("id-guide:" + IdGuide.Key(w, h), JsonSerializer.Serialize(guide));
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
