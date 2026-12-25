using ClipMate.Core;

/// <summary>
/// 搜索功能自测：关键词切分、跨分组、多关键词 AND、大小写不敏感、通配符转义、
/// 默认不限 200 条、正文深处命中片段与重叠关键词高亮切分。
/// </summary>
static class SearchHarness
{
    public static int Run()
    {
        var dir = Path.Combine(Path.GetTempPath(), "clipmate_search_test_" + Guid.NewGuid().ToString("N")[..8]);
        Directory.CreateDirectory(dir);

        int failures = 0;
        void Check(string name, bool ok)
        {
            Console.WriteLine((ok ? "  PASS  " : "  FAIL  ") + name);
            if (!ok) failures++;
        }

        Console.WriteLine("[1] 关键词切分");
        Check("空输入/纯空白 → 0 个关键词",
            SearchTextHelper.SplitKeywords(null).Length == 0 &&
            SearchTextHelper.SplitKeywords(" 　 ")!.Length == 0);
        var ks = SearchTextHelper.SplitKeywords("  hello\tworld　测试 ");
        Check("半角/Tab/全角空格切分", ks.SequenceEqual(new[] { "hello", "world", "测试" }));

        Console.WriteLine("[2] 跨分组 + 多关键词 + 大小写");
        using (var s = new Storage(Path.Combine(dir, "search1.db")))
        {
            var gid = s.AddGroup("密码");
            s.AddText("GitHub Password=MySecret123", groupId: gid);
            s.AddText("GitHub 普通笔记");
            s.AddText("测试用例导入文件.xlsx");
            s.AddText("其他导入文件.docx");
            s.AddText("测试报告汇总.pdf");
            s.AddText("ClipMate-Setup.exe 下载地址");

            Check("未分组内搜密码分组的词 → 搜不到",
                s.GetEntries(ClipGroup.UngroupedId, "MySecret").Count == 0);
            var global = s.GetEntries(-2, "MySecret");
            Check("全局(-2)搜 MySecret → 跨分组命中 1 条且分组正确",
                global.Count == 1 && global[0].GroupId == gid);

            Check("多关键词 AND + 全角空格 → 只命中同时含两者的条目",
                s.GetEntries(-2, "测试　导入").Count == 1 &&
                s.GetEntries(-2, "测试　导入")[0].Content == "测试用例导入文件.xlsx");

            Check("英文大小写不敏感（大写搜小写）",
                s.GetEntries(-2, "clipmate-setup").Count == 1);
            Check("英文大小写不敏感（小写搜大写）",
                s.GetEntries(-2, "mysecret123").Count == 1);
        }

        Console.WriteLine("[3] LIKE 通配符转义");
        using (var s = new Storage(Path.Combine(dir, "search2.db")))
        {
            s.AddText("100% 完成");
            s.AddText("普通无通配符文本 abc");
            s.AddText("a_b 下划线字面量");
            s.AddText("axb 不是下划线");
            s.AddText(@"C:\tools\app.exe 路径");

            Check("搜 % 只命中字面含 % 的条目",
                s.GetEntries(-2, "%").Count == 1 &&
                s.GetEntries(-2, "%")[0].Content.Contains("100%"));
            Check("搜下划线 a_b 不当通配符",
                s.GetEntries(-2, "a_b").Count == 1 &&
                s.GetEntries(-2, "a_b")[0].Content.Contains("下划线字面量"));
            Check("搜反斜杠路径不报错且命中",
                s.GetEntries(-2, @"\tools").Count == 1);
        }

        Console.WriteLine("[4] 默认不截断 200 条");
        using (var s = new Storage(Path.Combine(dir, "search4.db")))
        {
            for (int i = 0; i < 260; i++) s.AddText($"批量条目 序号{i:D3}");
            Check("260 条默认全部返回（不再静默截断为 200）",
                s.GetEntries(ClipGroup.UngroupedId).Count == 260);
            Check("显式指定 limit=10 仍生效",
                s.GetEntries(ClipGroup.UngroupedId, limit: 10).Count == 10);
            Check("260 条里按关键词能搜到靠后的第 251 条",
                s.GetEntries(ClipGroup.UngroupedId, "序号250").Count == 1);
        }

        Console.WriteLine("[5] 命中上下文片段与高亮切分");
        {
            var longText = new string('前', 300) + "TargetToken" + new string('后', 300);
            var snippet = SearchTextHelper.BuildDisplayText(longText, "fallback", new[] { "TargetToken" });
            Check("正文深处（>160字）命中时片段包含关键词且带前省略号",
                snippet.Contains("TargetToken") && snippet.StartsWith("…") && snippet.Length <= 165);
            Check("片段里关键词紧跟前省略号（位于列宽可视范围前部）",
                snippet.IndexOf("TargetToken", StringComparison.Ordinal) <= 16);

            var tailText = new string('前', 500) + "TargetToken" + " - PingCode";
            var tailSnippet = SearchTextHelper.BuildDisplayText(tailText, "fallback", new[] { "TargetToken" });
            Check("命中词靠近正文末尾时片段仍以关键词前 12 字起始（关键词不被挤到列宽外）",
                tailSnippet.StartsWith("…") &&
                tailSnippet.IndexOf("TargetToken", StringComparison.Ordinal) <= 16 &&
                tailSnippet.EndsWith("PingCode"));

            var early = SearchTextHelper.BuildDisplayText("开头就命中 TargetToken 的短句", "fb", new[] { "targettoken" });
            Check("普通预览已含关键词时保持原预览不加前省略号",
                early.StartsWith("开头就命中") && !early.StartsWith("…"));

            var segs = SearchTextHelper.SplitByKeywords("FooBar foobar baz", new[] { "foobar", "bar" });
            Check("重叠关键词区间合并且拼接后等于原文本",
                string.Concat(segs.Select(x => x.Text)) == "FooBar foobar baz" &&
                segs.Count(x => x.IsMatch) == 2 &&
                segs.First(x => x.IsMatch).Text == "FooBar");
        }

        try { Directory.Delete(dir, recursive: true); } catch { }
        Console.WriteLine();
        Console.WriteLine(failures == 0 ? "搜索自测全部通过 ✅" : $"{failures} 项搜索自测失败 ❌");
        return failures;
    }
}
