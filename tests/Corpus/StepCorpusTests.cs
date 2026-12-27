using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;
using StepCodeDotNet.Base;
using Xunit;

[Trait("Category", "Full")]
public class StepCorpusTests
{
    private static readonly string Data = Path.Combine(AppContext.BaseDirectory, "data");

    public static IEnumerable<object[]> Models(bool smoke)
    {
        using var manifest = JsonDocument.Parse(File.ReadAllBytes(Path.Combine(Data, "manifest.json")));
        foreach (var row in manifest.RootElement.EnumerateArray())
        {
            if ((row.TryGetProperty("smoke", out var flag) && flag.GetBoolean()) == smoke)
                yield return [row.GetProperty("file").GetString()!, row.GetProperty("sha256").GetString()!,
                    row.GetProperty("entities").GetInt32(), row.GetProperty("complex").GetInt32()];
        }
    }

    [Theory, Trait("Category", "Smoke")]
    [MemberData(nameof(Models), true)]
    public void Smoke(string file, string sha256, int entities, int complex) =>
        Verify(file, sha256, entities, complex);

    [Theory]
    [MemberData(nameof(Models), false)]
    public void RemainingModels(string file, string sha256, int entities, int complex) =>
        Verify(file, sha256, entities, complex);

    private static void Verify(string file, string sha256, int entities, int complex)
    {
        var path = Path.Combine(Data, file);
        var bytes = File.ReadAllBytes(path);
        Assert.Equal(sha256, Convert.ToHexStringLower(SHA256.HashData(bytes)));
        var expected = new List<int>();
        // These pinned exports start each assignment on a separate physical line.
        var text = Encoding.Latin1.GetString(bytes);
        foreach (var match in Regex.EnumerateMatches(text, @"(?m)^[ \t]*#[0-9]+(?=\s*=)"))
        {
            var prefix = text.AsSpan(match.Index, match.Length);
            expected.Add(int.Parse(prefix[(prefix.IndexOf('#') + 1)..]));
        }
        Assert.True(entities > 0);
        Assert.Equal(entities, expected.Count);
        var lines = CapturedModel.Parse(path);
        Assert.Equal(new StepCounts(entities, complex), StepParser.Validate(bytes));
        Assert.Equal(entities, lines.Count);
        for (int i = 0; i < lines.Count; i++)
            Assert.Equal(expected[i], lines[i].LineNumber);
        Assert.Equal(complex, lines.Count(line => line.IsComplex));
    }
}

// Observe Resolve's output before schema-specific object construction.
internal sealed class CapturedModel : IStepObjCreator
{
    private List<LineExpress>? lines;

    public static List<LineExpress> Parse(string path)
    {
        var model = new CapturedModel();
        new StepParser(model).Resolve(path);
        return model.lines ?? throw new InvalidOperationException("Parser did not invoke the creator.");
    }

    public IStepObj[] CreateStepObjs(List<LineExpress> expressions)
    {
        lines = expressions;
        return [];
    }
}
