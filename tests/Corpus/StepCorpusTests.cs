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
        var doc = StepParser.Parse(path);
        var lines = doc.Instances;
        var output = new System.Buffers.ArrayBufferWriter<byte>();
        StepWriter.Write(output, doc);
        var copy = StepParser.Parse(output.WrittenSpan);
        Assert.Equal(doc.Header.Description, copy.Header.Description);
        Assert.Equal(doc.Header.Author, copy.Header.Author);
        Assert.Equal(doc.Header.Organization, copy.Header.Organization);
        Assert.Equal(doc.Header.Schemas, copy.Header.Schemas);
        Assert.Equal(doc.Header, copy.Header with
        {
            Description = doc.Header.Description, Author = doc.Header.Author,
            Organization = doc.Header.Organization, Schemas = doc.Header.Schemas
        });
        Assert.Equal(lines.Count, copy.Instances.Count);
        for (int i = 0; i < lines.Count; i++)
            if (!Same(lines[i], copy.Instances[i])) Assert.Fail($"{file} differs at #{lines[i].LineNumber}");
        Assert.Equal(new StepCounts(entities, complex), StepParser.Validate(bytes));
        Assert.Equal(entities, lines.Count);
        for (int i = 0; i < lines.Count; i++)
            Assert.Equal(expected[i], lines[i].LineNumber);
        Assert.Equal(complex, lines.Count(line => line.IsComplex));
    }

    private static bool Same(IExpress a, IExpress b) => (a, b) switch
    {
        (LineExpress x, LineExpress y) => x.LineNumber == y.LineNumber && Same(x.Body, y.Body),
        (ComplexExpress x, ComplexExpress y) => SameItems(x.Parts, y.Parts),
        (EntityExpress x, EntityExpress y) => x.EntityName == y.EntityName && SameItems(x.Args, y.Args),
        (ListExpress x, ListExpress y) => SameItems(x.ExpressList, y.ExpressList),
        (RealExpress x, RealExpress y) => BitConverter.DoubleToInt64Bits(x.Value) == BitConverter.DoubleToInt64Bits(y.Value),
        _ => a.Equals(b)
    };

    private static bool SameItems(IReadOnlyList<IExpress> a, IReadOnlyList<IExpress> b)
    {
        if (a.Count != b.Count) return false;
        for (int i = 0; i < a.Count; i++) if (!Same(a[i], b[i])) return false;
        return true;
    }
}
