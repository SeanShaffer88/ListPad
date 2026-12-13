
using ListPad.Core.Models;
using Microsoft.Data.Sqlite;
namespace ListPad.Core.Services;
public class SqliteDataService : IDataService
{
    private readonly string _dbPath;
    private readonly IReadOnlyList<MigrationStep> _migrations;
    public string DbPath => _dbPath;
    public SqliteDataService(string dbPath) : this(dbPath, SchemaMigrations.All) { }
    /// <summary>Test seam: a custom step list lets tests prove that a failed
    /// migration leaves the database untouched.</summary>
    public SqliteDataService(string dbPath, IReadOnlyList<MigrationStep> migrations) { _dbPath = dbPath; _migrations = migrations; }
    private SqliteConnection Open()
    {
        Directory.CreateDirectory(Path.GetDirectoryName(_dbPath)!);
        var c = new SqliteConnection($"Data Source={_dbPath}");
        c.Open();
        using var cmd = c.CreateCommand(); cmd.CommandText = "PRAGMA foreign_keys=ON;"; cmd.ExecuteNonQuery();
        return c;
    }
    public async Task InitializeAsync()
    {
        await using var c = Open();
        await using var cmd = c.CreateCommand();
        // Base schema (the v1 shape). Schema upgrades are explicit migration
        // steps below, driven by PRAGMA user_version — never edit the base
        // CREATE statements to add a column; add a migration step instead.
        cmd.CommandText = @"
CREATE TABLE IF NOT EXISTS Categories(Id INTEGER PRIMARY KEY AUTOINCREMENT, Name TEXT NOT NULL, ColorHex TEXT NOT NULL DEFAULT '#DC2645');
CREATE TABLE IF NOT EXISTS Lists(Id INTEGER PRIMARY KEY AUTOINCREMENT, Title TEXT NOT NULL, Description TEXT, CategoryId INTEGER REFERENCES Categories(Id) ON DELETE SET NULL, IsPinned INTEGER NOT NULL DEFAULT 0, IsArchived INTEGER NOT NULL DEFAULT 0, CreatedAt TEXT NOT NULL, ModifiedAt TEXT NOT NULL);
CREATE TABLE IF NOT EXISTS ListItems(Id INTEGER PRIMARY KEY AUTOINCREMENT, ListId INTEGER NOT NULL REFERENCES Lists(Id) ON DELETE CASCADE, Text TEXT NOT NULL, IsChecked INTEGER NOT NULL DEFAULT 0, SortOrder INTEGER NOT NULL DEFAULT 0, DueDate TEXT, Priority INTEGER NOT NULL DEFAULT 1);
CREATE INDEX IF NOT EXISTS IX_Lists_CategoryId ON Lists(CategoryId);
CREATE INDEX IF NOT EXISTS IX_ListItems_ListId ON ListItems(ListId);";
        await cmd.ExecuteNonQueryAsync();
        var version = await GetUserVersionAsync(c);
        if (version < 1) { await SetUserVersionAsync(c, 1); version = 1; }
        // Ordered migration framework: run each pending step in its own
        // transaction, together with the user_version bump. A failed step
        // rolls back, so the database stays at the last good version.
        var pending = _migrations.Where(m => m.Version > version).OrderBy(m => m.Version).ToList();
        if (pending.Count > 0)
        {
            WritePreMigrationBackup(version);
            foreach (var step in pending)
            {
                await using var tx = await c.BeginTransactionAsync();
                try
                {
                    await step.Apply(c);
                    await SetUserVersionAsync(c, step.Version);
                    await tx.CommitAsync();
                }
                catch
                {
                    await tx.RollbackAsync();
                    throw;
                }
            }
        }
    }
    /// <summary>One safety copy of the database, written before migrations
    /// run on an existing database. Kept next to the database; never
    /// overwritten once written for a given source version.</summary>
    private void WritePreMigrationBackup(int fromVersion)
    {
        try
        {
            if (!File.Exists(_dbPath)) return;
            var backup = _dbPath + $".pre-migration-v{fromVersion}.bak";
            if (!File.Exists(backup)) File.Copy(_dbPath, backup);
        }
        catch { /* The backup is a safety net, not a gate: migration still runs. */ }
    }
    private static async Task<int> GetUserVersionAsync(SqliteConnection c)
    {
        await using var cmd = c.CreateCommand(); cmd.CommandText = "PRAGMA user_version;";
        return Convert.ToInt32(await cmd.ExecuteScalarAsync());
    }
    private static async Task SetUserVersionAsync(SqliteConnection c, int version)
    {
        await using var cmd = c.CreateCommand(); cmd.CommandText = $"PRAGMA user_version={version};";
        await cmd.ExecuteNonQueryAsync();
    }
    private static string F(DateTime d) => d.ToString("o");
    private static DateTime P(string s) => DateTime.Parse(s, null, System.Globalization.DateTimeStyles.RoundtripKind);
    public async Task<IReadOnlyList<PadList>> GetListsAsync(bool includeArchived=false)
    {
        await InitializeAsync();
        var result=new List<PadList>();
        await using var c=Open(); await using var cmd=c.CreateCommand();
        cmd.CommandText = "SELECT Id,Title,Description,CategoryId,IsPinned,IsArchived,CreatedAt,ModifiedAt,IsHidden FROM Lists" + (includeArchived ? "" : " WHERE IsArchived=0");
        await using var r=await cmd.ExecuteReaderAsync();
        while(await r.ReadAsync()) result.Add(new PadList{Id=r.GetInt32(0),Title=r.GetString(1),Description=r.IsDBNull(2)?null:r.GetString(2),CategoryId=r.IsDBNull(3)?null:r.GetInt32(3),IsPinned=r.GetInt32(4)==1,IsArchived=r.GetInt32(5)==1,CreatedAt=P(r.GetString(6)),ModifiedAt=P(r.GetString(7)),IsHidden=r.GetInt32(8)==1});
        foreach(var l in result) l.Items=(await GetItemsAsync(l.Id)).ToList();
        await AttachTagsAsync(result);
        return ListQuery.Sort(result).ToList();
    }
    /// <summary>Loads list and item tags (schema v3 tables) onto already
    /// loaded lists. Tag tables are small by design, so tags load in two
    /// queries and join in memory.</summary>
    private async Task AttachTagsAsync(List<PadList> lists)
    {
        if (lists.Count == 0) return;
        var listIds = lists.Select(l => l.Id).ToHashSet();
        var itemIds = lists.SelectMany(l => l.Items).Select(i => i.Id).ToHashSet();
        await using var c = Open();
        await using (var cmd = c.CreateCommand())
        {
            cmd.CommandText = "SELECT ListId, Tag FROM ListTags ORDER BY Tag";
            await using var r = await cmd.ExecuteReaderAsync();
            while (await r.ReadAsync())
            {
                var id = r.GetInt32(0);
                if (!listIds.Contains(id)) continue;
                lists.First(l => l.Id == id).Tags.Add(r.GetString(1));
            }
        }
        if (itemIds.Count == 0) return;
        await using var cmd2 = c.CreateCommand();
        cmd2.CommandText = "SELECT ItemId, Tag FROM ItemTags ORDER BY Tag";
        await using var r2 = await cmd2.ExecuteReaderAsync();
        while (await r2.ReadAsync())
        {
            var id = r2.GetInt32(0);
            if (!itemIds.Contains(id)) continue;
            lists.SelectMany(l => l.Items).First(i => i.Id == id).Tags.Add(r2.GetString(1));
        }
    }
    private static async Task ReplaceTagsAsync(SqliteConnection c, string table, string keyColumn, int keyId, IEnumerable<string>? tags)
    {
        await using var del = c.CreateCommand();
        del.CommandText = $"DELETE FROM {table} WHERE {keyColumn}=$id";
        del.Parameters.AddWithValue("$id", keyId);
        await del.ExecuteNonQueryAsync();
        foreach (var tag in TagSet.Normalize(tags))
        {
            await using var ins = c.CreateCommand();
            ins.CommandText = $"INSERT INTO {table}({keyColumn}, Tag) VALUES($id, $tag)";
            ins.Parameters.AddWithValue("$id", keyId);
            ins.Parameters.AddWithValue("$tag", tag);
            await ins.ExecuteNonQueryAsync();
        }
    }
    public async Task<PadList?> GetListWithItemsAsync(int id){ var all=await GetListsAsync(true); return all.FirstOrDefault(x=>x.Id==id); }
    public async Task<PadList> SaveListAsync(PadList list)
    {
        await InitializeAsync(); list.Title=ListQuery.NormalizeTitle(list.Title); list.ModifiedAt=DateTime.UtcNow;
        await using var c=Open(); await using var cmd=c.CreateCommand();
        if(list.Id==0){ cmd.CommandText="INSERT INTO Lists(Title,Description,CategoryId,IsPinned,IsArchived,IsHidden,CreatedAt,ModifiedAt) VALUES($t,$d,$cat,$p,$a,$h,$c,$m); SELECT last_insert_rowid();"; }
        else { cmd.CommandText="UPDATE Lists SET Title=$t,Description=$d,CategoryId=$cat,IsPinned=$p,IsArchived=$a,IsHidden=$h,ModifiedAt=$m WHERE Id=$id; SELECT $id;"; cmd.Parameters.AddWithValue("$id",list.Id); }
        cmd.Parameters.AddWithValue("$t",list.Title); cmd.Parameters.AddWithValue("$d",(object?)list.Description??DBNull.Value); cmd.Parameters.AddWithValue("$cat",(object?)list.CategoryId??DBNull.Value); cmd.Parameters.AddWithValue("$p",list.IsPinned?1:0); cmd.Parameters.AddWithValue("$a",list.IsArchived?1:0); cmd.Parameters.AddWithValue("$h",list.IsHidden?1:0); cmd.Parameters.AddWithValue("$c",F(list.CreatedAt)); cmd.Parameters.AddWithValue("$m",F(list.ModifiedAt));
        list.Id=Convert.ToInt32(await cmd.ExecuteScalarAsync());
        list.Tags = TagSet.Normalize(list.Tags);
        await ReplaceTagsAsync(c, "ListTags", "ListId", list.Id, list.Tags);
        return list;
    }
    public async Task DeleteListAsync(int id){ await InitializeAsync(); await using var c=Open(); await using var cmd=c.CreateCommand(); cmd.CommandText="DELETE FROM ListItems WHERE ListId=$id; DELETE FROM Lists WHERE Id=$id;"; cmd.Parameters.AddWithValue("$id",id); await cmd.ExecuteNonQueryAsync(); }
    public async Task ArchiveListAsync(int id,bool archived=true){ var l=await GetListWithItemsAsync(id); if(l==null) return; l.IsArchived=archived; await SaveListAsync(l); }
    public async Task HideListAsync(int id,bool hidden=true){ var l=await GetListWithItemsAsync(id); if(l==null) return; l.IsHidden=hidden; await SaveListAsync(l); }
    public async Task<IReadOnlyList<ListItem>> GetItemsAsync(int listId)
    {
        await InitializeAsync(); var result=new List<ListItem>(); await using var c=Open(); await using var cmd=c.CreateCommand(); cmd.CommandText="SELECT * FROM ListItems WHERE ListId=$id ORDER BY SortOrder"; cmd.Parameters.AddWithValue("$id",listId);
        await using var r=await cmd.ExecuteReaderAsync(); while(await r.ReadAsync()) result.Add(new ListItem{Id=r.GetInt32(0),ListId=r.GetInt32(1),Text=r.GetString(2),IsChecked=r.GetInt32(3)==1,SortOrder=r.GetInt32(4),DueDate=r.IsDBNull(5)?null:P(r.GetString(5)),Priority=(Priority)r.GetInt32(6)}); return result;
    }
    public async Task<ListItem> SaveItemAsync(ListItem item)
    {
        await InitializeAsync(); if(string.IsNullOrWhiteSpace(item.Text)) throw new ArgumentException("Item text must not be empty."); item.Text=item.Text.Trim();
        await using var c=Open(); await using var cmd=c.CreateCommand();
        if(item.Id==0){ cmd.CommandText="INSERT INTO ListItems(ListId,Text,IsChecked,SortOrder,DueDate,Priority) VALUES($l,$t,$ch,$s,$d,$p); SELECT last_insert_rowid();"; }
        else { cmd.CommandText="UPDATE ListItems SET Text=$t,IsChecked=$ch,SortOrder=$s,DueDate=$d,Priority=$p WHERE Id=$id; SELECT $id;"; cmd.Parameters.AddWithValue("$id",item.Id); }
        cmd.Parameters.AddWithValue("$l",item.ListId); cmd.Parameters.AddWithValue("$t",item.Text); cmd.Parameters.AddWithValue("$ch",item.IsChecked?1:0); cmd.Parameters.AddWithValue("$s",item.SortOrder); cmd.Parameters.AddWithValue("$d",item.DueDate.HasValue?(object)F(item.DueDate.Value):DBNull.Value); cmd.Parameters.AddWithValue("$p",(int)item.Priority);
        item.Id=Convert.ToInt32(await cmd.ExecuteScalarAsync());
        item.Tags = TagSet.Normalize(item.Tags);
        await ReplaceTagsAsync(c, "ItemTags", "ItemId", item.Id, item.Tags);
        return item;
    }
    public async Task DeleteItemAsync(int id){ await InitializeAsync(); await using var c=Open(); await using var cmd=c.CreateCommand(); cmd.CommandText="DELETE FROM ListItems WHERE Id=$id"; cmd.Parameters.AddWithValue("$id",id); await cmd.ExecuteNonQueryAsync(); }
    public async Task ReorderItemsAsync(int listId, IReadOnlyList<int> orderedItemIds){ var items=(await GetItemsAsync(listId)).ToList(); for(int i=0;i<orderedItemIds.Count;i++){ var it=items.FirstOrDefault(x=>x.Id==orderedItemIds[i]); if(it!=null){ it.SortOrder=i; await SaveItemAsync(it);} } }
    public async Task<IReadOnlyList<Category>> GetCategoriesAsync(){ await InitializeAsync(); var result=new List<Category>(); await using var c=Open(); await using var cmd=c.CreateCommand(); cmd.CommandText="SELECT * FROM Categories ORDER BY Name"; await using var r=await cmd.ExecuteReaderAsync(); while(await r.ReadAsync()) result.Add(new Category{Id=r.GetInt32(0),Name=r.GetString(1),ColorHex=r.GetString(2)}); return result; }
    public async Task<Category> SaveCategoryAsync(Category category){ await InitializeAsync(); if(string.IsNullOrWhiteSpace(category.Name)) throw new ArgumentException("Category name must not be empty."); category.Name=category.Name.Trim(); if(string.IsNullOrWhiteSpace(category.ColorHex)) category.ColorHex="#DC2645"; await using var c=Open(); await using var cmd=c.CreateCommand(); if(category.Id==0){ cmd.CommandText="INSERT INTO Categories(Name,ColorHex) VALUES($n,$c); SELECT last_insert_rowid();"; } else { cmd.CommandText="UPDATE Categories SET Name=$n,ColorHex=$c WHERE Id=$id; SELECT $id;"; cmd.Parameters.AddWithValue("$id",category.Id);} cmd.Parameters.AddWithValue("$n",category.Name); cmd.Parameters.AddWithValue("$c",category.ColorHex); category.Id=Convert.ToInt32(await cmd.ExecuteScalarAsync()); return category; }
    public async Task DeleteCategoryAsync(int id){ await InitializeAsync(); await using var c=Open(); await using var cmd=c.CreateCommand(); cmd.CommandText="UPDATE Lists SET CategoryId=NULL WHERE CategoryId=$id; DELETE FROM Categories WHERE Id=$id;"; cmd.Parameters.AddWithValue("$id",id); await cmd.ExecuteNonQueryAsync(); }
    public async Task<IReadOnlyList<PadList>> SearchListsAsync(string query){ var all=await GetListsAsync(true); foreach(var l in all) l.Items=(await GetItemsAsync(l.Id)).ToList(); return ListQuery.Search(all,query).ToList(); }
    private static readonly System.Text.Json.JsonSerializerOptions TemplateJson = new() { PropertyNamingPolicy = System.Text.Json.JsonNamingPolicy.CamelCase };
    public async Task<IReadOnlyList<ListTemplate>> GetTemplatesAsync()
    {
        await InitializeAsync(); var result = new List<ListTemplate>();
        await using var c = Open(); await using var cmd = c.CreateCommand();
        cmd.CommandText = "SELECT Id, Name, CreatedAt, Payload FROM Templates ORDER BY Name";
        await using var r = await cmd.ExecuteReaderAsync();
        while (await r.ReadAsync())
        {
            var t = System.Text.Json.JsonSerializer.Deserialize<ListTemplate>(r.GetString(3), TemplateJson) ?? new ListTemplate();
            t.Id = r.GetInt32(0); t.Name = r.GetString(1); t.CreatedAt = P(r.GetString(2));
            t.Tags = TagSet.Normalize(t.Tags);
            foreach (var i in t.Items) i.Tags = TagSet.Normalize(i.Tags);
            result.Add(t);
        }
        return result;
    }
    public async Task<ListTemplate> SaveTemplateAsync(ListTemplate template)
    {
        await InitializeAsync();
        if (string.IsNullOrWhiteSpace(template.Name)) throw new ArgumentException("Template name must not be empty.");
        template.Name = template.Name.Trim();
        template.Tags = TagSet.Normalize(template.Tags);
        foreach (var i in template.Items) i.Tags = TagSet.Normalize(i.Tags);
        var payload = System.Text.Json.JsonSerializer.Serialize(template, TemplateJson);
        await using var c = Open(); await using var cmd = c.CreateCommand();
        if (template.Id == 0) { cmd.CommandText = "INSERT INTO Templates(Name,CreatedAt,Payload) VALUES($n,$c,$p); SELECT last_insert_rowid();"; }
        else { cmd.CommandText = "UPDATE Templates SET Name=$n,Payload=$p WHERE Id=$id; SELECT $id;"; cmd.Parameters.AddWithValue("$id", template.Id); }
        cmd.Parameters.AddWithValue("$n", template.Name); cmd.Parameters.AddWithValue("$c", F(template.CreatedAt)); cmd.Parameters.AddWithValue("$p", payload);
        template.Id = Convert.ToInt32(await cmd.ExecuteScalarAsync());
        return template;
    }
    public async Task DeleteTemplateAsync(int id){ await InitializeAsync(); await using var c=Open(); await using var cmd=c.CreateCommand(); cmd.CommandText="DELETE FROM Templates WHERE Id=$id"; cmd.Parameters.AddWithValue("$id",id); await cmd.ExecuteNonQueryAsync(); }
    public async Task ExportAsync(string dest){ await InitializeAsync(); File.Copy(_dbPath, dest, true); }
    public async Task ImportAsync(string src){ if(!File.Exists(src)) throw new FileNotFoundException(src); Directory.CreateDirectory(Path.GetDirectoryName(_dbPath)!); File.Copy(src,_dbPath,true); await InitializeAsync(); }
}
