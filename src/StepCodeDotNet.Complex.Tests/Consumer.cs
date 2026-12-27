// Compiled against fresh generator output by GeneratedSchemaTests.
using StepCodeDotNet.Base;
using StepCodeDotNet.Gen.cad;
using System.Runtime.CompilerServices;

public static class Consumer
{
    private static void Check(bool condition, [CallerArgumentExpression(nameof(condition))] string assertion = "")
    {
        if (!condition) throw new InvalidOperationException(assertion);
    }

    public static void Verify(string directory)
    {
        var parser = new StepParser(StepObjCreator.Instance);
        var path = Path.Combine(directory, "sample.step");
        IStepObj[] Resolve(string data)
        {
            File.WriteAllText(path, $"DATA;{data}ENDSEC;");
            return parser.Resolve(path);
        }

        string Input(string file) => Path.Combine(AppContext.BaseDirectory, file);
        var cube = StepParser.Parse(Input("cube.STEP"));
        var curve = StepParser.Parse(Input("NistCurve.step"));
        var records = new[] { 39, 52, 123, 134, 148 }.Select(id => cube[id]).Concat(curve.Instances);
        var objects = StepObjCreator.Instance.CreateStepObjs(records.ToList()).ToDictionary(o => o.line_id);
        var length = (StepComplex)objects[148];
        Check(length.Parts.Count == 3 && length.Parts[0] is ILength_unit);
        Check(length.TryGetPart<ISi_unit>(out var si) && si.line_id == 148);
        Check(si.name == si_unit_name.metre && si.prefix == si_prefix.milli && si.dimensions == null);
        Check(ReferenceEquals(si, length.GetPart<si_unit_imp>()));
        Check(!length.HasPart<ICurve>() && !length.TryGetPart<IPlane_angle_unit>(out _));
        Check(((StepComplex)objects[52]).GetPart<ISi_unit>().prefix == null);
        var uncertainty = (IUncertainty_measure_with_unit)objects[39];
        Check(uncertainty.value_component is length_measure measure && measure.Value == 1e-5);
        Check(ReferenceEquals(uncertainty.unit_component, length.GetPart<unit>()));

        var context = (StepComplex)objects[134];
        var geometry = context.GetPart<IGeometric_representation_context>();
        Check(geometry.dimension.Value == 3 && geometry.context_type.Value == "WORKASPACE");
        var global = context.GetPart<IGlobal_unit_assigned_context>();
        Check(global.units.Count == 3 && ReferenceEquals(global.units[0], uncertainty.unit_component));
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
        var all = Resolve(data);
        var links = (ILinks)all[0];
        Check(ReferenceEquals(links.context, ((StepComplex)all[1]).GetPart<representation_context_imp>()));
        Check(ReferenceEquals(links.length, ((StepComplex)all[2]).GetPart<named_unit_imp>()));
        Check(ReferenceEquals(links.choice, ((StepComplex)all[2]).GetPart<outer_choice>()));
        Check(ReferenceEquals(links.curves[0][1], links.group.Single()) && links.bits.Value == "23B");
        Check(ReferenceEquals(((INode)all[5]).next.next, all[5]));
        foreach (string invalid in new[] { "#1=NODE(#9);", "#1=NODE(#2);#2=(MARKER());",
            "#1=(MARKER(1));", "#1=(MISSING());", "#1=(LENGTH_UNIT());" })
        {
            try { Resolve(invalid); }
            catch (FormatException) { continue; }
            throw new Exception($"Accepted invalid data {invalid}");
        }
    }
}
