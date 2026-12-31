using System.Buffers;
using System.Diagnostics;
using System.Globalization;
using Generated.perf;
using StepCodeDotNet.Arena;
using StepCodeDotNet.Base;
using StepCodeDotNet.Gen.perf;

CultureInfo.CurrentCulture = CultureInfo.InvariantCulture;
if (args.Length != 1 || args[0] is not ("managed" or "arena") ||
    Environment.GetEnvironmentVariable("DOTNET_TieredCompilation") != "0")
    throw new ArgumentException("Set DOTNET_TieredCompilation=0 and specify managed or arena");
string route = args[0];
Console.WriteLine("route,case,run,ms,MB/s,entities/s,bytes,G0,G1,G2,checksum,totalBytes");
using var temp = new TempDirectory();
const int pairs = 32768;
string path = Path.Combine(temp.Dir.FullName, "graph.step");
using (var writer = File.CreateText(path))
{
    writer.WriteLine("DATA;");
    for (int i = 0; i < pairs; i++)
    {
        int id = 2 * i + 1, next = (id + 1) % (2 * pairs) + 1;
        writer.WriteLine($"#{id}=FEATURE_{i % 256}({i},#{id + 1},.RED.,((1.,2.,3.),(4.,5.,6.)),DISTANCE(7.5),8.);");
        writer.WriteLine($"#{id + 1}=(ITEM({i}) SHAPE(#{next},.GREEN.) MESH(((9.,10.)),#{id}) TAG(#{next}));");
    }
    writer.WriteLine("ENDSEC;");
}
long bytes = new FileInfo(path).Length;
long ManagedWalk(IStepObj[] graph)
{
    if (graph.Length != pairs * 2) throw new Exception();
    long sum = 0;
    for (int i = 0; i < graph.Length; i += 2)
    {
        var a = (IMesh)graph[i];
        var c = (StepComplex)graph[i + 1];
        var m = c.GetPart<IMesh>();
        if (!c.HasPart<IShape>() || !c.TryGetPart<ITag>(out var tag) ||
            !ReferenceEquals(m.link.Reference, a) || !ReferenceEquals(tag.target.Reference, graph[(i + 2) % graph.Length]) ||
            !ReferenceEquals(a.next, c.GetPart<IItem>()) || m.shade != colour.green) throw new Exception();
        sum += m.number.Value + m.next.number.Value + (long)(a.points[1][2].Value + m.points[0][1].Value + a.link.As_distance.Value);
    }
    if (sum != (long)pairs * (pairs - 1 + 23)) throw new Exception();
    return sum;
}
if (route == "managed")
{
    Measure("graph", bytes, pairs * 2, () => ManagedWalk(StepMaterializer<StepObjCreator>.Resolve(path)));
    var graph = StepMaterializer<StepObjCreator>.Resolve(path);
    Snapshot(null);
    Measure("walk", bytes, graph.Length, () => ManagedWalk(graph));

    // Reuse output storage, count actual encoded bytes. Input preparation and
    // reparsing are outside the write-only timings.
    var output = new System.Buffers.ArrayBufferWriter<byte>();
    var header = new StepCodeDotNet.Base.StepHeader { Schemas = ["PERF"] };
    long WriteGraph()
    {
        output.ResetWrittenCount();
        StepObjCreator.Write(output, graph, header);
        return output.WrittenCount;
    }
    long encoded = WriteGraph();
    ManagedWalk(StepMaterializer<StepObjCreator>.Resolve(output.WrittenSpan));
    Measure("write-graph", encoded, graph.Length, () =>
        WriteGraph() == encoded ? encoded : throw new Exception("Changed graph size"));

    using var check = new StepArena();
    ArenaWalk(Part21<Model>.Resolve(check, output.WrittenSpan));
}
else
{
    Measure("graph", bytes, pairs * 2, () =>
    {
        using var owner = new StepArena();
        return ArenaWalk(Part21<Model>.Resolve(owner, path));
    });
    using var arena = new StepArena();
    var graph = Part21<Model>.Resolve(arena, path);
    Snapshot(arena);
    Measure("walk", bytes, graph.Length, () => ArenaWalk(graph));
    var output = new ArrayBufferWriter<byte>();
    long WriteGraph()
    {
        output.ResetWrittenCount();
        Part21<Model>.Write(output, graph);
        return output.WrittenCount;
    }
    long encoded = WriteGraph();
    using (var check = new StepArena())
        ArenaWalk(Part21<Model>.Resolve(check, output.WrittenSpan));
    Measure("write-graph", encoded, graph.Length, () =>
        WriteGraph() == encoded ? encoded : throw new Exception("Changed graph size"));
    var managed = StepMaterializer<StepObjCreator>.Resolve(output.WrittenSpan);
    ManagedWalk(managed);
    var reencoded = new ArrayBufferWriter<byte>();
    StepObjCreator.Write(reencoded, managed, new StepCodeDotNet.Base.StepHeader { Schemas = ["PERF"] });
    if (!DataSection(output.WrittenSpan).SequenceEqual(DataSection(reencoded.WrittenSpan)))
        throw new Exception("Managed re-encoding changed Arena DATA");
}

static ReadOnlySpan<byte> DataSection(ReadOnlySpan<byte> document)
{
    int start = document.IndexOf("DATA;"u8);
    if (start < 0) throw new FormatException();
    return document[start..];
}

unsafe long ArenaWalk(StepEntityRef[] graph)
{
    if (graph.Length != pairs * 2) throw new Exception();
    long sum = 0;
    for (int i = 0; i < graph.Length; i += 2)
    {
        var a = graph[i].As<MeshVisitor>();
        var c = graph[i + 1];
        var m = c.As<MeshVisitor>();
        if (c.ComplexPartCount != 4 || !c.Is<ShapeVisitor>() || !c.TryAs<TagVisitor>(out var tag) ||
            m.link.Raw != a.Raw || tag.target.Raw != graph[(i + 2) % graph.Length].Raw ||
            a.next.Raw != c.As<ItemVisitor>().Raw || m.shade != Colour.green) throw new Exception();
        sum += m.number + m.next.As<ItemVisitor>().number +
            (long)(a.points[1][2] + m.points[0][1] + a.link.As<DistanceVisitor>().Value);
    }
    if (sum != (long)pairs * (pairs - 1 + 23)) throw new Exception();
    return sum;
}

void Snapshot(StepArena owner)
{
    long heap = GC.GetTotalMemory(true);
    using var p = Process.GetCurrentProcess();
    Console.Error.WriteLine($"{route},{bytes},{heap},{owner?.UsedBytes ?? 0},{owner?.AllocatedBytes ?? 0},{p.WorkingSet64},{p.PrivateMemorySize64}");
}

void Measure(string name, long bytes, int count, Func<long> run)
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
        Console.WriteLine($"{route},{name},{i},{ms:F3},{bytes / ms / 1000:F2},{count * 1000 / ms:F0},{alloc},{GC.CollectionCount(0) - a},{GC.CollectionCount(1) - b},{GC.CollectionCount(2) - c},{checksum},{total}");
    }
}

sealed class TempDirectory : IDisposable
{
    public DirectoryInfo Dir { get; } = Directory.CreateTempSubdirectory("arena-bench-");
    public void Dispose() => Dir.Delete(true);
}
