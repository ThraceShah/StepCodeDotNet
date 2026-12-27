using System.Diagnostics;
using System.Runtime.Loader;
using Exp2CSharp;
using Xunit;

namespace StepCodeDotNet.Complex.Tests;

public sealed class GeneratedSchemaTests
{
    // Explicit managed schema slice. No native EXPRESS calls or pre-generated implementations.
    private static Schema CadSchema()
    {
        var schema = new Schema();
        schema.Enums["si_prefix"] = ["kilo", "milli"];
        schema.Enums["si_unit_name"] = ["metre", "radian", "steradian"];
        schema.Enums["curve_form"] = ["unspecified"];
        schema.Enums["knot_type"] = ["uniform_knots", "unspecified"];
        schema.Scalars["length_measure"] = "REAL";
        schema.Selects["measure_value"] = ["length_measure"];
        schema.Selects["unit"] = ["named_unit"];
        schema.Selects["outer_choice"] = ["unit", "curve"];
        schema.Aggregates["curve_set"] = "curve";

        void Entity(string name, string[] parents, params AttributeDef[] attrs) =>
            schema.Entities.Add(name, new(parents, attrs));

        Entity("dimensional_exponents", []);
        Entity("named_unit", [], new AttributeDef("dimensions", "dimensional_exponents"));
        Entity("si_unit", ["named_unit"], new("prefix", "si_prefix", true), new("name", "si_unit_name"));
        Entity("length_unit", ["named_unit"]);
        Entity("plane_angle_unit", ["named_unit"]);
        Entity("solid_angle_unit", ["named_unit"]);
        Entity("measure_with_unit", [], new("value_component", "measure_value"), new("unit_component", "unit"));
        Entity("uncertainty_measure_with_unit", ["measure_with_unit"], new("name", "STRING"), new("description", "STRING"));
        Entity("representation_context", [], new("context_identifier", "STRING"), new("context_type", "STRING"));
        Entity("geometric_representation_context", ["representation_context"], new AttributeDef("dimension", "INTEGER"));
        Entity("global_uncertainty_assigned_context", ["representation_context"],
            new AttributeDef("uncertainty", "List<uncertainty_measure_with_unit>"));
        Entity("global_unit_assigned_context", ["representation_context"], new AttributeDef("units", "List<unit>"));

        Entity("representation_item", [], new AttributeDef("name", "STRING"));
        Entity("geometric_representation_item", ["representation_item"]);
        Entity("cartesian_point", ["geometric_representation_item"], new AttributeDef("coordinates", "List<REAL>"));
        Entity("curve", ["geometric_representation_item"]);
        Entity("bounded_curve", ["curve"]);
        Entity("b_spline_curve", ["bounded_curve"], new("degree", "INTEGER"),
            new("control_points_list", "List<cartesian_point>"), new("curve_form", "curve_form"),
            new("closed_curve", "LOGICAL"), new("self_intersect", "LOGICAL"));
        Entity("b_spline_curve_with_knots", ["b_spline_curve"], new("knot_multiplicities", "List<INTEGER>"),
            new("knots", "List<REAL>"), new("knot_spec", "knot_type"));
        Entity("rational_b_spline_curve", ["b_spline_curve"], new AttributeDef("weights_data", "List<REAL>"));

        // Additional reference paths and cycles exercise the same generator.
        Entity("links", [], new("context", "representation_context"), new("length", "named_unit"),
            new("choice", "outer_choice"), new("curves", "List<List<curve>>"), new("group", "curve_set"),
            new("bits", "BINARY"));
        Entity("node", [], new AttributeDef("next", "node"));
        Entity("marker", []);
        schema.Selects["mixed"] = ["measure_value", "unit", "si_prefix", "curve_set", "STRING"];
        Entity("probe", [], new("samples", "List<mixed>"), new("amount", "length_measure", true));
        Entity("values", [], new("state", "LOGICAL"), new("flag", "BOOLEAN"), new("quantity", "INTEGER"),
            new("optional", "BOOLEAN", true), new("matrix", "List<List<NUMBER>>"), new("prefix", "si_prefix"));
        return schema;
    }

    [Fact]
    public async Task CompileAndRunGeneratedProject()
    {
        var dir = Directory.CreateTempSubdirectory("step-cad-");
        try
        {
            CadSchema().WriteProject("cad", dir.FullName);
            File.Copy(Path.Combine(AppContext.BaseDirectory, "Consumer.cs"), Path.Combine(dir.FullName, "Consumer.cs"));
            var start = new ProcessStartInfo("dotnet", "build cad.csproj -c Release --nologo -warnaserror")
            {
                WorkingDirectory = dir.FullName,
                RedirectStandardOutput = true,
                RedirectStandardError = true
            };
            using var process = Process.Start(start);
            var stdout = process.StandardOutput.ReadToEndAsync();
            var stderr = process.StandardError.ReadToEndAsync();
            await process.WaitForExitAsync();
            Assert.True(process.ExitCode == 0, await stdout + await stderr);

            var assembly = AssemblyLoadContext.Default.LoadFromStream(new MemoryStream(
                File.ReadAllBytes(Path.Combine(dir.FullName, "bin/Release/net10.0/cad.dll"))));
            var run = assembly.GetType("Consumer", true).GetMethod("Verify").CreateDelegate<Action<string>>();
            run(dir.FullName);
        }
        finally
        {
            dir.Delete(true);
        }
    }
}
