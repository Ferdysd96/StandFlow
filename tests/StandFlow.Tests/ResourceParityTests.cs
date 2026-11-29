using System.Text.RegularExpressions;
using System.Xml.Linq;

namespace StandFlow.Tests;

/// <summary>Cada idioma debe tener exactamente las mismas claves y los mismos placeholders {n} que el recurso neutro.</summary>
public class ResourceParityTests
{
    private static readonly (string Dir, string Name)[] ResourceSets =
    [
        ("src/StandFlow.Desktop/Resources", "Strings"),
        ("src/StandFlow.Application/Resources", "Messages"),
    ];

    [Theory]
    [InlineData("es")]
    [InlineData("de")]
    [InlineData("fr")]
    [InlineData("pt-BR")]
    public void Same_keys_and_placeholders_as_neutral(string language)
    {
        var root = RepoRoot();
        var problems = new List<string>();

        foreach (var (dir, name) in ResourceSets)
        {
            var neutral = Read(Path.Combine(root, dir, $"{name}.resx"));
            var localized = Read(Path.Combine(root, dir, $"{name}.{language}.resx"));

            foreach (var key in neutral.Keys.Except(localized.Keys))
                problems.Add($"{name}.{language}: falta la clave '{key}'.");
            foreach (var key in localized.Keys.Except(neutral.Keys))
                problems.Add($"{name}.{language}: sobra la clave '{key}'.");

            foreach (var (key, value) in neutral)
            {
                if (!localized.TryGetValue(key, out var translated)) continue;
                if (translated.Trim().Length == 0 && value.Trim().Length > 0)
                    problems.Add($"{name}.{language}: '{key}' está vacía.");
                if (!Placeholders(value).SequenceEqual(Placeholders(translated)))
                    problems.Add($"{name}.{language}: '{key}' tiene placeholders distintos ({string.Join(",", Placeholders(value))} frente a {string.Join(",", Placeholders(translated))}).");
            }

            // El CSV parte la cabecera por '|': cada idioma debe tener el mismo número de columnas que el neutro.
            if (name == "Messages"
                && neutral.TryGetValue("CsvColumns", out var neutralColumns)
                && localized.TryGetValue("CsvColumns", out var localizedColumns)
                && Separators(neutralColumns) != Separators(localizedColumns))
            {
                problems.Add($"{name}.{language}: 'CsvColumns' tiene {Separators(localizedColumns)} separadores '|' y el neutro {Separators(neutralColumns)}.");
            }
        }

        Assert.Empty(problems);
    }

    private static int Separators(string value) => value.Count(c => c == '|');

    private static Dictionary<string, string> Read(string path) =>
        XDocument.Load(path).Root!.Elements("data").ToDictionary(
            e => (string)e.Attribute("name")!,
            e => (string?)e.Element("value") ?? "");

    private static int[] Placeholders(string value) =>
        Regex.Matches(value, @"\{(\d+)(?::[^}]*)?\}")
            .Select(m => int.Parse(m.Groups[1].Value))
            .Distinct()
            .Order()
            .ToArray();

    private static string RepoRoot()
    {
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (dir is not null && !File.Exists(Path.Combine(dir.FullName, "StandFlow.slnx")))
            dir = dir.Parent;
        return dir?.FullName ?? throw new InvalidOperationException("No se encontró StandFlow.slnx.");
    }
}
