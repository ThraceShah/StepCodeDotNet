using System.Buffers;
using System.Text;
using Generated.cad;
using Xunit;

namespace StepCodeDotNet.Arena.Tests;

public unsafe class GraphTests
{
    private static string Fixture(string name) => Path.Combine(AppContext.BaseDirectory, name);

    private static byte[] Write(StepEntityRef[] graph)
    {
        var buffer = new ArrayBufferWriter<byte>();
        Part21<Model>.Write(buffer, graph);
        return buffer.WrittenSpan.ToArray();
    }

    private static StepEntityRef[] RoundTrip(StepArena arena, StepEntityRef[] graph)
    {
        var bytes = Write(graph);
        var copy = Part21<Model>.Resolve(arena, bytes);
        Assert.Equal(bytes, Write(copy));
        return copy;
    }

    [Fact]
    public void SolidWorksUnitsAndContext()
    {
        using var a = new StepArena();
        var lines = File.ReadLines(Fixture("cube.STEP")).Where(line =>
            line.Contains("UNCERTAINTY_MEASURE_WITH_UNIT") || line.Contains("NAMED_UNIT") ||
            line.Contains("GLOBAL_UNIT_ASSIGNED_CONTEXT"));
        var data = Encoding.UTF8.GetBytes("DATA;\n" + string.Join('\n', lines) + "\nENDSEC;");
        var graph = Part21<Model>.Resolve(a, data);
        Assert.Equal(5, graph.Length);
        var context = RoundTrip(a, graph).Single(x => x.Is<Geometric_representation_contextVisitor>());
        Assert.Equal(4, context.ComplexPartCount);
        var units = context.As<Global_unit_assigned_contextVisitor>();
        Assert.Equal("WORKASPACE", units.context_type.ToString());
        Assert.Equal(3, units.units.Length);
        Assert.True(units.units[0].Is<Length_unitVisitor>());
        var mm = units.units[0].As<Si_unitVisitor>();
        Assert.Equal(Si_prefix.milli, mm.prefix);
        Assert.Equal(Si_unit_name.metre, mm.name);
        Assert.Equal('*', mm.Marker_dimensions);
        var rad = units.units[1].As<Si_unitVisitor>();
        Assert.Equal('$', rad.Marker_prefix);
        rad.prefix = Si_prefix.kilo;
        Assert.Equal('\0', rad.Marker_prefix);
        var m = context.As<Global_uncertainty_assigned_contextVisitor>().uncertainty[0].As<Measure_with_unitVisitor>();
        Assert.True(mm.Raw == m.unit_component.Raw);
        Assert.Equal(1e-5, m.value_component.As<Length_measureVisitor>().Value);
    }

    [Fact]
    public void NistCurveSharedParent()
    {
        using var a = new StepArena();
        var graph = Part21<Model>.Resolve(a, Fixture("NistCurve.step"));
        Assert.Equal(4, graph.Length);
        var root = RoundTrip(a, graph)[0];
        var knots = root.As<B_spline_curve_with_knotsVisitor>();
        var rational = root.As<Rational_b_spline_curveVisitor>();
        Assert.Equal(2, knots.degree);
        Assert.Equal(3, knots.knot_multiplicities[1]);
        Assert.Equal(0.939858145324778, rational.weights_data[1]);
        Assert.Equal(-104.26923131801, knots.control_points_list[1].As<Cartesian_pointVisitor>().coordinates[0]);
        knots.degree = 4;
        Assert.Equal(4, rational.degree);
        Assert.True(knots.Raw == rational.Raw);
    }

    [Fact]
    public void DiamondAndCycle()
    {
        using var a = new StepArena(64);
        var graph = Part21<Model>.Resolve(a,
            @"DATA; #2=DIAMOND(1,'O''Neil\\\X2\4E2D\X0\\X4\0001F642\X0\',3,#9,((1.,2.),()));
              #9=(DIAMOND(#2,((3.))) LEFT('b') ROOT(4) RIGHT(5)); ENDSEC;"u8);
        Assert.Equal(6 * IntPtr.Size, sizeof(DiamondVisitor));
        var visitors = graph.Select(x => x.As<DiamondVisitor>()).ToArray();
        Assert.Equal("O'Neil\\中🙂", visitors[0].text.ToString());
        Assert.True(visitors[0].next.Raw == visitors[1].Raw && visitors[1].next.Raw == visitors[0].Raw);
        Assert.False(graph[0].TryAs<CurveVisitor>(out _));
        Assert.Throws<InvalidCastException>(() => graph[0].As<UnitVisitor>());
        foreach (var x in graph)
        {
            var left = x.As<LeftVisitor>();
            left.number = 88;
            Assert.Equal(88, x.As<RightVisitor>().number);
        }
        visitors[0].grid[0][1] = 7.25;
        var copy = RoundTrip(a, graph);
        Assert.Equal(7.25, copy[0].As<DiamondVisitor>().grid[0][1]);
        Assert.Equal(88, copy[1].As<RootVisitor>().number);
        Assert.Equal(visitors[0].text.ToString(), copy[0].As<LeftVisitor>().text.ToString());
        Assert.True(a.AllocatedBytes >= a.UsedBytes && a.UsedBytes > 64);
        a.Reset();
        Assert.Equal(0, a.AllocatedBytes);
        Assert.Equal(0, a.Make<RootVisitor>().number);
        a.Dispose();
        Assert.Throws<ObjectDisposedException>(() => a.Make<RootVisitor>());
    }

    [Fact]
    public void ConstructAndWriteMixedSelect()
    {
        using var a = new StepArena();
        var sample = a.Make<SampleVisitor>(1);
        var unit = a.Make<Named_unitVisitor>(2);
        var dims = a.Make<Dimensional_exponentsVisitor>(3);
        unit.dimensions = dims.Entity;
        var tag = a.Make<Length_measureVisitor>();
        tag.Value = 7.5;
        sample.choices = a.Array<MixedVisitor>(2);
        sample.choices[0] = new(tag);
        sample.choices[1] = unit.Entity.As<MixedVisitor>();
        Assert.Throws<InvalidOperationException>(() => Write([sample.Entity]));
        var choices = RoundTrip(a, [sample.Entity, unit.Entity, dims.Entity])[0].As<SampleVisitor>().choices;
        Assert.Equal(7.5, choices[0].As<Length_measureVisitor>().Value);
        Assert.True(choices[1].TryAs<Named_unitVisitor>(out var named));
        Assert.Equal(3, named.dimensions.LineId);
    }

    [Fact]
    public void VisitorToVisitorConversionsAndSpanEnumerators()
    {
        using var a = new StepArena();
        var graph = Part21<Model>.Resolve(a, Fixture("NistCurve.step"));
        var curveEntity = graph[0];
        var knots = curveEntity.As<B_spline_curve_with_knotsVisitor>();

        // Entity visitor <-> sibling Complex part visitor <-> ancestor visitor
        Assert.True(knots.Is<Rational_b_spline_curveVisitor>());
        Assert.True(knots.Is<CurveVisitor>());
        Assert.False(knots.Is<Si_unitVisitor>());
        Assert.False(knots.TryAs<Si_unitVisitor>(out _));
        Assert.Throws<InvalidCastException>(() => knots.As<Si_unitVisitor>());

        var rational = knots.As<Rational_b_spline_curveVisitor>();
        var baseCurve = rational.As<CurveVisitor>();
        Assert.True(baseCurve.TryAs<B_spline_curve_with_knotsVisitor>(out var roundBack));
        Assert.True(roundBack.Raw == knots.Raw);

        // Entity visitor <-> Select visitor <-> Tag visitor <-> Select visitor
        var unit = a.Make<Named_unitVisitor>(10);
        var dims = a.Make<Dimensional_exponentsVisitor>(11);
        unit.dimensions = dims; // implicit StepEntityRef conversion
        Assert.True(unit.Is<UnitVisitor>());
        var unitSelect = unit.As<UnitVisitor>();
        Assert.True(unitSelect.Is<Named_unitVisitor>());
        Assert.True(unitSelect.Is<MixedVisitor>());
        var mixedFromSelect = unitSelect.As<MixedVisitor>();
        Assert.True(mixedFromSelect.As<Named_unitVisitor>().dimensions.LineId == 11);

        var tag = a.Make<Length_measureVisitor>();
        tag.Value = 42.5;
        Assert.True(tag.Is<Measure_valueVisitor>());
        Assert.True(tag.Is<MixedVisitor>());
        var mv = new Measure_valueVisitor(tag);
        Assert.True(mv.TryAs<Length_measureVisitor>(out var tagBack) && tagBack.Value == 42.5);
        var mixedFromEntity = new MixedVisitor(unit);
        Assert.True(mixedFromEntity.Is<UnitVisitor>());

        // Zero-allocation ArenaSpan<StepEntityRef>.OfVisitor<T>() & IEnumerable.OfVisitor<T>()
        int count = 0;
        foreach (var pt in knots.control_points_list.OfVisitor<Cartesian_pointVisitor>())
            count += pt.coordinates.Length > 0 ? 1 : 0;
        Assert.Equal(3, count);
        Assert.Equal(1, graph.OfVisitor<Rational_b_spline_curveVisitor>().Count());
        Assert.Equal(1, graph.OfVisitor<Rational_b_spline_curveVisitor>().OfVisitor<CurveVisitor>().Count());
        Assert.Single(((IEnumerable<StepEntityRef>)graph).OfVisitor<Rational_b_spline_curveVisitor>());
        Assert.Single(((IEnumerable<StepEntityRef>)graph).OfVisitor<Rational_b_spline_curveVisitor>().OfVisitor<Rational_b_spline_curveVisitor, CurveVisitor>());
    }

    [Fact]
    public void SparseIdentifiersDoNotSizeTheDenseTable()
    {
        using var arena = new StepArena();
        var graph = Part21<Model>.Resolve(arena,
            "DATA;#2=NAMED_UNIT(#2147483647); #2147483647=DIMENSIONAL_EXPONENTS();ENDSEC;"u8);
        var copy = RoundTrip(arena, graph);
        Assert.True(copy[0].As<Named_unitVisitor>().dimensions.Raw == copy[1].Raw);
    }

    [Theory]
    [InlineData("#1=(LEFT('x'));")]
    [InlineData("#1=ROOT(2);#1=ROOT(3);")]
    [InlineData("#1=(ROOT(2)ROOT(3));")]
    [InlineData("#1=NAMED_UNIT(#2);")]
    [InlineData("#1=NAMED_UNIT(#1);")]
    [InlineData("#1=ROOT(2,3);")]
    [InlineData("#1=SAMPLE((WRONG(3.)));")]
    public void RejectMalformedGraphs(string body)
    {
        using var a = new StepArena();
        Assert.Throws<FormatException>(() => Part21<Model>.Resolve(a, Encoding.UTF8.GetBytes($"DATA;{body}ENDSEC;")));
    }
}
