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

    [Theory]
    [InlineData("ENTITY a SUBTYPE OF (b); END_ENTITY; ENTITY b SUBTYPE OF (a); END_ENTITY;")]
    [InlineData("ENTITY a; data : LIST OF missing; END_ENTITY;")]
    [InlineData("TYPE a = SELECT (a); END_TYPE;")]
    [InlineData("TYPE a = b; END_TYPE; TYPE b = a; END_TYPE;")]
    public void RejectInvalidDeclarations(string declarations) =>
        Assert.Throws<FormatException>(() => ExpressParser.Parse($"SCHEMA s; {declarations} END_SCHEMA;"));

    [Fact]
    public async Task CompileAndRunGeneratedProject()
    {
        var dir = Directory.CreateTempSubdirectory("step-cad-");
        try
        {
            var (name, parsed) = ExpressParser.Parse("""
                SCHEMA Collision;
                (* ENTITY fake; (* nested *) END_ENTITY; *)
                TYPE distance = length; END_TYPE;
                TYPE length = REAL; END_TYPE;
                TYPE inner = SELECT (distance, root); END_TYPE;
                TYPE choice = SELECT (inner); END_TYPE;
                ENTITY root; id : INTEGER; END_ENTITY;
                ENTITY left SUBTYPE OF (root); name : STRING; END_ENTITY;
                ENTITY right SUBTYPE OF (root); name : INTEGER; END_ENTITY;
                ENTITY class SUBTYPE OF (left, right);
                  SELF\left.name : STRING(10);
                  event : OPTIONAL LIST OF choice;
                DERIVE calculated : INTEGER := 1;
                END_ENTITY;
                FUNCTION f : INTEGER;
                  FUNCTION g : INTEGER; RETURN(1); END_FUNCTION;
                  RETURN(g());
                END_FUNCTION;
                END_SCHEMA;
                """);
            using (var writer = File.CreateText(Path.Combine(dir.FullName, "Collision.g.cs")))
                new SchemaEmitter(parsed, writer).Write(name);
            File.WriteAllText(Path.Combine(dir.FullName, "Check.cs"), """
                using StepCodeDotNet.Base;
                using StepCodeDotNet.Gen.collision;
                public static class Check
                {
                    public static void Run()
                    {
                        var graph = StepMaterializer<StepObjCreator>.Resolve(
                            "DATA;#1=CLASS(7,'a',2,(DISTANCE(1.5),#1));ENDSEC;"u8);
                        var item = (IClass)graph.Single();
                        if (item.id.Value != 7 || ((ILeft)item).name.Value != "a" ||
                            ((IRight)item).name.Value != 2 || item.@event[0].As_distance.Value != 1.5 ||
                            !ReferenceEquals(item, item.@event[1].Reference)) throw new Exception();
                    }
                }
                """);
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
            assembly.GetType("Check", true).GetMethod("Run").CreateDelegate<Action>()();
        }
        finally
        {
            dir.Delete(true);
        }
    }
}
