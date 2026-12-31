using System.Buffers;
using System.Text;
using Generated.cad;
using Xunit;

namespace StepCodeDotNet.Arena.Tests;

public unsafe class IndustrialTests
{
    [Fact]
    public void HeaderAndLiterals()
    {
        using var a = new StepArena();
        var input = """
            ISO-10303-21;
            HEADER; FILE_DESCRIPTION(('a','b'),'2;1');
            FILE_NAME('O''Neil\\','now',('A','\S\D'),('org'),'pre','sys','\X2\4E2D\X0\');
            FILE_SCHEMA(('AUTOMOTIVE_DESIGN { 1 2 }'));
            ENDSEC; DATA;
            #1=PAYLOAD("0AB",
            /* ; */ -0.,9223372036854775807);
            #2=PAYLOAD("17",1.2345678901234567E-120,-9223372036854775808);
            ENDSEC; END-ISO-10303-21;
            """;
        var graph = Part21<Model>.Resolve(a, Encoding.UTF8.GetBytes(input), out var h);
        Assert.Equal("AP214", h.ApplicationProtocol);
        Assert.Equal("Ä", h.Authors[1]);
        Assert.Equal("中", h.Authorization);
        h.Name = "D'Artagnan\\🙂";
        var b = new ArrayBufferWriter<byte>();
        Part21<Model>.Write(b, graph, h);
        Assert.Contains(@"\X4\0001F642\X0\", Encoding.ASCII.GetString(b.WrittenSpan));
        a.Reset();
        var copy = Part21<Model>.Resolve(a, b.WrittenSpan, out var second);
        Assert.Equal(h.Name, second.Name);
        Assert.Equal(h.Description, second.Description);
        Assert.Equal(long.MaxValue, copy[0].As<PayloadVisitor>().count);
        Assert.Equal(long.MinValue, copy[1].As<PayloadVisitor>().count);
        Assert.Equal(long.MinValue, BitConverter.DoubleToInt64Bits(copy[0].As<PayloadVisitor>().scale));
        Assert.Equal(1.2345678901234567E-120, copy[1].As<PayloadVisitor>().scale);
        Assert.Equal("0AB", copy[0].As<PayloadVisitor>().data.ToString());
    }

    [Fact]
    public void ReachableCycleWithInverse()
    {
        using var arena = new StepArena();
        var x = arena.Make<NodeVisitor>();
        var y = arena.Make<NodeVisitor>();
        var z = arena.Make<NodeVisitor>();
        x.links = arena.Array<StepEntityRef>(2);
        x.links[0] = x.links[1] = y;
        y.other = x;
        z.other = y;
        StepEntityRef[] graph = [x, y, z];
        Assert.Equal(2, Part21<Model>.Referrers(graph, y).Length);
        Assert.True(Assert.Single(Part21<Model>.Referrers(graph, y, "incoming")).Raw == x.Raw);
        var buffer = new ArrayBufferWriter<byte>();
        Part21<Model>.Write(buffer, [x, x], options: new(Renumber: true, IncludeReferences: true));
        var copy = Part21<Model>.Resolve(arena, buffer.WrittenSpan);
        Assert.Equal(2, copy.Length);
        Assert.Equal(1, copy[1].As<NodeVisitor>().other.LineId);
        Assert.Equal(2, copy[0].As<NodeVisitor>().links[1].LineId);
        Assert.Equal(0, x.Entity.LineId);
    }

    [Fact]
    public void CompatibilityIsExplicitAndOpaqueReferencesAreBound()
    {
        using var a = new StepArena();
        var data = "DATA;#9=EXT('x#9',/* #42 */(#8,#9));#8=SAMPLE((1.E-3));#4=CRTPNT('p',(0.,-0.));ENDSEC;"u8.ToArray();
        Assert.Throws<FormatException>(() => Part21<Model>.Resolve(a, data));
        List<ResolutionNotice> notices = [];
        var graph = Part21<Model>.Resolve(a, data, out _, new(true, notices.Add));
        Assert.True(graph[0].IsOpaque);
        Assert.True(graph[2].Is<Cartesian_pointVisitor>());
        Assert.Equal(0.001, graph[1].As<SampleVisitor>().choices[0].As<Length_measureVisitor>().Value);
        Assert.Contains(notices, x => x.Kind == ResolutionKind.InferredSelect);
        var b = new ArrayBufferWriter<byte>();
        Part21<Model>.Write(b, [graph[0]], options: new(true, true, true));
        Assert.Contains("EXT('x#9',/* #42 */(#2,#1))", Encoding.UTF8.GetString(b.WrittenSpan));
        Assert.Equal(2, Part21<Model>.Resolve(a, b.WrittenSpan, out _, new(true)).Length);
        Assert.Throws<FormatException>(() => Part21<Model>.Resolve(a, "DATA;#1=EXT(#2);ENDSEC;"u8, out _, new(true)));
    }

    [Fact]
    public void NarrowingUsesSingleInheritedSlot()
    {
        using var a = new StepArena();
        Assert.Equal("left", Assert.Single(Model.Redeclarations).Type);
        var graph = Part21<Model>.Resolve(a, "DATA;#1=LEFT_LINK(#2);#2=LEFT(1,'l');ENDSEC;"u8);
        Assert.True(graph[0].As<LinkVisitor>().target.Is<LeftVisitor>());
        var derived = graph[0].As<Left_linkVisitor>();
        derived.target = a.Make<RightVisitor>(3);
        Assert.Throws<InvalidOperationException>(() => Part21<Model>.Write(new ArrayBufferWriter<byte>(), [derived, derived.target]));
        Assert.Throws<FormatException>(() => Part21<Model>.Resolve(a,
            "DATA;#1=(LEFT_LINK() LINK(#2));#2=RIGHT(1,2);ENDSEC;"u8));
    }

    [Fact]
    public void ComplexCombinations()
    {
        using var a = new StepArena();
        var graph = Part21<Model>.Resolve(a, """
            DATA;#1=(COLOURED() ROUND_SHAPE() SHAPE());
            #2=(ROUND_SHAPE() SHAPE() SQUARE_SHAPE());
            #3=(COLOURED() SHAPE());ENDSEC;
            """u8);
        Assert.Null(Part21<Model>.CombinationError(graph[0]));
        Assert.NotNull(Part21<Model>.CombinationError(graph[1]));
        Assert.NotNull(Part21<Model>.CombinationError(graph[2]));
        Assert.Throws<FormatException>(() => Part21<Model>.Resolve(a,
            "DATA;#1=SHAPE();ENDSEC;"u8, out _, new(ValidateCombinations: true)));
    }

    private sealed class ForwardOnly(byte[] data) : MemoryStream(data)
    {
        public override bool CanSeek => false;
        public override long Seek(long offset, SeekOrigin loc) => throw new NotSupportedException();
    }

    [Fact]
    public void StreamAndMultipleDataSections()
    {
        using var a = new StepArena();
        using var input = new ForwardOnly("DATA('one',('CAD'));#9=NODE((#2),$);ENDSEC;DATA;#2=NODE((),#9);ENDSEC;"u8.ToArray());
        var graph = Part21<Model>.Resolve(a, input, out _);
        Assert.True(input.CanRead);
        Assert.True(graph[0].As<NodeVisitor>().links[0].Raw == graph[1].Raw);
        Assert.Throws<FormatException>(() => Part21<Model>.Resolve(a, "DATA;ENDSEC;garbage"u8));
    }

    [Fact]
    public void WindowedMappingAcrossRecordBoundaries()
    {
        // Explicit large run uses sparse holes inside comments, not a CAD workload.
        long padding = Environment.GetEnvironmentVariable("ARENA_LARGE_TEST") == "1" ? 450L << 20 : 65536;
        string path = Path.Combine(Environment.CurrentDirectory, Path.GetRandomFileName());
        try
        {
            using (var output = new FileStream(path, FileMode.CreateNew, FileAccess.Write))
            {
                output.Write("DATA;"u8);
                for (int i = 1; i <= 5; i++)
                {
                    output.Write("/*"u8);
                    output.Seek(padding, SeekOrigin.Current);
                    output.Write(Encoding.ASCII.GetBytes($"*/#{i}=NODE((#{i%5+1}),$);"));
                }
                output.Write("ENDSEC;"u8);
            }
            using var arena = new StepArena();
            var graph = Part21<Model>.Resolve(arena, path);
            Assert.Equal(5, graph.Length);
            Assert.True(graph[4].As<NodeVisitor>().links[0].Raw == graph[0].Raw);
            arena.Reset();
            Assert.Equal(0, arena.UsedBytes);
        }
        finally { File.Delete(path); }
    }

    [Fact]
    public void RejectInvalidBinaryAndEscapes()
    {
        using var a = new StepArena();
        Assert.Throws<FormatException>(() => Part21<Model>.Resolve(a, "DATA;#1=PAYLOAD(\"3F\",0.,1);ENDSEC;"u8));
        Assert.Throws<FormatException>(() => Part21<Model>.Resolve(a, @"DATA;#1=LEFT(1,'\X4\00110000\X0\');ENDSEC;"u8));
        var graph = Part21<Model>.Resolve(a, @"DATA;#1=LEFT(1,'\S\'');ENDSEC;"u8);
        Assert.Equal("§", graph[0].As<LeftVisitor>().text.ToString());
    }
}
