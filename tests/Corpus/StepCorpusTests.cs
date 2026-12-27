using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;
using StepCodeDotNet.Base;
using Xunit;

public class StepCorpusTests
{
    private static readonly string Data = Path.Combine(AppContext.BaseDirectory, "data");

    public static IEnumerable<object[]> Models()
    {
        using var manifest = JsonDocument.Parse(File.ReadAllBytes(Path.Combine(Data, "manifest.json")));
        foreach (var row in manifest.RootElement.EnumerateArray())
            yield return [row.GetProperty("file").GetString()!, row.GetProperty("sha256").GetString()!];
    }

    [Theory]
    [MemberData(nameof(Models))]
    public void ResolveCountsEveryAssignment(string file, string sha256)
    {
        var path = Path.Combine(Data, file);
        var bytes = File.ReadAllBytes(path);
        Assert.Equal(sha256, Convert.ToHexStringLower(SHA256.HashData(bytes)));
        var expected = Regex.Count(Encoding.Latin1.GetString(bytes), @"#[0-9]+\s*=");
        Assert.True(expected > 0);

        var creator = new CountingCreator();
        new StepParser(creator).Resolve(path);
        Assert.Equal(expected, creator.Count);
    }

    // Count the parser's actual output before schema-specific object construction.
    private sealed class CountingCreator : IStepObjCreator
    {
        public int Count { get; private set; } = -1;

        public IStepObj[] CreateStepObjs(List<LineExpress> lineExpresses)
        {
            Count = lineExpresses.Count;
            return [];
        }
    }
}
