using System.Diagnostics;
using System.Text.Json;
using System.Globalization;
using StepCodeDotNet.Base;
using StepCodeDotNet.Gen.perf;

CultureInfo.CurrentCulture = CultureInfo.InvariantCulture;
using var manifest = JsonDocument.Parse(File.ReadAllBytes(Path.Combine(args[0], "manifest.json")));
var files = manifest.RootElement.EnumerateArray().Select(row => (
    path: Path.Combine(args[0], row.GetProperty("file").GetString()),
    count: row.GetProperty("entities").GetInt32(),
    complex: row.GetProperty("complex").GetInt32())).ToArray();
Console.WriteLine("case,run,ms,MB/s,entities/s,bytes,G0,G1,G2,checksum,totalBytes");
foreach (var prefix in new[] { "", "adafruit_6536_", "nist_ftc_08_asme1_ap242-e2.stp" })
{
    var group = files.Where(f => Path.GetFileName(f.path).StartsWith(prefix)).ToArray();
    if (group.Length != (prefix == "" ? 46 : 1)) throw new Exception(prefix);
    Measure(prefix == "" ? "corpus" : prefix, group.Sum(f => new FileInfo(f.path).Length), group.Sum(f => f.count), () =>
    {
        long sum = 0;
        foreach (var f in group)
        {
            var rows = StepParser.Parse(f.path).Instances;
            if (rows.Count != f.count || rows.Count(r => r.IsComplex) != f.complex) throw new Exception(f.path);
            sum += rows.Count;
        }
        return sum;
    });
    Measure("validate-" + (prefix == "" ? "corpus" : prefix),
        group.Sum(f => new FileInfo(f.path).Length), group.Sum(f => f.count), () =>
    {
        long sum = 0;
        foreach (var f in group)
        {
            var stats = StepParser.Validate(f.path);
            if (stats != new StepCounts(f.count, f.complex)) throw new Exception(f.path);
            sum += stats.Instances;
        }
        return sum;
    });
}

const int pairs = 32768;
const string path = "graph.step";
using (var writer = File.CreateText(path))
{
    writer.WriteLine("DATA;");
    for (int i = 0; i < pairs; i++)
    {
        int id = 2*i+1, next = (id+1) % (2*pairs) + 1;
        writer.WriteLine($"#{id}=FEATURE_{i%256}({i},#{id+1},.RED.,((1.,2.,3.),(4.,5.,6.)),DISTANCE(7.5),8.);");
        writer.WriteLine($"#{id+1}=(ITEM({i}) SHAPE(#{next},.GREEN.) MESH(((9.,10.)),#{id}) TAG(#{next}));");
    }
    writer.WriteLine("ENDSEC;");
}
long Walk(IStepObj[] graph)
{
    if (graph.Length != pairs*2) throw new Exception();
    long sum = 0;
    for (int i = 0; i < graph.Length; i+=2)
    {
        var a = (IMesh)graph[i];
        var c = (StepComplex)graph[i+1];
        var m = c.GetPart<IMesh>();
        if (!c.HasPart<IShape>() || !c.TryGetPart<ITag>(out var tag) ||
            !ReferenceEquals(m.link.Reference,a) || !ReferenceEquals(tag.target.Reference,graph[(i+2)%graph.Length]) ||
            !ReferenceEquals(a.next,c.GetPart<IItem>()) || m.shade != colour.green) throw new Exception();
        sum += m.number.Value + m.next.number.Value + (long)(a.points[1][2].Value + m.points[0][1].Value + a.link.As_distance.Value);
    }
    if (sum != (long)pairs*(pairs-1+23)) throw new Exception();
    return sum;
}
long bytes = new FileInfo(path).Length;
Measure("graph", bytes, pairs*2, () => Walk(StepMaterializer<StepObjCreator>.Resolve(path)));
var graph = StepMaterializer<StepObjCreator>.Resolve(path);
Measure("walk", bytes, graph.Length, () => Walk(graph));

// Reuse output storage, count actual encoded bytes. Input preparation and
// reparsing are outside the write-only timings.
var output = new System.Buffers.ArrayBufferWriter<byte>();
var header = new StepHeader { Schemas = ["PERF"] };
long WriteGraph()
{
    output.ResetWrittenCount();
    StepObjCreator.Write(output, graph, header);
    return output.WrittenCount;
}
long encoded = WriteGraph();
Walk(StepMaterializer<StepObjCreator>.Resolve(output.WrittenSpan));
Measure("write-graph", encoded, graph.Length, () =>
    WriteGraph() == encoded ? encoded : throw new Exception("Changed graph size"));

var documents = files.Select(f => StepParser.Parse(f.path)).ToArray();
long WriteCorpus(bool validate)
{
    long size = 0;
    for (int i = 0; i < documents.Length; i++)
    {
        output.ResetWrittenCount();
        StepWriter.Write(output, documents[i]);
        size += output.WrittenCount;
        if (validate && StepParser.Validate(output.WrittenSpan) != new StepCounts(files[i].count, files[i].complex))
            throw new Exception(files[i].path);
    }
    return size;
}
long corpusBytes = WriteCorpus(true);
Measure("write-corpus", corpusBytes, files.Sum(f => f.count), () =>
    WriteCorpus(false) == corpusBytes ? corpusBytes : throw new Exception("Changed corpus size"));

static void Measure(string name, long bytes, int count, Func<long> run)
{
    run();
    run();
    GC.Collect(2, GCCollectionMode.Forced, true);
    for (int i = 1; i <= 5; i++)
    {
        int a = GC.CollectionCount(0), b = GC.CollectionCount(1), c = GC.CollectionCount(2);
        long processBefore = GC.GetTotalAllocatedBytes(precise: true);
        long before = GC.GetAllocatedBytesForCurrentThread();
        long start = Stopwatch.GetTimestamp();
        long checksum = run();
        double ms = Stopwatch.GetElapsedTime(start).TotalMilliseconds;
        long alloc = GC.GetAllocatedBytesForCurrentThread() - before;
        long total = GC.GetTotalAllocatedBytes(precise: true) - processBefore;
        Console.WriteLine($"{name},{i},{ms:F3},{bytes/ms/1000:F2},{count*1000/ms:F0},{alloc},{GC.CollectionCount(0)-a},{GC.CollectionCount(1)-b},{GC.CollectionCount(2)-c},{checksum},{total}");
    }
}
