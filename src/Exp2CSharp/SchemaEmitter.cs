using StepCodeDotNet.Base;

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
        ? $"{TypeName(type[5..^1])}[]"
        : IsUnion(type) ? $"{type}Value"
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
            output.WriteLine($"public sealed class {type}({TypeName(element)}[] items) {{ public {TypeName(element)}[] Items {{ get; }} = items; }}");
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
            output.WriteLine($"public readonly record struct {type}({storage} Value)");
            output.WriteLine("{");
            output.WriteLine($"    public static implicit operator {type}({storage} value) => new(value);");
            output.WriteLine($"    public static implicit operator {storage}({type} item) => item.Value;");
            output.WriteLine("}");
        }
        foreach (var select in schema.Selects.Keys.Where(IsUnion)) WriteUnion(select);
        int kind = 0;
        foreach (var (entity, definition) in schema.Entities) WriteEntity(entity, definition, kind++);
        WriteCreator(name);
    }

    // Simple records flatten inherited slots once in supertype order. Complex records
    // own only local slots and forward inherited access to the declaring part.
    private IEnumerable<string> Hierarchy(string name)
    {
        foreach (var parent in schema.Entities[name].Parents)
            foreach (var ancestor in Hierarchy(parent)) yield return ancestor;
        yield return name;
    }

    private void WriteEntity(string name, EntityDef entity, int kind)
    {
        var bases = entity.Parents.Select(Contract).DefaultIfEmpty("IStepObj");
        output.WriteLine($"public interface {Contract(name)}{Interfaces(name, bases)}");
        output.WriteLine("{");
        foreach (var attr in entity.Attributes)
            output.WriteLine($"    {PropertyType(attr)} {attr.Name} {{ get; set; }}");
        output.WriteLine("}");

        output.WriteLine($"public sealed class {name}_imp() : StepEntity({kind}), {Contract(name)}");
        output.WriteLine("{");
        output.WriteLine($"    protected override Type Contract => typeof({Contract(name)});");
        var slots = Hierarchy(name).Distinct()
            .SelectMany(owner => schema.Entities[owner].Attributes.Select(attr => (owner, attr))).ToArray();
        // Independent parents can declare identically named, unrelated slots.
        var ambiguous = slots.GroupBy(s => s.attr.Name).Where(g => g.Count() > 1).Select(g => g.Key).ToHashSet();
        string Access(int i) => ambiguous.Contains(slots[i].attr.Name)
            ? $"(({Contract(slots[i].owner)})this).{slots[i].attr.Name}" : $"this.{slots[i].attr.Name}";
        for (int slot = 0; slot < slots.Length; slot++)
        {
            var (owner, attr) = slots[slot];
            output.Write(ambiguous.Contains(attr.Name)
                ? $"    {PropertyType(attr)} {Contract(owner)}.{attr.Name}"
                : $"    public {PropertyType(attr)} {attr.Name}");
            if (owner == name) output.WriteLine($" {{ get; set {{ ClearMissing({slot}); field = value; }} }}");
            else
            {
                var forward = $"Owner.GetPart<{Contract(owner)}>().{attr.Name}";
                output.WriteLine();
                output.WriteLine("    {");
                output.WriteLine($"        get => Owner is null ? field : {forward};");
                output.WriteLine($"        set {{ if (Owner is null) {{ ClearMissing({slot}); field = value; }} else {forward} = value; }}");
                output.WriteLine("    }");
            }
        }
        output.WriteLine("    internal void Bind(ref StepReader r, scoped StepBinding b)");
        output.WriteLine("    {");
        output.WriteLine("        r.Require('(');");
        int inherited = slots.Length - entity.Attributes.Length;
        if (entity.Parents.Length > 0)
        {
            output.WriteLine("        if (Owner is not null)");
            output.WriteLine("        {");
            foreach (var parent in entity.Parents)
                output.WriteLine($"            if (!Owner.HasPart<{parent}_imp>()) throw r.Expected(\"parent record {Keyword(parent)} for {Keyword(name)}\");");
            output.WriteLine("        }");
        }
        if (inherited > 0) output.WriteLine("        if (Owner is null)\n        {");
        for (int i = 0; i < slots.Length; i++)
        {
            var attr = slots[i].attr;
            string indent = i < inherited ? "            " : "        ";
            if (i != 0 && i != inherited) output.WriteLine($"{indent}r.Require(',');");
            output.WriteLine($"{indent}if (r.Missing(out char token{i})) MarkMissing({i}, {slots.Length}, token{i});");
            output.WriteLine($"{indent}else {Access(i)} = {Read(attr.Type)};");
            if (i + 1 == inherited)
            {
                if (i + 1 < slots.Length) output.WriteLine("            r.Require(',');");
                output.WriteLine("        }");
            }
        }
        output.WriteLine("        r.Require(')');");
        output.WriteLine("    }");
        output.WriteLine("    public override void WriteRecord(ref StepWriter w)");
        output.WriteLine("    {");
        output.WriteLine($"        w.Raw(\"{Keyword(name)}(\"u8);");
        if (entity.Parents.Length > 0)
        {
            foreach (var parent in entity.Parents)
                output.WriteLine($"        if (Owner != null && !Owner.HasPart<{parent}_imp>()) throw new FormatException(\"Missing {Keyword(parent)}\");");
        }
        if (inherited > 0) output.WriteLine("        if (Owner is null)\n        {");
        for (int i = 0; i < slots.Length; i++)
        {
            var attr = slots[i].attr;
            string indent = i < inherited ? "            " : "        ";
            if (i != 0 && i != inherited) output.WriteLine($"{indent}w.Raw(\",\"u8);");
            string field = Access(i);
            output.WriteLine($"{indent}if (!WriteMissing(ref w, {i}))");
            if (PropertyType(attr).EndsWith('?'))
            {
                output.WriteLine($"{indent}{{");
                output.WriteLine($"{indent}    if ({field}.HasValue) {EmitValue(attr.Type, field + ".Value")}");
                output.WriteLine($"{indent}    else w.Raw(\"$\"u8);");
                output.WriteLine($"{indent}}}");
            }
            else output.WriteLine($"{indent}    {EmitValue(attr.Type, field)}");
            if (i + 1 == inherited)
            {
                if (i + 1 < slots.Length) output.WriteLine("            w.Raw(\",\"u8);");
                output.WriteLine("        }");
            }
        }
        output.WriteLine("        w.Raw(\")\"u8);\n    }");
        output.WriteLine("}");
    }

    private readonly Dictionary<string, int> readers = [];

    private string Read(string type)
    {
        if (schema.Entities.ContainsKey(type)) return $"b.Resolve<{Contract(type)}>(r.Reference())";
        if (type == "LOGICAL") return "r.Logical()";
        if (!readers.TryGetValue(type, out var id)) readers.Add(type, id = readers.Count);
        return $"StepObjCreator.Read{id}(ref r, b)";
    }

    private void WriteCreator(string schemaName)
    {
        output.WriteLine("public readonly struct StepObjCreator : IStepSchema");
        output.WriteLine("{");
        output.WriteLine("    public static StepEntity Create(ReadOnlySpan<byte> key)");
        output.WriteLine("    {");
        Dispatch(schema.Entities.Keys, entity => $"new {entity}_imp()", "entity");
        output.WriteLine("    }");
        output.WriteLine("    public static void Bind(int kind, StepEntity entity, ref StepReader r, scoped StepBinding b)");
        output.WriteLine("    {");
        output.WriteLine("        switch (kind)\n        {");
        int kind = 0;
        foreach (var name in schema.Entities.Keys)
            output.WriteLine($"            case {kind++}: (({name}_imp)entity).Bind(ref r, b); break;");
        output.WriteLine("            default: throw new FormatException();\n        }\n    }");

        // Emitting a reader can discover nested element types.
        for (int i = 0; i < readers.Count; i++)
        {
            string type = readers.Keys.ElementAt(i);
            output.WriteLine($"    internal static {TypeName(type)} Read{i}(ref StepReader r, scoped StepBinding b)");
            output.WriteLine("    {");
            WriteReader(type);
            output.WriteLine("    }");
        }
        foreach (var type in schema.Enums.Keys.Concat(schema.Selects.Keys)) WriterId(type);
        for (int i = 0; i < writers.Count; i++)
        {
            string type = writers.Keys.ElementAt(i);
            output.WriteLine($"    internal static void Write{i}(ref StepWriter w, {TypeName(type)} value)");
            output.WriteLine("    {");
            WriteValue(type);
            output.WriteLine("    }");
        }
        foreach (string target in new[] { "System.Buffers.IBufferWriter<byte>", "Stream", "string" })
        {
            output.WriteLine($"    public static void Write({target} target, IReadOnlyList<IStepObj> objects, StepHeader header = null, StepWriteOptions options = default) =>");
            output.WriteLine($"        StepWriter.Write(target, objects, header ?? new StepHeader {{ Schemas = [\"{Keyword(schemaName)}\"] }}, options);");
        }
        output.WriteLine("}");
    }

    private void Dispatch(IEnumerable<string> names, Func<string, string> result, string expected)
    {
        output.WriteLine("        switch (StepReader.Key(key))\n        {");
        foreach (var group in names.GroupBy(name => StepReader.Key(System.Text.Encoding.ASCII.GetBytes(Keyword(name)))))
        {
            output.WriteLine($"            case {group.Key}u:");
            foreach (var name in group)
                output.WriteLine($"                if (System.Text.Ascii.EqualsIgnoreCase(key, \"{Keyword(name)}\"u8)) return {result(name)};");
            output.WriteLine("                break;");
        }
        output.WriteLine($"        }}\n        throw new FormatException(\"Unknown {expected}: \" + System.Text.Encoding.UTF8.GetString(key));");
    }

    private void WriteReader(string type)
    {
        if (type.StartsWith("List<", StringComparison.Ordinal))
        {
            string element = type[5..^1];
            output.WriteLine($$"""
                    r.Require('(');
                    if (r.Take(')')) return [];
                    var items = new StepBuffer<{{TypeName(element)}}>();
                    try
                    {
                        do
                        {
                            if (r.Missing(out char token)) items.AddMissing(token);
                            else items.Add({{Read(element)}});
                        } while (r.Take(','));
                        r.Require(')');
                        return items.ToArray();
                    }
                    finally { items.Dispose(); }
            """);
            return;
        }
        if (schema.Selects.ContainsKey(type))
        {
            var members = Members(type).Where(t => !schema.Entities.ContainsKey(t)).ToArray();
            string reference = $"b.Resolve<{type}>(r.Reference())";
            if (members.Length == 0)
            {
                output.WriteLine($"        return {reference};");
                return;
            }
            output.WriteLine($"        if (r.Peek() == '#') return new {type}Value({reference});");
            output.WriteLine($"        if (!char.IsAsciiLetter(r.Peek())) throw r.Expected(\"typed {Keyword(type)} value\");");
            output.WriteLine("        var key = r.Name();\n        r.Require('(');");
            foreach (var member in members)
            {
                output.WriteLine($"        if (System.Text.Ascii.EqualsIgnoreCase(key, \"{Keyword(member)}\"u8))");
                output.WriteLine("        {");
                output.WriteLine($"            var item = {Read(member)};");
                output.WriteLine("            r.Require(')');");
                output.WriteLine($"            return new {type}Value(item);\n        }}");
            }
            output.WriteLine($"        throw r.Expected(\"member of {Keyword(type)}\");");
            return;
        }

        // Explicit typed values are also legal in non-SELECT slots.
        output.WriteLine($"        bool typed = r.OpenType(\"{Keyword(type)}\"u8);");
        if (schema.Enums.TryGetValue(type, out var values))
        {
            output.WriteLine("        var key = r.EnumName();\n        if (typed) r.Require(')');");
            Dispatch(values, value => $"{type}.{value}", Keyword(type));
            return;
        }
        string expression = schema.Aggregates.TryGetValue(type, out var elementType)
            ? Read($"List<{elementType}>")
            : schema.Scalars[type] switch
            {
                "REAL" or "NUMBER" => "r.Real()",
                "INTEGER" => "r.Integer()",
                "BOOLEAN" => "r.Boolean()",
                "STRING" => "r.Text()",
                "BINARY" => "r.Binary()",
                "LOGICAL" => "r.Logical()",
                _ => throw new NotSupportedException(type)
            };
        output.WriteLine($"        var result = new {type}({expression});");
        output.WriteLine("        if (typed) r.Require(')');\n        return result;");
    }

    private IEnumerable<string> Members(string select)
    {
        var seen = new HashSet<string>();
        var pending = new Stack<string>(schema.Selects[select]);
        while (pending.TryPop(out var member))
        {
            if (!seen.Add(member)) continue;
            if (schema.Selects.TryGetValue(member, out var nested))
                foreach (var child in nested) pending.Push(child);
            else yield return member;
        }
    }

    private bool IsUnion(string type) => schema.Selects.ContainsKey(type) &&
        Members(type).Any(t => !schema.Entities.ContainsKey(t));

    // References and strings share one slot. All primitive numeric payloads
    // (including Int32 and enum values) are exactly representable as doubles.
    private void WriteUnion(string name)
    {
        output.WriteLine($"public readonly struct {name}Value");
        output.WriteLine("{");
        output.WriteLine("    private readonly object reference;");
        output.WriteLine("    private readonly int tag;");
        output.WriteLine($"    public {name} Reference => reference as {name};");
        output.WriteLine($"    public {name}Value({name} item) => reference = item;");
        var members = Members(name).Where(t => !schema.Entities.ContainsKey(t)).ToArray();
        if (members.Any(t => t == "LOGICAL" || schema.Enums.ContainsKey(t) ||
            schema.Scalars.TryGetValue(t, out var p) && p is not ("STRING" or "BINARY")))
            output.WriteLine("    private readonly double number;");
        int tag = 0;
        foreach (var member in members)
        {
            tag++;
            (string store, string load) = schema.Scalars.GetValueOrDefault(member) switch
            {
                "STRING" or "BINARY" => ("reference = item.Value", $"new {member}((string)reference)"),
                "BOOLEAN" => ("number = item.Value ? 1 : 0", $"new {member}(number != 0)"),
                "INTEGER" => ("number = item.Value", $"new {member}((int)number)"),
                "LOGICAL" => ("number = (int)item.Value", $"new {member}((LOGICAL)(int)number)"),
                "REAL" or "NUMBER" => ("number = item.Value", $"new {member}(number)"),
                _ when member == "LOGICAL" => ("number = (int)item", "(LOGICAL)(int)number"),
                _ when schema.Enums.ContainsKey(member) => ("number = (int)item", $"({member})(int)number"),
                _ => ("reference = item", $"({member})reference")
            };
            string suffix = member.TrimStart('@');
            output.WriteLine($"    public {name}Value({member} item) {{ tag = {tag}; {store}; }}");
            output.WriteLine($"    public bool Is_{suffix} => tag == {tag};");
            output.WriteLine($"    public {member} As_{suffix} => Is_{suffix} ? {load} : throw new InvalidOperationException();");
        }
        output.WriteLine("}");
    }

    private readonly Dictionary<string, int> writers = [];

    private int WriterId(string type)
    {
        if (!writers.TryGetValue(type, out int id)) writers.Add(type, id = writers.Count);
        return id;
    }

    private string EmitValue(string type, string value) => schema.Entities.ContainsKey(type)
        ? $"w.Reference({value});"
        : $"StepObjCreator.Write{WriterId(type)}(ref w, {value});";

    private void WriteValue(string type)
    {
        if (type.StartsWith("List<", StringComparison.Ordinal))
        {
            string element = type[5..^1];
            output.WriteLine($$"""
                    if (value == null) { w.Raw("$"u8); return; }
                    w.Raw("("u8);
                    var markers = StepBuffer<{{TypeName(element)}}>.GetMarkers(value);
                    for (int i = 0; i < value.Length; i++)
                    {
                        if (i != 0) w.Raw(","u8);
                        if (markers != null && markers.TryGetValue(i, out char token) &&
                            EqualityComparer<{{TypeName(element)}}>.Default.Equals(value[i], default))
                            w.Raw(token == '*' ? "*"u8 : "$"u8);
                        else {{EmitValue(element, "value[i]")}}
                    }
                    w.Raw(")"u8);
            """);
        }
        else if (schema.Aggregates.TryGetValue(type, out var element))
        {
            output.WriteLine($"        {EmitValue($"List<{element}>", "value?.Items")}");
        }
        else if (schema.Selects.ContainsKey(type))
        {
            foreach (var member in Members(type).Where(t => !schema.Entities.ContainsKey(t)))
            {
                string suffix = member.TrimStart('@');
                output.WriteLine($$"""
                        if (value.Is_{{suffix}})
                        {
                            w.Raw("{{Keyword(member)}}("u8);
                            {{EmitValue(member, $"value.As_{suffix}")}}
                            w.Raw(")"u8);
                            return;
                        }
                """);
            }
            string reference = IsUnion(type) ? "value.Reference" : "value";
            output.WriteLine($"        w.Reference((IStepObj){reference});");
        }
        else if (schema.Enums.TryGetValue(type, out var values))
        {
            output.WriteLine("        if (w.Discovering) return;");
            output.WriteLine("        switch (value)\n        {");
            foreach (var member in values)
                output.WriteLine($"            case {type}.{member}: w.Raw(\".{Keyword(member)}.\"u8); break;");
            output.WriteLine($"            default: throw new FormatException(\"Invalid {type}\");\n        }}");
        }
        else
        {
            string method = (type == "LOGICAL" ? type : schema.Scalars[type]) switch
            {
                "REAL" or "NUMBER" => "Real",
                "INTEGER" => "Integer",
                "STRING" => "Text",
                "BINARY" => "Binary",
                "BOOLEAN" => "Boolean",
                "LOGICAL" => "Logical",
                _ => throw new NotSupportedException(type)
            };
            string arg = type == "LOGICAL" ? "value" : "value.Value";
            output.WriteLine($"        if (!w.Discovering) w.{method}({arg});");
        }
    }
}
