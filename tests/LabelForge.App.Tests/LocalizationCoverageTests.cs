using System.IO;
using System.Text.RegularExpressions;
using System.Xml.Linq;

namespace LabelForge.App.Tests;

public class LocalizationCoverageTests
{
    private static readonly string Root = FindRoot();
    private static readonly string App = Path.Combine(Root, "src", "LabelForge.App");

    // Proper names and sample data that stay the same in every language.
    private static readonly HashSet<string> Allowed =
    [
        "LabelForge", "YOLO ONNX", "SAM3 API", "Height",
        "person&#x0a;bicycle&#x0a;car&#x0a;motorcycle&#x0a;airplane&#x0a;bus&#x0a;train&#x0a;truck&#x0a;boat", // AutoLabel class sample
        "nose, left_eye, right_eye", // keypoint schema sample
    ];

    private static string FindRoot()
    {
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (dir is not null && !File.Exists(Path.Combine(dir.FullName, "LabelForge.slnx"))) dir = dir.Parent;
        return dir?.FullName ?? throw new InvalidOperationException("LabelForge.slnx not found above the test assembly.");
    }

    private static HashSet<string> Keys(string language)
    {
        XNamespace x = "http://schemas.microsoft.com/winfx/2006/xaml";
        return XDocument.Load(Path.Combine(App, "Localization", $"Strings.{language}.xaml"))
            .Root!.Elements().Select(e => (string?)e.Attribute(x + "Key")).OfType<string>().ToHashSet();
    }

    private static IEnumerable<string> SourceFiles(string pattern) =>
        Directory.EnumerateFiles(App, pattern, SearchOption.AllDirectories)
            .Where(f => !f.Contains($"{Path.DirectorySeparatorChar}bin{Path.DirectorySeparatorChar}")
                     && !f.Contains($"{Path.DirectorySeparatorChar}obj{Path.DirectorySeparatorChar}"));

    private static IEnumerable<(string File, int Line, string Text)> Lines(string pattern) =>
        SourceFiles(pattern).SelectMany(f => File.ReadLines(f).Select((t, i) => (Path.GetRelativePath(App, f), i + 1, t)));

    [Fact]
    public void LanguageFiles_HaveSameKeys()
    {
        var hu = Keys("hu");
        var en = Keys("en");
        var diff = hu.Except(en).Select(k => "only hu: " + k).Concat(en.Except(hu).Select(k => "only en: " + k)).ToList();
        Assert.True(diff.Count == 0, string.Join(Environment.NewLine, diff));
    }

    [Fact]
    public void EveryReferencedKey_Exists()
    {
        var hu = Keys("hu");
        var xamlRefs = Lines("*.xaml").SelectMany(l => Regex.Matches(l.Text, @"\{DynamicResource\s+([^}\s]+)\}")
            .Select(m => (l.File, l.Line, Key: m.Groups[1].Value)))
            .Where(r => r.Key.Contains('.') && !Regex.IsMatch(r.Key, "(Brush|Style|Color|Font)$"));
        var csRefs = Lines("*.cs").SelectMany(l => Regex.Matches(l.Text, @"(?:Localize|TryFindResource|Text)\(""([^""]+)""")
            .Select(m => (l.File, l.Line, Key: m.Groups[1].Value)))
            .Where(r => r.Key.Contains('.'));
        var missing = xamlRefs.Concat(csRefs).Where(r => !hu.Contains(r.Key)).Select(r => $"{r.File}:{r.Line}: {r.Key}").ToList();
        Assert.True(missing.Count == 0, string.Join(Environment.NewLine, missing));
    }

    [Fact]
    public void Xaml_HasNoHardcodedText()
    {
        var hits = Lines("*.xaml")
            .Where(l => !l.File.StartsWith("Localization"))
            .SelectMany(l => Regex.Matches(l.Text, @"(?<![\w.])(Text|Content|ToolTip|Header|Title)=""([^""]*)""")
                .Select(m => (l.File, l.Line, Value: m.Groups[2].Value)))
            .Where(h => !h.Value.StartsWith('{') && !IsSymbolsOnly(h.Value) && !IsKeyGesture(h.Value) && !Allowed.Contains(h.Value))
            .Select(h => $"{h.File}:{h.Line}: {h.Value}")
            .ToList();
        Assert.True(hits.Count == 0, $"{hits.Count} hardcoded:{Environment.NewLine}" + string.Join(Environment.NewLine, hits));
    }

    [Fact]
    public void CSharp_DialogCallsHaveNoLiteralText()
    {
        var hits = Lines("*.cs")
            .Where(l => Regex.IsMatch(l.Text, @"(?:\b(?:ShowMessage|AskYesNoCancel|OpenFolder)\(|MessageBox\.Show\(this,\s*)\$?@?"""))
            .Select(l => $"{l.File}:{l.Line}: {l.Text.Trim()}")
            .ToList();
        Assert.True(hits.Count == 0, $"{hits.Count} literal:{Environment.NewLine}" + string.Join(Environment.NewLine, hits));
    }

    [Fact]
    public void CSharp_ShowMessageArgumentsHaveNoLiteralText()
    {
        var hits = SourceFiles("*.cs").SelectMany(file =>
        {
            var code = File.ReadAllText(file);
            return Regex.Matches(code, @"\b(?:ShowMessage|AskYesNoCancel)\((?<args>[^;]*)\);")
                .Select(m => Regex.Replace(m.Groups["args"].Value, @"Localize\(""[^""]*"",\s*""[^""]*""\)", ""))
                .SelectMany(args => Regex.Matches(args, @"\$?""(?<text>[^""]*)""").Select(l => l.Groups["text"].Value))
                .Where(text => Regex.IsMatch(text, @"\p{L}{3}") && text != "LabelForge")
                .Select(text => $"{Path.GetRelativePath(App, file)}: {text}");
        }).ToList();
        Assert.True(hits.Count == 0, $"{hits.Count} literal:{Environment.NewLine}" + string.Join(Environment.NewLine, hits));
    }

    private static bool IsSymbolsOnly(string value) => Regex.IsMatch(value, @"^[\p{P}\p{S}\p{N}\s]*$");

    // A key name such as "R" or "Shift+M" reads the same in every language.
    private static bool IsKeyGesture(string value) => Regex.IsMatch(value, @"^\s*((Ctrl|Shift|Alt)\+)*([A-Z0-9]|F\d{1,2})\s*$");
}
