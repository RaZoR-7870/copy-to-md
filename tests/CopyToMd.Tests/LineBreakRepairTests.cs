using CopyToMd.Configuration;
using CopyToMd.Conversion;
using CopyToMd.Target;
using Xunit;

namespace CopyToMd.Tests;

public sealed class LineBreakRepairTests
{
    private static string Plain(string input, StyleSettings? style = null) =>
        new ConversionService(style).Convert(null, null, input, OutputMode.PlainText).Text;

    private const string Sample = "Trajectory prediction is a funda-\nmental problem in autonomous driv-\ning. Existing methods often fail\nto capture multi-modal behaviors.";
    private const string Expected = "Trajectory prediction is a fundamental problem in autonomous driving. Existing methods often fail to capture multi-modal behaviors.";

    [Theory]
    [InlineData(OutputMode.PlainText)]
    [InlineData(OutputMode.Markdown)]
    [InlineData(OutputMode.Word)]
    public void AllTargetsRepairWrappedPaperText(OutputMode mode) => StaTestRunner.Run(() =>
    {
        var result = new ConversionService().Convert(null, null, Sample, mode);
        Assert.Equal(Expected, result.Text);
        if (mode == OutputMode.Word) Assert.NotNull(result.Rtf);
    });

    [Theory]
    [InlineData("这 是 一 段 关 于 轨 迹 预 测 的\r\n研究文字。\r\n\r\n第二段。", "这是一段关于轨迹预测的研究文字。\r\n\r\n第二段。")]
    [InlineData("在中文和 English 之间保留空白，\n并修复异常空格。", "在中文和 English 之间保留空白，并修复异常空格。")]
    [InlineData("a well-\nknown multi-\nmodal method", "a well-known multi-modal method")]
    [InlineData("a state-\nof-the-art model", "a state-of-the-art model")]
    [InlineData("soft\u00ad\nware", "software")]
    [InlineData("A sufficiently long line that ends\nwith a new word.", "A sufficiently long line that ends with a new word.")]
    [InlineData("This is a method\nfor trajectory prediction.", "This is a method for trajectory prediction.")]
    public void RepairsLikelyWraps(string input, string expected) => Assert.Equal(expected, Plain(input));

    [Theory]
    [InlineData("摘要\n本文研究轨迹预测。\n实验设计\n分组一\n分组二")]
    [InlineData("一、原 理\n二、方 法\n1. 列 表\n2. 列 表")]
    [InlineData("The last line of a sentence.\nsecond paragraph\n\nAnother paragraph.")]
    [InlineData("Ordinary prose without punctuation\n    indented continuation")]
    [InlineData("First line ends in two spaces  \nexplicit break")]
    [InlineData("A sufficiently long line of prose\nhttps://example.org/abc-def\nanother line")]
    [InlineData("x = a + b\ny = f(x)\n$$\n这 是 公式内部 的内容\n$$\n\\[\na-\nb\n\\]")]
    [InlineData("```python\n    return '中 文'\nvery_long_variable = a -\n    b\n```")]
    [InlineData("列 名\t数 据\n中 文\t123\n| 表 格 | 标 题 |")]
    [InlineData("1\n2\n3\n第 4 页\nPage 5 of 8")]
    [InlineData("This is a complete paragraph.\nThis is the next paragraph.")]
    public void ProtectsStructure(string input) => Assert.Equal(input, Plain(input));

    [Fact]
    public void RemovesOnlyRepeatedMarginsAtPageEdges()
    {
        var input = "Paper Title\nThis sentence extends across\nPage 1 of 2\n\fPaper Title\ntwo separate pages.\nPage 2 of 2";
        Assert.Equal("This sentence extends across two separate pages.", Plain(input));
        Assert.Equal("第一段正文。\n第二段正文。", Plain("第一段正文。\n会议资料\n第 1 页\f第二段正文。\n会议资料\n第 2 页"));
    }

    [Fact]
    public void MarkupAndParagraphsRemainSeparate()
    {
        var result = new ConversionService().Convert("<p><b>funda-<br>mental</b> <i>study</i></p><p>中 文<br>段落</p>", null, null, OutputMode.Markdown);
        Assert.Equal("**fundamental** *study*\n中文段落", result.Text);
        Assert.Equal("First.\n\nSecond.", new ConversionService().Convert(null, null, "First.\n\nSecond.", OutputMode.Markdown).Text);
    }

    [Fact]
    public void CanDisableRepairWithoutChangingOriginalSoftBreakPolicy()
    {
        var style = new StyleSettings { RepairLineBreaks = false };
        Assert.Equal(Sample, Plain(Sample, style));
        Assert.Equal("中 文", Plain("中 文", StyleSettings.PreserveAll()));
        Assert.Equal("a b", new ConversionService(style).Convert("<p>a<br>b</p>", null, null, OutputMode.PlainText).Text);
    }

    [Fact]
    public void SettingsRoundTripWithoutMigration()
    {
        var path = Path.GetTempFileName();
        try
        {
            File.WriteAllText(path, """{"ConfigVersion":2,"HotKey":"Ctrl+Alt+V","Style":{"KeepBold":false}}""");
            var settings = AppSettings.Load(path);
            Assert.True(settings.Style.RepairLineBreaks);
            settings.Style.RepairLineBreaks = false;
            settings.Save(path);
            var saved = AppSettings.Load(path);
            Assert.False(saved.Style.RepairLineBreaks);
            Assert.False(saved.Style.KeepBold);
            Assert.Equal("Ctrl+Alt+V", saved.HotKey);
        }
        finally { File.Delete(path); }
    }
}
