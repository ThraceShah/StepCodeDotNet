// Compiled against fresh generator output by GeneratedSchemaTests.
using System.Buffers;
using System.Text;
using StepCodeDotNet.Base;
using StepCodeDotNet.Gen.cad;
using System.Runtime.CompilerServices;

public static class Consumer
{
    private static void Check(bool condition, [CallerArgumentExpression(nameof(condition))] string assertion = "")
    {
        if (!condition) throw new InvalidOperationException(assertion);
    }

    private static readonly StepHeader Header = new() { Schemas = ["CAD"] };

    private static byte[] Write(IReadOnlyList<IStepObj> objects, StepWriteOptions options = default)
    {
        var buffer = new ArrayBufferWriter<byte>();
        StepObjCreator.Write(buffer, objects, Header, options);
        return buffer.WrittenSpan.ToArray();
    }

    // Compare every field against the independently parsed input, then verify
    // that the new graph serializes identically, including all reference IDs.
    private static IStepObj[] RoundTrip(byte[] source)
    {
        var expected = new ArrayBufferWriter<byte>();
        StepWriter.Write(expected, StepParser.Parse(source), Header);
        var graph = StepMaterializer<StepObjCreator>.Resolve(source);
        var bytes = Write(graph);
        Check(expected.WrittenSpan.SequenceEqual(bytes));
        var copy = StepMaterializer<StepObjCreator>.Resolve(bytes);
        Check(bytes.AsSpan().SequenceEqual(Write(copy)));
        return copy;
    }

    private static void Reject(Action action)
    {
        try { action(); }
        catch (FormatException) { return; }
        throw new Exception("Expected a graph diagnostic");
    }

    public static void Verify(string directory)
    {
        var path = Path.Combine(directory, "sample.step");
        IStepObj[] Resolve(string data)
        {
            File.WriteAllText(path, $"DATA;{data}ENDSEC;");
            return StepMaterializer<StepObjCreator>.Resolve(path);
        }

        string Input(string file) => Path.Combine(AppContext.BaseDirectory, file);
        var ids = new HashSet<int> { 39, 52, 123, 134, 148 };
        var records = File.ReadLines(Input("cube.STEP")).Where(line =>
            line.StartsWith('#') && ids.Contains(int.Parse(line.AsSpan(1, line.IndexOf('=')-1))));
        var objects = RoundTrip(Encoding.UTF8.GetBytes("DATA;" + string.Join("\n", records) + "ENDSEC;"))
            .Concat(RoundTrip(File.ReadAllBytes(Input("NistCurve.step")))).ToDictionary(o => o.line_id);
        var length = (StepComplex)objects[148];
        Check(length.Parts.Length == 3 && length.Parts[0] is ILength_unit);
        Check(length.TryGetPart<ISi_unit>(out var si) && si.line_id == 148);
        Check(si.name == si_unit_name.metre && si.prefix == si_prefix.milli && si.dimensions == null);
        Check(ReferenceEquals(si, length.GetPart<si_unit_imp>()));
        Check(!length.HasPart<ICurve>() && !length.TryGetPart<IPlane_angle_unit>(out _));
        Check(((StepComplex)objects[52]).GetPart<ISi_unit>().prefix == null);
        var uncertainty = (IUncertainty_measure_with_unit)objects[39];
        Check(uncertainty.value_component.As_length_measure.Value == 1e-5);
        Check(ReferenceEquals(uncertainty.unit_component, length.GetPart<unit>()));

        var context = (StepComplex)objects[134];
        var geometry = context.GetPart<IGeometric_representation_context>();
        Check(geometry.dimension.Value == 3 && geometry.context_type.Value == "WORKASPACE");
        var global = context.GetPart<IGlobal_unit_assigned_context>();
        Check(global.units.Length == 3 && ReferenceEquals(global.units[0], uncertainty.unit_component));
        Check(ReferenceEquals(context.GetPart<IGlobal_uncertainty_assigned_context>().uncertainty.Single(), uncertainty));
        geometry.context_identifier = "changed";
        Check(global.context_identifier.Value == "changed");

        var spline = (StepComplex)objects[3152];
        var rational = spline.GetPart<IRational_b_spline_curve>();
        Check(rational.weights_data[1].Value == 0.939858145324778 && rational.degree.Value == 2);
        Check(rational.closed_curve == LOGICAL.FALSE && rational.name.Value == "");
        Check(rational.control_points_list[1].coordinates[1].Value == 52.4229007273005);
        Check(ReferenceEquals(rational.control_points_list[1], objects[7527]));
        var knots = spline.GetPart<IB_spline_curve_with_knots>();
        Check(knots.knots[1].Value == 1 && knots.knot_spec == knot_type.unspecified);
        Check(ReferenceEquals(knots.control_points_list, rational.control_points_list));

        var data = """
            #1=LINKS(#2,#3,#3,((#4,#4)),(#4),"23B");
            #2=(GEOMETRIC_REPRESENTATION_CONTEXT(2) REPRESENTATION_CONTEXT('a','b'));
            #3=(LENGTH_UNIT() NAMED_UNIT(*) SI_UNIT(.MILLI.,.METRE.));
            #4=(CURVE() GEOMETRIC_REPRESENTATION_ITEM() REPRESENTATION_ITEM('c'));
            #5=(MARKER() NODE(#6)); #6=NODE(#5);
            """;
        var all = RoundTrip(Encoding.UTF8.GetBytes("DATA;" + data + "ENDSEC;"));
        var links = (ILinks)all[0];
        Check(ReferenceEquals(links.context, ((StepComplex)all[1]).GetPart<representation_context_imp>()));
        Check(ReferenceEquals(links.length, ((StepComplex)all[2]).GetPart<named_unit_imp>()));
        Check(ReferenceEquals(links.choice, ((StepComplex)all[2]).GetPart<outer_choice>()));
        Check(ReferenceEquals(links.curves[0][1], links.group.Items.Single()) && links.bits.Value == "23B");
        Check(ReferenceEquals(((INode)all[5]).next.next, all[5]));
        var sparse = RoundTrip("""
            DATA;
            #2147483647=PROBE((LENGTH_MEASURE(-1.E+2),SI_PREFIX(.KILO.),STRING('hi;''π'),
                CURVE_SET((#8)),#7),$);
            #7=(NAMED_UNIT(*) SI_UNIT(.MILLI.,.METRE.));
            #8=CURVE('a');
            #9=(MARKER() /* ' ) ; */ NODE(#10)); #10=NO
            DE(#9);
            ENDSEC;
            """u8.ToArray());
        var probe = (IProbe)sparse[0];
        Check(probe.amount is null && probe.samples.Length == 5);
        Check(probe.samples[0].As_length_measure.Value == -100);
        Check(probe.samples[1].As_si_prefix == si_prefix.kilo);
        Check(probe.samples[2].As_STRING.Value == "hi;'π");
        Check(probe.samples[3].Reference == null);
        Check(ReferenceEquals(probe.samples[3].As_curve_set.Items.Single(), sparse[2]));
        Check(ReferenceEquals(probe.samples[4].Reference, ((StepComplex)sparse[1]).GetPart<mixed>()));
        Check(ReferenceEquals(((INode)sparse[4]).next.next, sparse[4]));
        var many = (IProbe)Resolve("#1=PROBE((" + string.Join(",", Enumerable.Range(0, 100)
            .Select(i => $"LENGTH_MEASURE({i}.)")) + "),LENGTH_MEASURE(1.));")[0];
        Check(many.samples[99].As_length_measure.Value == 99 && many.amount.Value.Value == 1);
        var discovered = new StepWriteOptions(DiscoverReferences: true);
        var renumber = new StepWriteOptions(StepNumbering.Renumber, true);
        var subset = StepMaterializer<StepObjCreator>.Resolve(Write([probe], renumber));
        Check(subset.Length == 3 && subset.Select(x => x.line_id).SequenceEqual([1,2,3]));
        Check(ReferenceEquals(((IProbe)subset[0]).samples[3].As_curve_set.Items.Single(), subset[1]));
        Check(ReferenceEquals(((IProbe)subset[0]).samples[4].Reference, ((StepComplex)subset[2]).GetPart<mixed>()));
        Check(probe.line_id == int.MaxValue);
        var changed = Write([geometry], discovered);
        Check(Encoding.UTF8.GetString(changed).Contains("REPRESENTATION_CONTEXT('changed','WORKASPACE')"));
        Check(StepMaterializer<StepObjCreator>.Resolve(changed).Length == 5);
        var root = new node_imp();
        var other = new node_imp { next = root };
        root.next = other;
        var cycle = Write([root], discovered);
        Check(root.line_id == 0 && cycle.AsSpan().SequenceEqual(Write([root], discovered)));
        var pair = StepMaterializer<StepObjCreator>.Resolve(cycle);
        Check(pair.Length == 2 && ReferenceEquals(((INode)pair[0]).next.next, pair[0]));
        var owned = StepComplex.Create(1, new marker_imp(), new node_imp { next = root });
        root.next = owned.GetPart<INode>();
        StepObjCreator.Write(path, [root, owned]);
        Check(StepParser.Parse(path).Header.Schemas.Single() == "CAD");
        var reserved = StepMaterializer<StepObjCreator>.Resolve(path);
        Check(reserved[0].line_id == 2 && reserved[1].line_id == 1);
        Check(ReferenceEquals(((INode)reserved[0]).next.next, reserved[0]));
        Reject(() => Write([root]));
        Reject(() => Write([root, owned], new(StepNumbering.RequireExisting)));
        Reject(() => Write([pair[0], owned]));
        Reject(() => Write([pair[1], owned]));
        Reject(() => Write([pair[0], pair[0]], new(StepNumbering.Renumber)));
        var missing = RoundTrip("DATA;#1=CARTESIAN_POINT(*,($,*,0.));#2=PROBE((),*);ENDSEC;"u8.ToArray());
        ((ICartesian_point)missing[0]).name = "edited";
        ((IProbe)missing[1]).amount = new length_measure(0);
        Check(Encoding.UTF8.GetString(Write(missing)).Contains("CARTESIAN_POINT('edited',($,*,0.));\n#2=PROBE((),0.);"));
        var coordinates = ((ICartesian_point)missing[0]).coordinates;
        coordinates[0] = 0;
        StepBuffer<REAL>.ClearMarker(coordinates, 0);
        Check(Encoding.UTF8.GetString(Write(missing)).Contains("CARTESIAN_POINT('edited',(0.,*,0.))"));
        Check(((IProbe)Resolve("#1=PROBE((SI_PREFIX(.kilo.)),$);")[0]).samples[0].As_si_prefix == si_prefix.kilo);
        var scalar = RoundTrip("DATA;#1=VALUES(.U.,.F.,*,.T.,((1.,$),(*)),.KILO.);ENDSEC;"u8.ToArray());
        ((IValues)scalar[0]).quantity = 0;
        Check(Encoding.UTF8.GetString(Write(scalar)).Contains("VALUES(.U.,.F.,0,.T.,"));
        foreach (string invalid in new[] { "#1=NODE(#9);", "#1=NODE(#2);#2=(MARKER());",
            "#1=(MARKER(1));", "#1=(MISSING());", "#1=(LENGTH_UNIT());",
            "#1=(NODE(#1) node(#1));", "#1=NODE(#1);#1=NODE(#1);",
            "#1=PROBE((LENGTH_MEASURE(1.,2.)),$);", "#1=PROBE((SI_PREFIX(.BAD.)),$);",
            "#1=PROBE((REAL(1.)),$);", "#1=PROBE((),1.E9999);", "#1=NODE(#1,#1);" })
        {
            try { Resolve(invalid); }
            catch (FormatException) { continue; }
            throw new Exception($"Accepted invalid data {invalid}");
        }
    }
}
