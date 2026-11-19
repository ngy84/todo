using System.Text;
using ToDo.Core;

namespace ToDo.Core.Tests;

public class CsvTests
{
    private static string[][] Rows(string text) => Csv.Parse(text).Select(r => r.Fields.ToArray()).ToArray();

    [Fact]
    public void Simple_Rows()
    {
        var r = Rows("a,b,c\n1,2,3\n");
        Assert.Equal(2, r.Length);
        Assert.Equal(new[] { "a", "b", "c" }, r[0]);
        Assert.Equal(new[] { "1", "2", "3" }, r[1]);
    }

    [Theory]
    [InlineData("a,b\r\nc,d\r\n")]
    [InlineData("a,b\nc,d")]
    [InlineData("a,b\rc,d\r")]
    public void LineBreakStyles_AreAccepted(string text) =>
        Assert.Equal(2, Csv.Parse(text).Count);

    [Fact]
    public void Quoted_CommaNewlineAndDoubledQuote()
    {
        var r = Rows("\"a,b\",\"line1\nline2\",\"say \"\"hi\"\"\"\n");
        Assert.Equal(new[] { "a,b", "line1\nline2", "say \"hi\"" }, r[0]);
    }

    [Fact]
    public void QuotedCrLf_IsKeptInsideTheCell() =>
        Assert.Equal("x\r\ny", Rows("\"x\r\ny\",z")[0][0]);

    [Fact]
    public void EmptyCells_AreKept()
    {
        var r = Rows(",,\n,x,");
        Assert.Equal(new[] { "", "", "" }, r[0]);
        Assert.Equal(new[] { "", "x", "" }, r[1]);
    }

    [Fact]
    public void BlankLines_AreSkipped() =>
        Assert.Equal(2, Csv.Parse("a\n\n\nb\n\n").Count);

    [Fact]
    public void LastRecord_WithoutNewline_IsKept() =>
        Assert.Equal(new[] { "b", "2" }, Rows("a,1\nb,2")[1]);

    [Fact]
    public void EmptyText_GivesNoRecords() => Assert.Empty(Csv.Parse(""));

    [Fact]
    public void UnclosedQuote_Throws() =>
        Assert.Throws<FormatException>(() => Csv.Parse("a,\"b\nc"));

    [Fact]
    public void QuoteInsideAnUnquotedCell_IsALiteral() =>
        Assert.Equal("5\"inch", Rows("5\"inch,x")[0][0]);

    [Fact]
    public void LineNumbers_PointToTheStartOfEachRecord()
    {
        var recs = Csv.Parse("h1,h2\n\"a\nb\",c\n\nd,e\n");
        Assert.Equal(new[] { 1, 2, 5 }, recs.Select(r => r.Line).ToArray());
    }

    [Fact]
    public void Escape_QuotesOnlyWhenNeeded()
    {
        Assert.Equal("abc", Csv.Escape("abc"));
        Assert.Equal("\"a,b\"", Csv.Escape("a,b"));
        Assert.Equal("\"a\"\"b\"", Csv.Escape("a\"b"));
        Assert.Equal("\"a\nb\"", Csv.Escape("a\nb"));
        Assert.Equal("", Csv.Escape(null));
    }

    [Fact]
    public void Write_ThenParse_RoundTrips()
    {
        var src = new[] { new[] { "a,b", "line1\nline2", "q\"q" }, new[] { "", "x", "" } };
        var back = Rows(Csv.Write(src));
        Assert.Equal(src[0], back[0]);
        Assert.Equal(src[1], back[1]);
    }

    // ───────── 文字コード ─────────

    [Fact]
    public void Decode_Utf8WithBom_StripsTheBom()
    {
        var bytes = new byte[] { 0xEF, 0xBB, 0xBF }.Concat(Encoding.UTF8.GetBytes("タイトル,x")).ToArray();
        Assert.Equal("タイトル,x", Csv.Decode(bytes));
    }

    [Fact]
    public void Decode_Utf8WithoutBom() =>
        Assert.Equal("タイトル,メモ", Csv.Decode(Encoding.UTF8.GetBytes("タイトル,メモ")));

    [Fact]
    public void Decode_ShiftJis_IsDetected()
    {
        Encoding.RegisterProvider(CodePagesEncodingProvider.Instance);
        var bytes = Encoding.GetEncoding(932).GetBytes("タイトル,セクション\n買い物,仕事");
        Assert.Equal("タイトル,セクション\n買い物,仕事", Csv.Decode(bytes));
    }

    [Fact]
    public void Decode_Utf16WithBom()
    {
        var bytes = new byte[] { 0xFF, 0xFE }.Concat(Encoding.Unicode.GetBytes("タイトル")).ToArray();
        Assert.Equal("タイトル", Csv.Decode(bytes));
    }

    [Fact]
    public void Decode_AsciiOnly_IsPlain() => Assert.Equal("a,b", Csv.Decode(Encoding.ASCII.GetBytes("a,b")));
}

public class TaskCsvTests
{
    private const string H = "タイトル,セクション,ステータス,期限,通知,タグ,フラグ,今日のタスク,メモ,サブタスク\n";

    private static CsvTask One(string row)
    {
        var p = TaskCsv.Parse(H + row);
        Assert.Empty(p.Errors);
        return Assert.Single(p.Rows).Task;
    }

    [Fact]
    public void FullRow_IsParsedIntoEveryField()
    {
        var t = One("レポート,仕事,進行中,2026-12-01 17:00,2026-12-01 09:00,重要;報告,1,1,\"第 1 章\nまで\",構成|下書き");
        Assert.Equal("レポート", t.Title);
        Assert.Equal("仕事", t.Section);
        Assert.Equal("進行中", t.Status);
        Assert.Equal(new DateTime(2026, 12, 1, 17, 0, 0), t.Due);
        Assert.True(t.DueHasTime);
        Assert.Equal(new DateTime(2026, 12, 1, 9, 0, 0), t.Notify);
        Assert.Equal(new[] { "重要", "報告" }, t.Tags);
        Assert.True(t.Flag);
        Assert.True(t.Today);
        Assert.Equal("第 1 章\nまで", t.Memo);
        Assert.Equal(new[] { "構成", "下書き" }, t.Subtasks);
    }

    [Fact]
    public void TitleOnly_Row_HasEmptyDefaults()
    {
        var t = One("牛乳,,,,,,,,,");
        Assert.Equal("牛乳", t.Title);
        Assert.Equal("", t.Section);
        Assert.Null(t.Due);
        Assert.Null(t.Notify);
        Assert.Empty(t.Tags);
        Assert.False(t.Flag);
        Assert.False(t.Today);
        Assert.Empty(t.Subtasks);
    }

    [Fact]
    public void ColumnsAreMatchedByName_InAnyOrder_AndUnknownColumnsAreIgnored()
    {
        var p = TaskCsv.Parse("メモ,不明な列,タイトル,期限\nm,zzz,T,2026/1/5\n");
        var t = Assert.Single(p.Rows).Task;
        Assert.Equal("T", t.Title);
        Assert.Equal("m", t.Memo);
        Assert.Equal(new DateTime(2026, 1, 5), t.Due);
        Assert.False(t.DueHasTime);
    }

    [Fact]
    public void EnglishHeaders_AreAccepted()
    {
        var p = TaskCsv.Parse("Title,Section,Due,Flag\nA,S,2026-02-03,yes\n");
        var t = Assert.Single(p.Rows).Task;
        Assert.Equal("S", t.Section);
        Assert.Equal(new DateTime(2026, 2, 3), t.Due);
        Assert.True(t.Flag);
    }

    [Fact]
    public void HeaderWithBom_IsStillRecognized()
    {
        var p = TaskCsv.Parse("﻿タイトル\nA\n");
        Assert.Single(p.Rows);
    }

    [Fact]
    public void MissingTitleColumn_IsFatal()
    {
        var p = TaskCsv.Parse("セクション,期限\nS,2026-01-01\n");
        Assert.NotNull(p.FatalError);
        Assert.False(p.CanImport);
    }

    [Fact]
    public void EmptyFile_IsFatal() => Assert.NotNull(TaskCsv.Parse("").FatalError);

    [Fact]
    public void HeaderOnly_IsFatal_NothingToImport() => Assert.NotNull(TaskCsv.Parse(H).FatalError);

    [Fact]
    public void UnclosedQuote_IsFatal() => Assert.NotNull(TaskCsv.Parse(H + "\"abc,,\n").FatalError);

    [Fact]
    public void BadRows_AreReportedWithTheirLine_AndSkipped()
    {
        var p = TaskCsv.Parse(H + "OK1,,,,,,,,,\n,,,,,,,,,\n,S,,,,,,,,\nBad,,,not-a-date,,,,,,\nBad2,,,,xx,,,,,\nOK2,,,,,,,,,\n");
        Assert.Equal(new[] { "OK1", "OK2" }, p.Rows.Select(r => r.Task.Title).ToArray());
        Assert.Equal(3, p.Errors.Count);
        Assert.Equal(new[] { 4, 5, 6 }, p.Errors.Select(e => e.Line).ToArray());
        Assert.Contains("タイトル", p.Errors[0].Message);
        Assert.Contains("期限", p.Errors[1].Message);
        Assert.Contains("通知", p.Errors[2].Message);
        Assert.True(p.CanImport);
    }

    [Fact]
    public void BlankRows_AreIgnoredSilently()
    {
        var p = TaskCsv.Parse(H + "\n,,,,,,,,,\nA,,,,,,,,,\n");
        Assert.Single(p.Rows);
        Assert.Empty(p.Errors);
    }

    [Theory]
    [InlineData("2026-12-01", false, 0)]
    [InlineData("2026/12/1", false, 0)]
    [InlineData("2026/12/01", false, 0)]
    [InlineData("2026-12-01 09:30", true, 9)]
    [InlineData("2026/12/1 9:30", true, 9)]
    [InlineData("2026-12-01T17:00", true, 17)]
    public void DateFormats(string text, bool hasTime, int hour)
    {
        Assert.True(TaskCsv.TryParseDate(text, out var d, out var ht));
        Assert.Equal(new DateTime(2026, 12, 1).Date, d.Date);
        Assert.Equal(hasTime, ht);
        Assert.Equal(hour, d.Hour);
    }

    [Theory]
    [InlineData("12/1")]
    [InlineData("明日")]
    [InlineData("2026-13-01")]
    [InlineData("2026-02-30")]
    public void BadDates_AreRejected(string text) => Assert.False(TaskCsv.TryParseDate(text, out _, out _));

    [Fact]
    public void NotifyWithDateOnly_Defaults_To9am()
    {
        var t = One("A,,,,2026-05-06,,,,,");
        Assert.Equal(new DateTime(2026, 5, 6, 9, 0, 0), t.Notify);
    }

    [Theory]
    [InlineData("1", true)]
    [InlineData("TRUE", true)]
    [InlineData("はい", true)]
    [InlineData("○", true)]
    [InlineData("0", false)]
    [InlineData("", false)]
    [InlineData("no", false)]
    public void Flag_Values(string v, bool expected) => Assert.Equal(expected, One($"A,,,,,,{v},,,").Flag);

    [Fact]
    public void Tags_AreSplit_Trimmed_HashRemoved_AndDeduplicated()
    {
        var t = One("A,,,,,\"#a ; B;；a;  \",,,,");
        Assert.Equal(new[] { "a", "B" }, t.Tags);
    }

    [Fact]
    public void Subtasks_AreSplitOnBar_AndEmptiesDropped()
    {
        var t = One("A,,,,,,,,,x||y|  |z");
        Assert.Equal(new[] { "x", "y", "z" }, t.Subtasks);
    }

    [Fact]
    public void RowLimit_OmitsTheRest_AndCountsThem()
    {
        var sb = new StringBuilder(H);
        for (var i = 1; i <= TaskCsv.MaxRows + 5; i++) sb.Append("T").Append(i).Append(",,,,,,,,,\n");
        var p = TaskCsv.Parse(sb.ToString());
        Assert.Equal(TaskCsv.MaxRows, p.Rows.Count);
        Assert.Equal(5, p.OmittedRows);
    }

    [Fact]
    public void RowLimit_CountsErrorRowsToo()
    {
        var sb = new StringBuilder(H);
        for (var i = 0; i < TaskCsv.MaxRows; i++) sb.Append(",x,,,,,,,,\n");   // すべてエラー(タイトルなし)
        sb.Append("OK,,,,,,,,,\n");
        var p = TaskCsv.Parse(sb.ToString());
        Assert.Equal(TaskCsv.MaxRows, p.Errors.Count);
        Assert.Equal(1, p.OmittedRows);
    }

    // ───────── 書き出しと往復 ─────────

    private static CsvTask Sample(string title = "レポート") => new(
        title, "仕事", "進行中", new DateTime(2026, 12, 1, 17, 0, 0), true, new DateTime(2026, 12, 1, 9, 0, 0),
        new[] { "重要", "報告" }, true, true, "第 1 章\nまで, \"引用\"", new[] { "構成", "下書き" });

    [Fact]
    public void Write_ThenParse_RoundTripsEveryField()
    {
        var src = Sample();
        var p = TaskCsv.Parse(TaskCsv.Write(new[] { src }));
        Assert.Empty(p.Errors);
        var t = Assert.Single(p.Rows).Task;
        Assert.Equal(src.Title, t.Title);
        Assert.Equal(src.Section, t.Section);
        Assert.Equal(src.Status, t.Status);
        Assert.Equal(src.Due, t.Due);
        Assert.Equal(src.DueHasTime, t.DueHasTime);
        Assert.Equal(src.Notify, t.Notify);
        Assert.Equal(src.Tags, t.Tags);
        Assert.Equal(src.Flag, t.Flag);
        Assert.Equal(src.Today, t.Today);
        Assert.Equal(src.Memo, t.Memo);
        Assert.Equal(src.Subtasks, t.Subtasks);
    }

    [Fact]
    public void Write_DateOnlyDue_RoundTripsWithoutTime()
    {
        var src = Sample() with { Due = new DateTime(2026, 12, 1), DueHasTime = false, Notify = null };
        var t = Assert.Single(TaskCsv.Parse(TaskCsv.Write(new[] { src })).Rows).Task;
        Assert.Equal(new DateTime(2026, 12, 1), t.Due);
        Assert.False(t.DueHasTime);
        Assert.Null(t.Notify);
    }

    [Theory]
    [InlineData("=SUM(A1:A2)")]
    [InlineData("+1+2")]
    [InlineData("@cmd")]
    public void Formulas_AreNeutralisedOnWrite_AndRestoredOnRead(string title)
    {
        var csv = TaskCsv.Write(new[] { Sample(title) });
        Assert.Contains("'" + title, csv);                                  // ファイルでは数式にならない
        Assert.Equal(title, Assert.Single(TaskCsv.Parse(csv).Rows).Task.Title);   // 読み込むと元に戻る
    }

    [Fact]
    public void Title_StartingWithAnApostropheOnly_IsNotChanged()
    {
        var t = Assert.Single(TaskCsv.Parse(TaskCsv.Write(new[] { Sample("'quoted'") })).Rows).Task;
        Assert.Equal("'quoted'", t.Title);
    }

    [Fact]
    public void Template_IsValid_AndHasTheTwoExamples()
    {
        var p = TaskCsv.Parse(TaskCsv.Template());
        Assert.Empty(p.Errors);
        Assert.Equal(2, p.Rows.Count);
        Assert.Equal(new[] { "構成を決める", "下書き", "見直し" }, p.Rows[0].Task.Subtasks);
    }

    [Fact]
    public void Write_Empty_IsHeaderOnly() =>
        Assert.Equal(string.Join(",", TaskCsv.Header) + "\r\n", TaskCsv.Write(Array.Empty<CsvTask>()));
}
