using Microsoft.Data.Sqlite;
using System.Text.Json;

namespace svgOnsitePerformanceTests;

internal sealed class DuplicateTestNumberException(string number, Exception cause)
    : InvalidOperationException($"Test number '{number}' is already in use. Enter a different test number.", cause);

internal sealed class RecordStore
{
    public string DirectoryPath { get; }
    private readonly string connectionString;
    public RecordStore(string directory)
    {
        SQLitePCL.Batteries_V2.Init();
        DirectoryPath = directory;
        Directory.CreateDirectory(PhotoDirectory);
        connectionString = new SqliteConnectionStringBuilder { DataSource = Path.Combine(directory, "tests.db"), ForeignKeys = true }.ToString();
        using var db = Open();
        using var command = db.CreateCommand();
        command.CommandText = """
            CREATE TABLE IF NOT EXISTS records(id TEXT PRIMARY KEY, number TEXT NOT NULL, date TEXT NOT NULL,
                location TEXT NOT NULL, panel TEXT NOT NULL, result TEXT NOT NULL, version INTEGER NOT NULL, detail TEXT NOT NULL);
            CREATE TABLE IF NOT EXISTS photos(id TEXT PRIMARY KEY, record_id TEXT NOT NULL REFERENCES records(id),
                category TEXT NOT NULL, name TEXT NOT NULL, file TEXT NOT NULL);
            CREATE INDEX IF NOT EXISTS photos_by_record ON photos(record_id);
            CREATE TABLE IF NOT EXISTS pending_file_deletions(file TEXT PRIMARY KEY);
            CREATE INDEX IF NOT EXISTS records_by_test_number ON records(trim(number) COLLATE NOCASE);
            CREATE TRIGGER IF NOT EXISTS check_test_number_insert BEFORE INSERT ON records
            WHEN EXISTS (SELECT 1 FROM records WHERE trim(number) = trim(NEW.number) COLLATE NOCASE)
            BEGIN
                SELECT RAISE(ABORT, 'Test number already in use');
            END;
            CREATE TRIGGER IF NOT EXISTS check_test_number_update BEFORE UPDATE OF number ON records
            WHEN EXISTS (SELECT 1 FROM records WHERE trim(number) = trim(NEW.number) COLLATE NOCASE AND id <> OLD.id)
            BEGIN
                SELECT RAISE(ABORT, 'Test number already in use');
            END;
            """;
        command.ExecuteNonQuery();
        RemovePendingFiles(db);
    }
    private string PhotoDirectory => Path.Combine(DirectoryPath,"Photos");
    public string PathFor(Photo photo) => photo.Source ?? Path.Combine(PhotoDirectory,photo.File);
    private SqliteConnection Open()
    {
        var db = new SqliteConnection(connectionString);
        db.Open();
        return db;
    }
    public List<RecordRow> Search(string term)
    {
        using var db = Open();
        using var cmd = db.CreateCommand();
        cmd.CommandText = """
            SELECT id,number,date,location,panel,result,
                   json_extract(detail,'$.States'),json_extract(detail,'$.Capacities'),json_extract(detail,'$.Readiness') FROM records
            WHERE instr(lower(number || ' ' || location || ' ' || panel || ' ' || date),lower($term)) > 0
            ORDER BY date DESC, number
            """;
        cmd.Parameters.AddWithValue("$term",term.Trim());
        using var reader = cmd.ExecuteReader();
        var result = new List<RecordRow>();
        while(reader.Read())
        {
            var operations=TestRecord.NormalizeOperations(reader.IsDBNull(6)?[]:JsonSerializer.Deserialize<string[]>(reader.GetString(6))!);
            var readiness=reader.IsDBNull(8)?[]:JsonSerializer.Deserialize<string[]>(reader.GetString(8))!;
            var capacities=reader.IsDBNull(7)?[]:JsonSerializer.Deserialize<decimal[]>(reader.GetString(7))!;
            string summary=RecordRow.Summarize(operations,[],capacities,0,7,"Capacitors")+Environment.NewLine+
                RecordRow.Summarize(operations,readiness,capacities,7,3,"SVG");
            result.Add(new(reader.GetString(0),reader.GetString(1),DateTime.TryParse(reader.GetString(2),out var date)?date:null,
                reader.GetString(3),reader.GetString(4),reader.GetString(5),summary));
        }
        return result;
    }
    public (TestRecord,List<Photo>) Load(string id)
    {
        using var db = Open();
        using var tx = db.BeginTransaction(deferred:true);
        using var cmd = db.CreateCommand();
        cmd.Transaction = tx;
        cmd.Parameters.AddWithValue("$id",id);
        cmd.CommandText = "SELECT detail FROM records WHERE id=$id";
        var record = JsonSerializer.Deserialize<TestRecord>((string?)cmd.ExecuteScalar() ?? throw new IOException("Record is unavailable."))!;
        cmd.CommandText = "SELECT id,category,name,file FROM photos WHERE record_id=$id ORDER BY rowid";
        using var reader = cmd.ExecuteReader();
        var photos = new List<Photo>();
        while(reader.Read()) photos.Add(new(reader.GetString(0),reader.GetString(1),reader.GetString(2),reader.GetString(3)));
        return (record,photos);
    }
    public void Delete(TestRecord record)
    {
        using var db = Open();
        using (var tx = db.BeginTransaction())
        using (var cmd = db.CreateCommand())
        {
            cmd.Transaction = tx;
            cmd.Parameters.AddWithValue("$id",record.Id);
            cmd.Parameters.AddWithValue("$version",record.Version);
            cmd.CommandText = "INSERT OR IGNORE INTO pending_file_deletions SELECT file FROM photos WHERE record_id=$id";
            cmd.ExecuteNonQuery();
            cmd.CommandText = "DELETE FROM photos WHERE record_id=$id";
            cmd.ExecuteNonQuery();
            cmd.CommandText = "DELETE FROM records WHERE id=$id AND version=$version";
            if (cmd.ExecuteNonQuery() != 1)
                throw new IOException("The record changed or was deleted in another window. Select it again.");
            tx.Commit();
        }
        RemovePendingFiles(db);
    }
    private void RemovePendingFiles(SqliteConnection db)
    {
        using var cmd = db.CreateCommand();
        cmd.CommandText = "SELECT file FROM pending_file_deletions";
        var files = new List<string>();
        using(var reader = cmd.ExecuteReader())
            while(reader.Read()) files.Add(reader.GetString(0));
        cmd.CommandText = "DELETE FROM pending_file_deletions WHERE file=$file";
        var parameter = cmd.Parameters.Add("$file",SqliteType.Text);
        foreach(var file in files)
        {
            if(file != Path.GetFileName(file) || file is "" or "." or "..") continue;
            try { File.Delete(Path.Combine(PhotoDirectory,file)); }
            catch(IOException) { continue; }
            catch(UnauthorizedAccessException) { continue; }
            parameter.Value = file;
            cmd.ExecuteNonQuery();
        }
    }
    public void Save(TestRecord record, List<Photo> photos)
    {
        var created = new List<string>();
        var removed = new List<string>();
        int previous = record.Version;
        using var db = Open();
        using var tx = db.BeginTransaction();
        using var cmd = db.CreateCommand();
        cmd.Transaction = tx;
        try
        {
            record.Version++;
            cmd.CommandText = previous == 0
                ? "INSERT INTO records VALUES($id,$number,$date,$location,$panel,$result,$version,$detail)"
                : "UPDATE records SET number=$number,date=$date,location=$location,panel=$panel,result=$result,version=$version,detail=$detail WHERE id=$id AND version=$previous";
            cmd.Parameters.AddWithValue("$id",record.Id);
            cmd.Parameters.AddWithValue("$number",record.Number);
            cmd.Parameters.AddWithValue("$date",record.Date?.ToString("s") ?? "");
            cmd.Parameters.AddWithValue("$location",record.Location);
            cmd.Parameters.AddWithValue("$panel",record.Panel);
            cmd.Parameters.AddWithValue("$result",record.Result);
            cmd.Parameters.AddWithValue("$version",record.Version);
            cmd.Parameters.AddWithValue("$previous",previous);
            cmd.Parameters.AddWithValue("$detail",JsonSerializer.Serialize(record));
            try
            {
                if (cmd.ExecuteNonQuery() != 1) throw new IOException("This record was updated in another window. Reopen it before saving.");
            }
            catch (SqliteException ex) when (ex.SqliteExtendedErrorCode == 1811 && ex.Message.Contains("Test number already in use"))
            {
                throw new DuplicateTestNumberException(record.Number, ex);
            }
            cmd.CommandText = "SELECT id,file FROM photos WHERE record_id=$id";
            var retained = photos.Select(p => p.Id).ToHashSet();
            var deleted = new List<string>();
            using (var reader = cmd.ExecuteReader())
                while(reader.Read())
                    if (!retained.Contains(reader.GetString(0)))
                    {
                        deleted.Add(reader.GetString(0));
                        removed.Add(Path.Combine(PhotoDirectory,reader.GetString(1)));
                    }
            foreach(var id in deleted)
            {
                cmd.CommandText = "DELETE FROM photos WHERE id=$photo";
                cmd.Parameters.AddWithValue("$photo",id);
                cmd.ExecuteNonQuery();
                cmd.Parameters.RemoveAt("$photo");
            }
            foreach(var p in photos.Where(p => p.Source != null))
            {
                string target = Path.Combine(PhotoDirectory,p.File);
                created.Add(target);
                File.Copy(p.Source!,target);
                cmd.Parameters.Clear();
                cmd.CommandText = "INSERT INTO photos VALUES($photo,$id,$group,$name,$file)";
                cmd.Parameters.AddWithValue("$photo",p.Id);
                cmd.Parameters.AddWithValue("$id",record.Id);
                cmd.Parameters.AddWithValue("$group",p.Group);
                cmd.Parameters.AddWithValue("$name",p.Name);
                cmd.Parameters.AddWithValue("$file",p.File);
                cmd.ExecuteNonQuery();
            }
            tx.Commit();
        }
        catch
        {
            record.Version = previous;
            Cleanup(created);
            throw;
        }
        Cleanup(removed);
        for(int i=0;i<photos.Count;i++) photos[i] = photos[i] with { Source = null };
    }
    private static void Cleanup(IEnumerable<string> paths)
    {
        foreach(string path in paths)
            try { File.Delete(path); } catch(IOException) {} catch(UnauthorizedAccessException) {}
    }
}

