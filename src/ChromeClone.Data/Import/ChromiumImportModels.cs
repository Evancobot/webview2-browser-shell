namespace ChromeClone.Data.Import;

/// <summary>一次 Chromium 导入的进度上报（供 IProgress 回调，不弹模态、不阻塞 UI）。</summary>
public sealed record ImportProgress(string Stage, int Processed, int Total)
{
    /// <summary>0~1 的完成比例，Total 为 0 时返回 1。</summary>
    public double Fraction => Total <= 0 ? 1.0 : Math.Clamp((double)Processed / Total, 0.0, 1.0);
}

/// <summary>导入结果计数。坏行/缺字段计入 Skipped，不使整批失败。</summary>
public sealed class ChromiumImportResult
{
    public int UrlsImported { get; set; }
    public int VisitsImported { get; set; }
    public int BookmarksImported { get; set; }
    public int Skipped { get; set; }

    /// <summary>是否实际处理了 History 文件（缺失则为 false）。</summary>
    public bool HistoryProcessed { get; set; }

    /// <summary>是否实际处理了 Bookmarks 文件（缺失则为 false）。</summary>
    public bool BookmarksProcessed { get; set; }

    public override string ToString()
        => $"Urls={UrlsImported}, Visits={VisitsImported}, Bookmarks={BookmarksImported}, Skipped={Skipped}";
}
