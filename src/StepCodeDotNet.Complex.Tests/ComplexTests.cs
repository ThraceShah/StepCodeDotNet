using StepCodeDotNet.Base;
using Xunit;

namespace StepCodeDotNet.Complex.Tests;

public sealed class ComplexTests : IDisposable
{
    private readonly string path = Path.GetTempFileName();
    public void Dispose() => File.Delete(path);

    private string Write(string records)
    {
        File.WriteAllText(path, $"ISO-10303-21;\nHEADER;FILE_DESCRIPTION(('a;DATA;'),'2;1');ENDSEC;\n DATA;\n{records}\n ENDSEC;END-ISO-10303-21;");
        return path;
    }

    [Fact]
    public void MixedRecordsPreserveOrderAndResolveBothWays()
    {
        const string source = """
            #2=(A() /* ; ' */ B(1,2)
                C('x',#3));
            """;
        var doc = StepParser.Parse(Write("#1=P(#2);" + source + "#3=Q(#2);"));
        Assert.Equal(new[] { 1, 2, 3 }, doc.Instances.Select(x => x.LineNumber));
        Assert.False(doc[1].IsComplex);
        Assert.True(doc[2].IsComplex);
        var complex = Assert.IsType<ComplexExpress>(doc[2].Body);
        Assert.Equal(source, complex.SourceText);
        Assert.Equal(new[] { "A", "B", "C" }, complex.Parts.Select(x => x.EntityName));
        Assert.Empty(complex.Parts[0].Args);
        Assert.True(complex.TryGetPart("b", out var b));
        Assert.Equal(new IExpress[] { new IntegerExpress(1), new IntegerExpress(2) }, b.Args);
        Assert.False(complex.TryGetPart("D", out _));
        var c = complex.Parts[2];
        Assert.Equal(new StringExpress("x"), c.Args[0]);
        Assert.True(doc.TryResolve(Assert.IsType<RefExpress>(c.Args[1]), out var target));
        Assert.Same(doc[3], target);
        var back = Assert.IsType<EntityExpress>(target.Body).Args[0];
        Assert.True(doc.TryResolve(Assert.IsType<RefExpress>(back), out var owner));
        Assert.Same(doc[2], owner);
    }

    [Fact]
    public void NestedParametersRetainKindsAndOriginalSpelling()
    {
        const string source = """
            #7=(A(((),(LENGTH_MEASURE(+1.000E-02),#99)),*, $, .U.,.F.,'a;''b',"23B","0")
                LONG_NA
            ME(WRAP((1,-2))));
            """;
        var doc = StepParser.Parse(Write(source));
        var body = Assert.IsType<ComplexExpress>(doc[7].Body);
        Assert.Equal(source, body.SourceText);
        var args = body.Parts[0].Args;
        var lists = Assert.IsType<ListExpress>(args[0]).ExpressList;
        Assert.Empty(Assert.IsType<ListExpress>(lists[0]).ExpressList);
        var values = Assert.IsType<ListExpress>(lists[1]).ExpressList;
        var typed = Assert.IsType<EntityExpress>(values[0]);
        Assert.Equal("LENGTH_MEASURE", typed.EntityName);
        Assert.Equal(new RealExpress(0.01), Assert.Single(typed.Args));
        Assert.False(doc.TryResolve(Assert.IsType<RefExpress>(values[1]), out _));
        Assert.Equal(new IExpress[] { new AsteriskExpress(), new DollarExpress(), new EnumExpress("U"),
            new BooleanExpress(false), new StringExpress("a;'b"), new BinaryExpress("23B"),
            new BinaryExpress("0") }, args.Skip(1));
        Assert.True(body.TryGetPart("LONG_NAME", out var part));
        var wrap = Assert.IsType<EntityExpress>(Assert.Single(part.Args));
        Assert.Equal(new IntegerExpress(-2), Assert.IsType<ListExpress>(wrap.Args[0]).ExpressList[1]);
    }

    [Fact]
    public void SolidWorks2022Ap203ContextResolvesToMillimetres()
    {
        var doc = StepParser.Parse(Path.Combine(AppContext.BaseDirectory, "cube.STEP"));
        Assert.Equal(237, doc.Instances.Count);
        Assert.Equal(4, doc.Instances.Count(x => x.IsComplex));
        var context = Assert.IsType<ComplexExpress>(doc[134].Body);
        Assert.True(context.TryGetPart("GLOBAL_UNIT_ASSIGNED_CONTEXT", out var units));
        var refs = Assert.IsType<ListExpress>(Assert.Single(units.Args)).ExpressList;
        Assert.True(doc.TryResolve(Assert.IsType<RefExpress>(refs[0]), out var length));
        Assert.Same(doc[148], length);
        var unit = Assert.IsType<ComplexExpress>(length.Body);
        Assert.Equal("#148 =( LENGTH_UNIT ( ) NAMED_UNIT ( * ) SI_UNIT ( .MILLI., .METRE. ) );", unit.SourceText);
        Assert.Empty(unit.Parts[0].Args);
        Assert.IsType<AsteriskExpress>(Assert.Single(unit.Parts[1].Args));
        Assert.True(unit.TryGetPart("SI_UNIT", out var si));
        Assert.Equal(new IExpress[] { new EnumExpress("MILLI"), new EnumExpress("METRE") }, si.Args);
    }

    private sealed class ComplexObject : StepComplex;
    [Fact]
    public void DecodesStringDirectivesWithoutChangingSource()
    {
        const string record = """#8=(A('a''b\\\X\0A\X2\03C04E2D\X0\\X4\0001F600\X0\','\PE\\S\*','\S\D'));""";
        var body = Assert.IsType<ComplexExpress>(StepParser.Parse(Write(record))[8].Body);
        Assert.Equal(record, body.SourceText);
        Assert.Equal(["a'b\\\nπ中😀", "Њ", "Ä"], body.Parts[0].Args.Cast<StringExpress>().Select(x => x.Value));
    }

    [Theory]
    [InlineData(@"#8=(A('\X2\123\X0\'));")]
    [InlineData(@"#8=(A('\X4\00110000\X0\'));")]
    [InlineData(@"#8=(A('\X2\0041'));")]
    [InlineData(@"#8=(A('\X\G0'));")]
    [InlineData(@"#8=(A() A());")]
    public void ReportsInvalidRecordId(string record) =>
        Assert.Contains("#8", Assert.Throws<FormatException>(() => StepParser.Parse(Write(record))).Message);


    private sealed class Creator : IStepObjCreator
    {
        public IStepObj[] CreateStepObjs(List<LineExpress> lines)
        {
            var map = lines.ToDictionary(x => x.LineNumber, x => (IStepObj)new ComplexObject { line_id = x.LineNumber });
            foreach (var line in lines) map[line.LineNumber].Init(line.Body, map);
            return map.Values.ToArray();
        }
    }

    [Fact]
    public void CreatedObjectsResolveForwardReferencesWithoutCopyingParts()
    {
        var objects = new StepParser(new Creator()).Resolve(Write("#4=(A(#5) B()); #5=(C() D());"));
        var first = Assert.IsType<ComplexObject>(objects[0]);
        Assert.Same(first.Expression.Parts, first.Parts);
        Assert.True(first.TryGetPart("A", out var a));
        Assert.True(first.TryResolve(Assert.IsType<RefExpress>(Assert.Single(a.Args)), out var other));
        Assert.Same(objects[1], other);
    }

    [Theory]
    [InlineData("#1=();")]
    [InlineData("#1=(A();")]
    [InlineData("#1=(A(1);")]
    [InlineData("#1=(A((1));")]
    [InlineData("#1=(A()));")]
    [InlineData("#1=(A(),B());")]
    [InlineData("#1=(A(1 2));")]
    [InlineData("#1=(A(1,));")]
    [InlineData("#1=(#2);")]
    [InlineData("#1=(A(TYPE()));")]
    [InlineData("#1=(A(TYPE(1,2)));")]
    [InlineData("#1=(A(1.E+));")]
    [InlineData("#1=(A(.OPEN));")]
    [InlineData("#1=(A(\"4AF\"));")]
    [InlineData("#1=(A(\"2AC\"));")]
    [InlineData("#1=(A(\"0GH\"));")]
    [InlineData("#1=(A('abc));")]
    [InlineData("#1=(A() /*")]
    [InlineData("#1=(A())")]
    [InlineData("#1=(A());#1=B();")]
    public void RejectsMalformedInstances(string record) =>
        Assert.Throws<FormatException>(() => StepParser.Parse(Write(record)));
}
