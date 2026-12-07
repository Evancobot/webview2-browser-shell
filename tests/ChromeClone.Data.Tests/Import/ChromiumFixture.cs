using Microsoft.Data.Sqlite;

namespace ChromeClone.Data.Tests.Import;

/// <summary>
/// 在临时目录生成 Chromium 同构的 History（SQLite）+ Bookmarks（JSON）夹具，
/// 含坏行/缺字段行、多层文件夹、三棵标准根，供导入器做确定性验证。
/// </summary>
public sealed class ChromiumFixture : IDisposable
{
    public string ProfileDirectory { get; }
    public string HistoryPath { get; }
    public string BookmarksPath { get; }

    public const long SampleChromiumUs = 13441101487909843; // 计划锁定样本 → 2026-12-07T07:18:07Z

    public ChromiumFixture()
    {
        ProfileDirectory = Path.Combine(Path.GetTempPath(), $"chromeclone-fixture-{Guid.NewGuid():N}");
        Directory.CreateDirectory(ProfileDirectory);
        HistoryPath = Path.Combine(ProfileDirectory, "History");
        BookmarksPath = Path.Combine(ProfileDirectory, "Bookmarks");
    }

    /// <summary>
    /// 建 Chromium 同构 urls/visits 表并写入：正常 url、空 url 坏行、缺字段风险行，
    /// 以及对应 visits（含一条指向不存在 url 的孤儿 visit）。返回正常 url 数量。
    /// </summary>
    public int BuildHistory(int goodUrlCount = 25)
    {
        using var connection = new SqliteConnection(new SqliteConnectionStringBuilder
        {
            DataSource = HistoryPath,
            Mode = SqliteOpenMode.ReadWriteCreate,
        }.ToString());
        connection.Open();

        using (var ddl = connection.CreateCommand())
        {
            ddl.CommandText = """
                CREATE TABLE urls (
                    id INTEGER PRIMARY KEY,
                    url LONGVARCHAR,
                    title LONGVARCHAR,
                    visit_count INTEGER DEFAULT 0,
                    typed_count INTEGER DEFAULT 0,
                    last_visit_time INTEGER NOT NULL,
                    hidden INTEGER DEFAULT 0
                );
                CREATE TABLE visits (
                    id INTEGER PRIMARY KEY,
                    url INTEGER,
                    visit_time INTEGER NOT NULL,
                    from_visit INTEGER,
                    foreign_key INTEGER NOT NULL
                );
                """;
            ddl.ExecuteNonQuery();
        }

        for (var i = 1; i <= goodUrlCount; i++)
        {
            using var insert = connection.CreateCommand();
            insert.CommandText = """
                INSERT INTO urls (id, url, title, visit_count, typed_count, last_visit_time, hidden)
                VALUES ($id, $url, $title, $visits, $typed, $time, $hidden);
                """;
            insert.Parameters.AddWithValue("$id", i);
            insert.Parameters.AddWithValue("$url", $"https://example.com/page/{i}");
            insert.Parameters.AddWithValue("$title", $"Page {i}");
            insert.Parameters.AddWithValue("$visits", i);
            insert.Parameters.AddWithValue("$typed", i % 2);
            insert.Parameters.AddWithValue("$time", SampleChromiumUs + i);
            insert.Parameters.AddWithValue("$hidden", 0);
            insert.ExecuteNonQuery();

            using var visit = connection.CreateCommand();
            visit.CommandText = """
                INSERT INTO visits (id, url, visit_time, from_visit, foreign_key)
                VALUES ($id, $url, $time, $from, $fk);
                """;
            visit.Parameters.AddWithValue("$id", i);
            visit.Parameters.AddWithValue("$url", i);
            visit.Parameters.AddWithValue("$time", SampleChromiumUs + i);
            visit.Parameters.AddWithValue("$from", i == 1 ? (object)DBNull.Value : i - 1);
            visit.Parameters.AddWithValue("$fk", i);
            visit.ExecuteNonQuery();
        }

        // 坏行：url 为 NULL，应被跳过计数而非中断。
        using (var bad = connection.CreateCommand())
        {
            bad.CommandText = "INSERT INTO urls (id, url, title, last_visit_time) VALUES (1001, NULL, 'broken', $time);";
            bad.Parameters.AddWithValue("$time", SampleChromiumUs);
            bad.ExecuteNonQuery();
        }

        // 孤儿 visit：foreign_key 指向不存在的 url，应被跳过。
        using (var orphan = connection.CreateCommand())
        {
            orphan.CommandText = "INSERT INTO visits (id, url, visit_time, foreign_key) VALUES (9001, 9999, $time, 9999);";
            orphan.Parameters.AddWithValue("$time", SampleChromiumUs);
            orphan.ExecuteNonQuery();
        }

        return goodUrlCount;
    }

    /// <summary>
    /// 生成 ≥20 个 url、多层 folder、三棵标准根 + 一个应被跳过的非标准根的 Bookmarks JSON。
    /// 返回 (url 节点数, folder 节点数)，三棵根本身也算 folder。
    /// </summary>
    public (int UrlCount, int FolderCount) BuildBookmarks()
    {
        var roots = new Dictionary<string, object?>
        {
            ["bookmark_bar"] = BuildRoot("bookmark_bar", "书签栏", guid: "root-bar", childUrlStart: 1, childUrlCount: 10, nested: true),
            ["other"] = BuildRoot("other", "其他书签", guid: "root-other", childUrlStart: 11, childUrlCount: 8, nested: false),
            ["synced"] = BuildRoot("synced", "移动书签", guid: "root-synced", childUrlStart: 19, childUrlCount: 4, nested: false),
            // 非标准根：导入器只认三棵标准根，此根及其子节点必须被忽略。
            ["workspaces_v2"] = BuildRoot("workspaces_v2", "工作区", guid: "root-ws", childUrlStart: 100, childUrlCount: 5, nested: false),
        };

        var payload = new Dictionary<string, object?>
        {
            ["roots"] = roots,
            ["version"] = 1,
        };

        File.WriteAllText(BookmarksPath, System.Text.Json.JsonSerializer.Serialize(payload));

        // 3 标准根 folder + bookmark_bar 内 1 个嵌套 folder；url = 10+8+4+2(nested) = 24。
        return (24, 4);
    }

    private static Dictionary<string, object?> BuildRoot(
        string name, string title, string guid, int childUrlStart, int childUrlCount, bool nested)
    {
        var children = new List<Dictionary<string, object?>>();
        for (var i = 0; i < childUrlCount; i++)
        {
            var index = childUrlStart + i;
            children.Add(UrlNode($"bm-{index}", $"Mark {index}", $"https://bookmark.example/{index}"));
        }

        if (nested)
        {
            var nestedFolder = new Dictionary<string, object?>
            {
                ["type"] = "folder",
                ["name"] = "Nested Folder",
                ["guid"] = "folder-nested",
                ["date_added"] = SampleChromiumUs.ToString(),
                ["children"] = new List<Dictionary<string, object?>>
                {
                    UrlNode("bm-nested-1", "Nested 1", "https://bookmark.example/nested/1"),
                    UrlNode("bm-nested-2", "Nested 2", "https://bookmark.example/nested/2"),
                },
            };
            children.Add(nestedFolder);
        }

        return new Dictionary<string, object?>
        {
            ["type"] = "folder",
            ["name"] = title,
            ["guid"] = guid,
            ["date_added"] = SampleChromiumUs.ToString(),
            ["children"] = children,
        };
    }

    private static Dictionary<string, object?> UrlNode(string guid, string name, string url) => new()
    {
        ["type"] = "url",
        ["name"] = name,
        ["guid"] = guid,
        ["url"] = url,
        ["date_added"] = SampleChromiumUs.ToString(),
    };

    public void Dispose()
    {
        SqliteConnection.ClearAllPools();
        try
        {
            if (Directory.Exists(ProfileDirectory))
            {
                Directory.Delete(ProfileDirectory, recursive: true);
            }
        }
        catch (IOException)
        {
            // 临时目录清理失败不影响测试结论。
        }
    }
}
