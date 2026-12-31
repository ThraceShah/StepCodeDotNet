using System.Buffers;
using System.Diagnostics;
using System.Reflection;
using System.Text.Json;
using StepCodeDotNet.Base;

var assembly = Assembly.LoadFrom(Path.GetFullPath(args[0]));
var creator = assembly.GetTypes().Single(t => t.Name == "StepObjCreator");
var run = typeof(Verification).GetMethod(nameof(Verification.Run)).MakeGenericMethod(creator)
    .CreateDelegate<Action<string>>();
foreach (string file in args.Skip(1)) run(file);

static class Verification
{
    public static void Run<T>(string file) where T : struct, IStepSchema
    {
        var input = File.ReadAllBytes(file);
        var original = StepParser.Parse(input);
        var result = RoundTrip<T>(input, original);
        var probes = new Dictionary<string, string>();
        if (result.stage != "ok")
        {
            // A failure elsewhere may have stopped binding before these records.
            foreach (var group in original.Instances.Where(x => x.IsComplex).GroupBy(Key))
            {
                var subset = Closure(original, group);
                var buffer = new ArrayBufferWriter<byte>();
                StepWriter.Write(buffer, subset);
                var probe = RoundTrip<T>(buffer.WrittenSpan, subset);
                probes.Add(group.Key, probe.stage == "ok" ? "ok" : $"{probe.stage}: {probe.error}");
            }
        }
        Console.WriteLine(JsonSerializer.Serialize(new { file = Path.GetFileName(file), result, probes }));
    }

    private static string Key(LineExpress line) => string.Join("+", ((ComplexExpress)line.Body).Parts
        .Select(x => x.EntityName.ToUpperInvariant()).Order(StringComparer.Ordinal));

    private static StepDocument Closure(StepDocument source, IEnumerable<LineExpress> roots)
    {
        var queue = new Queue<LineExpress>(roots);
        var seen = new HashSet<int>();
        while (queue.TryDequeue(out var line))
            if (seen.Add(line.LineNumber)) Visit(line.Body);
        return new StepDocument(source.Instances.Where(x => seen.Contains(x.LineNumber)), source.Header);

        void Visit(IExpress value)
        {
            switch (value)
            {
                case RefExpress r: queue.Enqueue(source[r.RefLineNumber]); break;
                case ComplexExpress c: foreach (var part in c.Parts) Visit(part); break;
                case EntityExpress e: foreach (var arg in e.Args) Visit(arg); break;
                case ListExpress l: foreach (var item in l.ExpressList) Visit(item); break;
            }
        }
    }

    private record Result(string stage, string error, double resolve, double write, double reread, double rewrite);

    private static Result RoundTrip<T>(ReadOnlySpan<byte> input, StepDocument original) where T : struct, IStepSchema
    {
        string stage = "resolve", error = null;
        double resolve = 0, write = 0, reread = 0, rewrite = 0;
        var timer = Stopwatch.StartNew();
        try
        {
            var graph = StepMaterializer<T>.Resolve(input);
            resolve = timer.Elapsed.TotalMilliseconds;
            stage = "write";
            var output = new ArrayBufferWriter<byte>(input.Length);
            timer.Restart();
            StepWriter.Write(output, graph, original.Header);
            write = timer.Elapsed.TotalMilliseconds;
            stage = "reread";
            timer.Restart();
            var copy = StepMaterializer<T>.Resolve(output.WrittenSpan);
            reread = timer.Elapsed.TotalMilliseconds;
            stage = "rewrite";
            var next = new ArrayBufferWriter<byte>(output.WrittenCount);
            timer.Restart();
            StepWriter.Write(next, copy, original.Header);
            rewrite = timer.Elapsed.TotalMilliseconds;
            stage = "compare";
            if (!output.WrittenSpan.SequenceEqual(next.WrittenSpan)) throw new InvalidDataException("unstable output");
            var document = StepParser.Parse(output.WrittenSpan);
            var header = original.Header;
            var written = document.Header;
            if (!header.Schemas.SequenceEqual(written.Schemas) || !header.Author.SequenceEqual(written.Author) ||
                !header.Description.SequenceEqual(written.Description) ||
                !header.Organization.SequenceEqual(written.Organization) ||
                header != written with { Schemas = header.Schemas, Author = header.Author,
                    Description = header.Description, Organization = header.Organization })
                throw new InvalidDataException("different header");
            if (original.Instances.Count != graph.Length || graph.Length != copy.Length ||
                copy.Length != document.Instances.Count) throw new InvalidDataException("instance count");
            for (int i = 0; i < graph.Length; i++)
            {
                var line = original.Instances[i];
                if (graph[i].line_id != line.LineNumber || copy[i].line_id != line.LineNumber ||
                    graph[i].GetType() != copy[i].GetType() || !Same(line, document.Instances[i]))
                    throw new InvalidDataException($"different instance #{line.LineNumber}");
                if (graph[i] is StepComplex complex)
                {
                    var other = (StepComplex)copy[i];
                    if (complex.Parts.Length != other.Parts.Length) throw new InvalidDataException("part count");
                    for (int j = 0; j < complex.Parts.Length; j++)
                        if (!ReferenceEquals(complex.Parts[j].Owner, complex) ||
                            !ReferenceEquals(other.Parts[j].Owner, other) ||
                            complex.Parts[j].GetType() != other.Parts[j].GetType())
                            throw new InvalidDataException($"part identity #{line.LineNumber}");
                }
            }
            stage = "ok";
        }
        catch (Exception ex) when (ex is FormatException or InvalidDataException)
        {
            error = ex.Message;
        }
        return new(stage, error, resolve, write, reread, rewrite);
    }

    private static bool Same(IExpress a, IExpress b) => (a, b) switch
    {
        (LineExpress x, LineExpress y) => x.LineNumber == y.LineNumber && Same(x.Body, y.Body),
        (ComplexExpress x, ComplexExpress y) => Items(x.Parts, y.Parts),
        (EntityExpress x, EntityExpress y) => x.EntityName.Equals(y.EntityName, StringComparison.OrdinalIgnoreCase)
            && Items(x.Args, y.Args),
        (ListExpress x, ListExpress y) => Items(x.ExpressList, y.ExpressList),
        (RealExpress x, RealExpress y) => BitConverter.DoubleToInt64Bits(x.Value) == BitConverter.DoubleToInt64Bits(y.Value),
        (IntegerExpress x, RealExpress y) => x.Value == y.Value,
        _ => a.Equals(b)
    };

    private static bool Items(IReadOnlyList<IExpress> a, IReadOnlyList<IExpress> b)
    {
        if (a.Count != b.Count) return false;
        for (int i = 0; i < a.Count; i++) if (!Same(a[i], b[i])) return false;
        return true;
    }
}
