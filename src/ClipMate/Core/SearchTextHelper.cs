namespace ClipMate.Core;

/// <summary>
/// 搜索关键词切分、SQL LIKE 转义、命中上下文片段与高亮切分（纯函数，便于自测）。
/// </summary>
public static class SearchTextHelper
{
    private static readonly char[] Separators = { ' ', '\t', '\r', '\n', '　' };

    /// <summary>按空白（含中文全角空格）切分关键词；空输入返回空数组。</summary>
    public static string[] SplitKeywords(string? filter) =>
        string.IsNullOrWhiteSpace(filter)
            ? Array.Empty<string>()
            : filter.Split(Separators, StringSplitOptions.RemoveEmptyEntries);

    /// <summary>转义 LIKE 通配符，避免用户输入 %、_、\ 时匹配到非预期内容。</summary>
    public static string EscapeLike(string keyword) =>
        keyword.Replace("\\", "\\\\").Replace("%", "\\%").Replace("_", "\\_");

    private static int FindFirstMatchIndex(string text, IReadOnlyList<string> keywords)
    {
        int best = -1;
        foreach (var kw in keywords)
        {
            if (string.IsNullOrEmpty(kw)) continue;
            var idx = text.IndexOf(kw, StringComparison.OrdinalIgnoreCase);
            if (idx >= 0 && (best < 0 || idx < best)) best = idx;
        }
        return best;
    }

    private static string Truncate(string text, int maxLen) =>
        text.Length > maxLen ? text[..maxLen] + "…" : text;

    /// <summary>
    /// 生成列表第一列显示文本：
    /// 若命中词已出现在普通预览里，沿用原预览；若命中在正文深处（前 160 字之外），
    /// 截取首个命中位置前后的上下文，让用户一眼看出为什么搜到了这条。
    /// </summary>
    public static string BuildDisplayText(
        string content, string fallbackPreview, IReadOnlyList<string> keywords, int maxLen = 160)
    {
        if (string.IsNullOrEmpty(content) || keywords.Count == 0)
            return Truncate(fallbackPreview, maxLen);

        var plain = content.Replace("\r", " ").Replace("\n", " ").Trim();
        var normalPreview = Truncate(plain, maxLen);
        if (FindFirstMatchIndex(normalPreview, keywords) >= 0)
            return normalPreview;

        var idx = FindFirstMatchIndex(plain, keywords);
        if (idx < 0) return normalPreview;

        var window = Math.Max(40, maxLen - 2);
        // 命中词前只留少量上下文（约 12 字），确保关键词落在列表列宽的可视范围内
        // 命中词靠近正文末尾时不要为了凑满窗口而把起点往前挪，否则关键词会被挤到列宽之外
        var start = Math.Max(0, idx - 12);
        var end = Math.Min(plain.Length, start + window);

        var slice = plain.Substring(start, end - start).Trim();
        return (start > 0 ? "…" : "") + slice + (end < plain.Length ? "…" : "");
    }

    /// <summary>
    /// 把文本按所有关键词切分为「普通片段 / 命中片段」序列（OrdinalIgnoreCase，重叠区间合并，片段拼接恰好等于原文本）。
    /// </summary>
    public static List<(string Text, bool IsMatch)> SplitByKeywords(string text, IReadOnlyList<string> keywords)
    {
        var result = new List<(string Text, bool IsMatch)>();
        if (string.IsNullOrEmpty(text)) return result;
        if (keywords.Count == 0)
        {
            result.Add((text, false));
            return result;
        }

        var ranges = new List<(int Start, int End)>();
        foreach (var kw in keywords)
        {
            if (string.IsNullOrEmpty(kw)) continue;
            var pos = 0;
            while (pos <= text.Length - kw.Length)
            {
                var hit = text.IndexOf(kw, pos, StringComparison.OrdinalIgnoreCase);
                if (hit < 0) break;
                ranges.Add((hit, hit + kw.Length));
                pos = hit + kw.Length;
            }
        }

        if (ranges.Count == 0)
        {
            result.Add((text, false));
            return result;
        }

        ranges.Sort((a, b) => a.Start != b.Start ? a.Start.CompareTo(b.Start) : a.End.CompareTo(b.End));
        var merged = new List<(int Start, int End)>();
        foreach (var r in ranges)
        {
            if (merged.Count == 0 || r.Start > merged[^1].End)
                merged.Add(r);
            else if (r.End > merged[^1].End)
                merged[^1] = (merged[^1].Start, r.End);
        }

        var cur = 0;
        foreach (var (s, e) in merged)
        {
            if (s > cur) result.Add((text.Substring(cur, s - cur), false));
            result.Add((text.Substring(s, e - s), true));
            cur = e;
        }
        if (cur < text.Length) result.Add((text.Substring(cur), false));
        return result;
    }
}
