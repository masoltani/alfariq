using System.Text.RegularExpressions;
using System.Xml.Linq;

namespace AlFariq.Web.Tests;

public class LocalizationTests
{
    private static readonly Regex KeyPattern = new(@"L\[""([A-Za-z0-9_]+)""\s*[\],]", RegexOptions.Compiled);

    [Fact]
    public void Every_key_used_in_razor_files_exists_in_the_resource_file()
    {
        var defined = XDocument
            .Load(Path.Combine(RepoPaths.UiRoot, "Resources", "Strings.resx"))
            .Root!
            .Elements("data")
            .Select(e => (string)e.Attribute("name")!)
            .ToHashSet();

        var used = Directory
            .EnumerateFiles(RepoPaths.UiRoot, "*.razor", SearchOption.AllDirectories)
            .SelectMany(file => KeyPattern.Matches(File.ReadAllText(file)).Select(m => m.Groups[1].Value))
            .ToHashSet();

        Assert.Empty(used.Except(defined));
    }

    private static readonly Regex Placeholder = new(@"\{\d+\}", RegexOptions.Compiled);

    public static TheoryData<string> Languages => new() { "en", "ar" };

    [Theory]
    [MemberData(nameof(Languages))]
    public void Every_French_text_is_translated_with_the_same_parameters(string language)
    {
        var french = Load("Strings.resx");
        var translated = Load($"Strings.{language}.resx");

        Assert.Empty(french.Keys.Except(translated.Keys));
        Assert.Empty(translated.Keys.Except(french.Keys));
        foreach (var (key, text) in french)
        {
            var other = translated[key];
            Assert.False(string.IsNullOrWhiteSpace(other), $"{language} : « {key} » est vide.");
            Assert.True(
                Parameters(text).SequenceEqual(Parameters(other)),
                $"{language} : « {key} » n'a pas les mêmes paramètres que le français.");
        }
    }

    private static string[] Parameters(string text) =>
        Placeholder.Matches(text).Select(match => match.Value).Order(StringComparer.Ordinal).ToArray();

    private static Dictionary<string, string> Load(string fileName) =>
        XDocument
            .Load(Path.Combine(RepoPaths.UiRoot, "Resources", fileName))
            .Root!
            .Elements("data")
            .ToDictionary(e => (string)e.Attribute("name")!, e => (string)e.Element("value")!);
}
