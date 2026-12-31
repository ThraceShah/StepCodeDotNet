using System.Buffers;
using System.Text.Json;
using Generated.schema;
using StepCodeDotNet.Arena;

foreach (string mode in new[] { "strict", "compatible" })
foreach (string path in args.Skip(1))
{
    string stage = "header", error = "-";
    int count = 0, extensions = 0, shortNames = 0, narrowing = 0, opaque = 0, relaxed = 0, inferred = 0;
    bool compatible = mode == "compatible";
    Queue<string> expanded = new(), added = new(), removed = new();
    int missing = 0, aliases = 0, complex = 0, violations = 0;
    var options = new StepResolveOptions(compatible, n =>
    {
        if (n.Kind == ResolutionKind.ShortName) expanded.Enqueue(n.Detail);
        if (n.Kind == ResolutionKind.InferredSelect) added.Enqueue(n.Detail);
        if (n.Kind == ResolutionKind.MissingElement) missing++;
        if (n.Kind == ResolutionKind.Alias) { aliases++; removed.Enqueue(n.Detail); }
        if (n.Kind == ResolutionKind.Extension) extensions++;
        if (n.Kind == ResolutionKind.ShortName) shortNames++;
        if (n.Kind == ResolutionKind.Narrowing) narrowing++;
        if (n.Kind == ResolutionKind.Unknown) opaque++;
        if (n.Kind == ResolutionKind.RelaxedReference) relaxed++;
        if (n.Kind == ResolutionKind.InferredSelect) inferred++;
    });
    var write = new StepWriteOptions(Compatible: compatible);
    try
    {
        using var arena = new StepArena();
        var original = StepHeader.Read(path);
        if (original.ApplicationProtocol != args[0]) throw new FormatException("AP mismatch");
        stage = "resolve";
        var rows = Part21<Model>.Resolve(arena, path, out var header, options);
        count = rows.Length;
        stage = "combinations";
        foreach (var entity in rows)
        {
            if (!entity.IsComplex) continue;
            complex++;
            if (Part21<Model>.CombinationError(entity) != null) violations++;
        }
        stage = "write";
        var first = new ArrayBufferWriter<byte>();
        Part21<Model>.Write(first, rows, header, write);
        stage = "compare";
        CompareData(File.ReadAllBytes(path), first.WrittenSpan, expanded, added, removed);
        stage = "reread";
        using var second = new StepArena();
        var copy = Part21<Model>.Resolve(second, first.WrittenSpan, out var h, new(compatible));
        if (JsonSerializer.Serialize(original) != JsonSerializer.Serialize(h) || rows.Length != copy.Length)
            throw new InvalidDataException("Header or count changed");
        for (int i = 0; i < rows.Length; i++)
            if (rows[i].LineId != copy[i].LineId || rows[i].Kind != copy[i].Kind ||
                rows[i].ComplexPartCount != copy[i].ComplexPartCount)
                throw new InvalidDataException($"Identity changed at {i}");
        stage = "rewrite";
        var output = new ArrayBufferWriter<byte>();
        Part21<Model>.Write(output, copy, h, write);
        if (!first.WrittenSpan.SequenceEqual(output.WrittenSpan)) throw new InvalidDataException("Unstable encoding");
        stage = "ok";
    }
    catch (Exception e) when (e is FormatException or InvalidOperationException or InvalidDataException or InvalidCastException)
    {
        error = e.Message;
    }
    Console.WriteLine(JsonSerializer.Serialize(new { file = Path.GetFileName(path), count, mode, stage, opaque, extensions, shortNames, relaxed, inferred, narrowing, missing, aliases, complex, violations, error }));
}

// Walk both DATA token streams independently of generated field offsets. The only
// structural edits allowed here are those reported by the resolver on this file.
static void CompareData(ReadOnlySpan<byte> input, ReadOnlySpan<byte> encoded,
    Queue<string> shortNames, Queue<string> inferred, Queue<string> aliases)
{
    using var scratch = new StepArena();
    var a = StepReader.OpenData(scratch, input);
    var b = StepReader.OpenData(scratch, encoded);
    int line = 0;
    while (a.Peek() == '#')
    {
        line = a.Reference();
        Require(line == b.Reference());
        a.Require('='); b.Require('=');
        int depth = 0;
        Stack<(int Depth, bool Added)> wrappers = [];
        while (!a.Take(';'))
        {
            char x = a.Peek(), y = b.Peek();
            if (IsName(x) && !IsName(y))
            {
                Require(aliases.TryDequeue(out var alias) && Same(a.Name(), alias));
                a.Require('(');
                wrappers.Push((depth, false));
                continue;
            }
            if (!IsName(x) && IsName(y))
            {
                Require(inferred.TryDequeue(out var tag) && Same(b.Name(), tag));
                b.Require('(');
                wrappers.Push((depth, true));
                continue;
            }
            if (wrappers.TryPeek(out var top) && top.Depth == depth && (top.Added ? y : x) == ')')
            {
                if (top.Added) b.Require(')'); else a.Require(')');
                wrappers.Pop();
                continue;
            }
            if (IsName(x))
            {
                var original = a.Name();
                var written = b.Name();
                if (!System.Text.Ascii.EqualsIgnoreCase(original, written))
                    Require(shortNames.TryDequeue(out var full) && Same(written, full));
            }
            else if (x is '+' or '-' or >= '0' and <= '9')
            {
                if (a.IsInteger() && b.IsInteger()) Require(a.Integer() == b.Integer());
                else Require(BitConverter.DoubleToInt64Bits(a.Real()) == BitConverter.DoubleToInt64Bits(b.Real()));
            }
            else if (x == '#') Require(a.Reference() == b.Reference());
            else if (x == 39) Require(a.Text().Bytes.SequenceEqual(b.Text().Bytes));
            else if (x == 34) Require(a.Binary().Bytes.SequenceEqual(b.Binary().Bytes));
            else if (x == '.') Require(System.Text.Ascii.EqualsIgnoreCase(a.EnumName(), b.EnumName()));
            else
            {
                Require(x is '(' or ')' or ',' or '$' or '*');
                a.Require(x); b.Require(x);
                if (x == '(') depth++;
                if (x == ')') depth--;
            }
        }
        b.Require(';');
        Require(depth == 0 && wrappers.Count == 0);
    }
    Require(a.Name().SequenceEqual("ENDSEC"u8) && b.Name().SequenceEqual("ENDSEC"u8));
    Require(shortNames.Count + aliases.Count + inferred.Count == 0);

    void Require(bool ok)
    {
        if (!ok) throw new InvalidDataException($"DATA mismatch at #{line}");
    }
    static bool IsName(char c) => char.IsAsciiLetter(c) || c is '!' or '_';
    static bool Same(ReadOnlySpan<byte> token, string name) =>
        System.Text.Ascii.EqualsIgnoreCase(token, System.Text.Encoding.ASCII.GetBytes(name));
}
