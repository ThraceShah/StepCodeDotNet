namespace Exp2CSharp;

internal sealed class SchemaEmitter(Schema schema, TextWriter output)
{
    private readonly ILookup<string, string> selects = schema.Selects
        .SelectMany(pair => pair.Value.Select(member => (member, pair.Key)))
        .ToLookup(pair => pair.member, pair => pair.Key);

    private static string Keyword(string name) => name.TrimStart('@').ToUpperInvariant();
    private static string Contract(string name)
    {
        name = name.TrimStart('@');
        return "I" + char.ToUpperInvariant(name[0]) + name[1..];
    }

    private string Interfaces(string name, params IEnumerable<string> bases)
    {
        var all = bases.Concat(selects[name]).Distinct().ToArray();
        return all.Length == 0 ? "" : " : " + string.Join(", ", all);
    }

    private string TypeName(string type) => type.StartsWith("List<", StringComparison.Ordinal)
        ? $"List<{TypeName(type[5..^1])}>"
        : schema.Entities.ContainsKey(type) ? Contract(type) : type;

    private string PropertyType(AttributeDef attr) => TypeName(attr.Type) +
        (attr.Optional && (schema.Scalars.ContainsKey(attr.Type) || schema.Enums.ContainsKey(attr.Type)
            || attr.Type == "LOGICAL") ? "?" : "");

    public void Write(string name)
    {
        output.WriteLine("using StepCodeDotNet.Base;");
        output.WriteLine($"namespace StepCodeDotNet.Gen.{name};");
        foreach (var select in schema.Selects.Keys)
            output.WriteLine($"public interface {select}{Interfaces(select)} {{ }}");
        foreach (var (type, values) in schema.Enums)
            output.WriteLine($"public enum {type} {{ {string.Join(", ", values)} }}");
        foreach (var (type, element) in schema.Aggregates)
            output.WriteLine($"public class {type}{Interfaces(type, [$"List<{TypeName(element)}>"])} {{ }}");
        foreach (var (type, primitive) in schema.Scalars)
        {
            string storage = primitive switch
            {
                "REAL" or "NUMBER" => "double",
                "INTEGER" => "int",
                "BOOLEAN" => "bool",
                "STRING" or "BINARY" => "string",
                "LOGICAL" => "LOGICAL",
                _ => throw new NotSupportedException(primitive)
            };
            output.WriteLine($"public readonly record struct {type}({storage} Value){Interfaces(type)}");
            output.WriteLine("{");
            output.WriteLine($"    public static implicit operator {type}({storage} value) => new(value);");
            output.WriteLine($"    public static implicit operator {storage}({type} item) => item.Value;");
            output.WriteLine("}");
        }
        foreach (var (entity, definition) in schema.Entities) WriteEntity(entity, definition);
        WriteCreator();
    }

    // Simple records flatten inherited slots once in supertype order. Complex records
    // own only local slots and forward inherited access to the declaring part.
    private IEnumerable<string> Hierarchy(string name)
    {
        foreach (var parent in schema.Entities[name].Parents)
            foreach (var ancestor in Hierarchy(parent)) yield return ancestor;
        yield return name;
    }

    private void WriteEntity(string name, EntityDef entity)
    {
        var bases = entity.Parents.Select(Contract).DefaultIfEmpty("IStepObj");
        output.WriteLine($"public interface {Contract(name)}{Interfaces(name, bases)}");
        output.WriteLine("{");
        foreach (var attr in entity.Attributes)
            output.WriteLine($"    {PropertyType(attr)} {attr.Name} {{ get; set; }}");
        output.WriteLine("}");

        output.WriteLine($"public sealed class {name}_imp() : StepEntity(typeof({Contract(name)})), {Contract(name)}");
        output.WriteLine("{");
        var slots = Hierarchy(name).Distinct()
            .SelectMany(owner => schema.Entities[owner].Attributes.Select(attr => (owner, attr))).ToArray();
        foreach (var (owner, attr) in slots)
        {
            output.Write($"    public {PropertyType(attr)} {attr.Name}");
            if (owner == name) output.WriteLine(" { get; set; }");
            else
            {
                var inherited = $"Owner.GetPart<{owner}_imp>().{attr.Name}";
                output.WriteLine();
                output.WriteLine("    {");
                output.WriteLine($"        get => Owner is null ? field : {inherited};");
                output.WriteLine($"        set {{ if (Owner is null) field = value; else {inherited} = value; }}");
                output.WriteLine("    }");
            }
        }
        output.WriteLine("    public override void Bind(EntityExpress record, StepBinding binding)");
        output.WriteLine("    {");
        int inheritedCount = slots.Length - entity.Attributes.Length;
        output.WriteLine($"        RequireArity(record, Owner is null ? {slots.Length} : {entity.Attributes.Length});");
        if (entity.Parents.Length > 0)
        {
            output.WriteLine("        if (Owner is not null)");
            output.WriteLine("        {");
            foreach (var parent in entity.Parents)
                output.WriteLine($"            if (!Owner.HasPart<{parent}_imp>()) throw new FormatException($\"#{{line_id}} missing {parent}\");");
            output.WriteLine("        }");
        }
        if (slots.Length > 0) output.WriteLine("        int index = 0;");
        for (int i = 0; i < slots.Length; i++)
        {
            var attr = slots[i].attr;
            var condition = i < inheritedCount ? "if (Owner is null) " : "";
            var read = Read(PropertyType(attr), "record.Args[index++]");
            output.WriteLine($"        {condition}this.{attr.Name} = {read};");
        }
        output.WriteLine("    }");
        output.WriteLine("}");
    }

    private string Read(string type, string source, int depth = 0)
    {
        if (schema.Aggregates.ContainsKey(type)) return $"StepObjCreator.Read_{type.TrimStart('@')}({source}, binding)";
        if (!type.StartsWith("List<", StringComparison.Ordinal)) return $"binding.Read<{type}>({source})";
        var item = $"item{depth}";
        return $"StepBinding.ReadList({source}, {item} => {Read(type[5..^1], item, depth + 1)})";
    }

    private void WriteCreator()
    {
        output.WriteLine("public sealed class StepObjCreator : StepMaterializer");
        output.WriteLine("{");
        output.WriteLine("    public static StepObjCreator Instance { get; } = new();");
        output.WriteLine("    public override StepEntity Create(string keyword) => keyword.ToUpperInvariant() switch");
        output.WriteLine("    {");
        foreach (var entity in schema.Entities.Keys)
            output.WriteLine($"        \"{Keyword(entity)}\" => new {entity}_imp(),");
        output.WriteLine("        _ => throw new FormatException($\"Unknown entity {keyword}.\")");
        output.WriteLine("    };");

        foreach (var (type, element) in schema.Aggregates)
        {
            var read = Read($"List<{TypeName(element)}>", "value");
            output.WriteLine($"    internal static {type} Read_{type.TrimStart('@')}(IExpress value, StepBinding binding)");
            output.WriteLine("    {");
            output.WriteLine($"        var items = {read};");
            output.WriteLine("        return items is null ? null : [.. items];");
            output.WriteLine("    }");
        }
        output.WriteLine("    public override object ReadTyped(EntityExpress typed, StepBinding binding) => typed.EntityName.ToUpperInvariant() switch");
        output.WriteLine("    {");
        foreach (var type in schema.Scalars.Keys.Concat(schema.Enums.Keys).Concat(schema.Aggregates.Keys))
            output.WriteLine($"        \"{Keyword(type)}\" => {Read(type, "typed.Args.Single()")},");
        output.WriteLine("        _ => throw new FormatException($\"Unknown typed value {typed.EntityName}.\")");
        output.WriteLine("    };");
        output.WriteLine("    public override object ReadScalar(Type target, IExpress value)");
        output.WriteLine("    {");
        foreach (var (type, primitive) in schema.Scalars)
        {
            var expression = primitive switch
            {
                "REAL" or "NUMBER" => "RealExpress x => x.Value, IntegerExpress x => (double)x.Value",
                "INTEGER" => "IntegerExpress x => x.Value",
                "BOOLEAN" => "BooleanExpress x => x.Value",
                "STRING" => "StringExpress x => x.Value",
                "BINARY" => "BinaryExpress x => x.Value",
                "LOGICAL" => "BooleanExpress x => x.Value ? LOGICAL.TRUE : LOGICAL.FALSE, EnumExpress(\"U\") => LOGICAL.UNKNOWN",
                _ => throw new NotSupportedException(primitive)
            };
            output.WriteLine($"        if (target == typeof({type})) return new {type}(value switch {{ {expression}, _ => throw new FormatException(\"Expected {type}.\") }});");
        }
        output.WriteLine("        throw new FormatException($\"Cannot convert {value} to {target.Name}.\");");
        output.WriteLine("    }");
        output.WriteLine("}");
    }
}
