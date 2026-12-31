namespace ArenaGen;

internal sealed partial class Emitter
{
    private static uint Key(string name)
    {
        uint hash = 2166136261;
        foreach (char c in name) hash = unchecked((hash ^ (uint)(c | 32)) * 16777619);
        return hash;
    }

    private void SchemaCode(string name)
    {
        Line("public sealed unsafe class Model : ISchema {");
        Constraints();
        string extensions = s.Extensions.Count == 0 ? "false" : "kind is " + string.Join(" or ", s.Extensions.Select(x => kinds[x]));
        Line($"public static bool IsExtension(ushort kind) => {extensions};");
        Line("public static InverseAttribute[] Inverses { get; } = [");
        foreach (var x in s.Inverses)
            Line($"new(\"{x.Owner}\",\"{x.Name}\",\"{x.Source}\",\"{x.Attribute}\",{Visitor(x.Owner)}.Matches,{Visitor(x.Source)}.Matches),");
        Line("];");
        Line($"public static ushort Id {{ get; }}=StepRawHeader.RegisterSchema(); public static ReadOnlySpan<byte> Name=>{Token(name)};");
        Line("public static StepEntityRef Allocate(StepArena a,int id,ReadOnlySpan<byte> name,bool local) { switch(StepReader.Key(name)) {");
        // Local layouts never bind directly as flat roots. Reserve schema id zero for them.
        foreach (var t in s.Entities.Keys)
        {
            Line($"case {Key(t)}u when Ascii.EqualsIgnoreCase(name,{Token(t)}):");
            Line($"if(local) {{ var p=a.Alloc<{t}_local_imp>(); p->Header=StepRawHeader.Create(id,{kinds[t]},0); return new(p); }} else {{ var p=a.Alloc<{t}_imp>(); p->Header=StepRawHeader.Create(id,{kinds[t]},Id); return new(p); }}");
        }
        Line("default: throw new FormatException(Encoding.UTF8.GetString(name)); } }");

        Line("public static void Read(ref StepReader r,StepEntityRef root,StepEntityRef p) { r.Name(); r.Require('('); switch(p.Kind) {");
        foreach (var t in s.Entities.Keys)
            Line($"case {kinds[t]}: Read_{t}(ref r,root,p); break;");
        Line("default: throw r.Expected(\"entity\"); } r.Require(')'); }");
        Line("public static void Write(ref StepWriter w,StepEntityRef p,bool local) { switch(p.Kind) {");
        foreach (var t in s.Entities.Keys)
            Line($"case {kinds[t]}: Write_{t}(ref w,p,local); break;");
        Line("default: throw new InvalidOperationException(); } }");

        foreach (var t in s.Entities.Keys)
        {
            Line($"private static void Read_{t}(ref StepReader r,StepEntityRef root,StepEntityRef p) {{ if(root.IsComplex) {{");
            foreach (var parent in s.Entities[t].Parents)
                Line($"if(root.FindLocal({kinds[parent]})==null) throw r.Expected(\"{parent}\");");
            Record(t, true, true);
            Line("} else {");
            Record(t, false, true);
            Line("} }");
            Line($"private static void Write_{t}(ref StepWriter w,StepEntityRef p,bool local) {{ w.Raw({Token(t + "(")}); if(local) {{");
            Record(t, true, false);
            Line("} else {");
            Record(t, false, false);
            Line("} w.Raw(\")\"u8); }");
        }
        foreach (var (t, i) in codecs) ValueCodec(t, i);
        Line("}");
    }

    private void Record(string t, bool local, bool read)
    {
        Line($"var item=({t}_{(local ? "local_" : "")}imp*)p.Raw;");
        int i = 0;
        foreach (var f in local ? Local(t) : ParentsFirst(t).SelectMany(Local))
        {
            if (!read) Line($"w.Field=\"{f.Attribute.Name}\";");
            string slot = "item->" + f.Key;
            int c = Codec(f.Attribute.Type);
            if (i++ > 0) Line(read ? "r.Require(',');" : "w.Raw(\",\"u8);");
            if (read)
                Line($"if(r.Missing(out var m{i})) {slot}.Marker=(byte)m{i}; else {slot}.Value=R{c}(ref r);");
            else
                Line($"if({slot}.Marker!=0) w.Marker({slot}.Marker); else W{c}(ref w,{slot}.Value);");
        }
    }

    private void ValueCodec(string t, int i)
    {
        string type = TypeOf(t);
        Line($"private static {type} R{i}(ref StepReader r) {{");
        if (Element(t) is string element)
        {
            Line($"var a=r.Arena.Array<{TypeOf(element)}>(r.OpenArray());");
            Line("for(int j=0;j<a.Length;j++) { if(j!=0) r.Require(',');");
            if (s.Entities.ContainsKey(element) || s.Selects.ContainsKey(element))
                Line($"if(r.Compatible && r.Take('$')) {{ r.Notice(ResolutionKind.MissingElement,\"{element}\"); continue; }}");
            Line($"a[j]=R{Codec(element)}(ref r); }} r.Require(')'); return a;");
        }
        else if (s.Enums.TryGetValue(t, out var values))
        {
            Line("var name=r.EnumName();");
            foreach (var value in values) Line($"if(Ascii.EqualsIgnoreCase(name,{Token(value)})) return {type}.@{value};");
            Line("throw r.Expected(\"enumeration\");");
        }
        else if (s.Entities.ContainsKey(t)) Line($"return r.Entity<{Visitor(t)}>();");
        else if (s.Selects.ContainsKey(t))
        {
            Line($"if(r.Peek()=='#') return new(r.Entity<{type}>(),r.Compatible);");
            foreach (var m in Members(t).Where(m => !s.Entities.ContainsKey(m)))
            {
                string guard = Element(m) != null ? "r.Peek()=='('" :
                    s.Enums.ContainsKey(m) ? "(" + string.Join(" || ", s.Enums[m].Select(x => $"r.IsEnum({Token(x)})")) + ")" :
                    Primitive(m) switch
                    {
                        "Real" => "r.Peek() is '+' or '-' or >= '0' and <= '9'",
                        "Integer" => "r.IsInteger()",
                        "Text" => "r.Peek()==39",
                        "Binary" => "r.Peek()==34",
                        _ => "r.Peek()=='.'"
                    };
                if (t == "measure_value" && Element(m) == null && !s.Enums.ContainsKey(m)
                    && Primitive(m) == "Real" && Members(t).Count() > 1)
                {
                    if (!m.EndsWith("_measure")) continue;
                    string unit = m[..^8] + "_unit";
                    if (!s.Entities.ContainsKey(unit)) continue;
                    guard = $"({guard}) && r.FollowedByUnit<{Visitor(unit)}>()";
                }
                Line($"if(r.Compatible && ({guard})) {{ var tag=r.Arena.Make<{Visitor(m)}>(); tag.Value=R{Codec(m)}(ref r); r.Notice(ResolutionKind.InferredSelect,\"{m}\"); return new(tag); }}");
            }
            Line("var name=r.Name(); r.Require('(');");
            foreach (var m in Members(t).Where(m => !s.Entities.ContainsKey(m)))
                Line($"if(Ascii.EqualsIgnoreCase(name,{Token(m)})) {{ var tag=r.Arena.Make<{Visitor(m)}>(); tag.Value=R{Codec(m)}(ref r); r.Require(')'); return new(tag); }}");
            Line("throw r.Expected(\"SELECT tag\");");
        }
        else if (s.Aliases.TryGetValue(t, out var alias) && !s.Scalars.ContainsValue(alias))
            Line($"if(r.Compatible && r.OpenType({Token(alias)})) {{ r.Notice(ResolutionKind.Alias,\"{alias}\"); var v=r.{Primitive(t)}(); r.Require(')'); return v; }} return r.{Primitive(t)}();");
        else Line($"return r.{Primitive(t)}();");
        Line("}");

        Line($"private static void W{i}(ref StepWriter w,{type} x) {{");
        if (Element(t) is string item)
        {
            Line("w.Raw(\"(\"u8); for(int j=0;j<x.Length;j++) { if(j!=0) w.Raw(\",\"u8);");
            if (s.Entities.ContainsKey(item) || s.Selects.ContainsKey(item))
                Line("if(w.Compatible && x[j].Raw==null) { w.Raw(\"$\"u8); continue; }");
            Line($"W{Codec(item)}(ref w,x[j]); }} w.Raw(\")\"u8);");
        }
        else if (s.Enums.TryGetValue(t, out var values))
        {
            Line("switch(x) {");
            foreach (var value in values) Line($"case {type}.@{value}: w.Raw({Token("." + value + ".")}); break;");
            Line("default: throw new InvalidOperationException(); }");
        }
        else if (s.Entities.ContainsKey(t))
            Line($"if(!w.Compatible && !x.Is<{Visitor(t)}>()) throw new InvalidOperationException(); w.Reference(x);");
        else if (s.Selects.ContainsKey(t))
        {
            foreach (var m in Members(t).Where(m => !s.Entities.ContainsKey(m)))
                Line($"if(x.Entity.Kind=={kinds[m]}) {{ w.Raw({Token(m + "(")}); W{Codec(m)}(ref w,x.As<{Visitor(m)}>().Value); w.Raw(\")\"u8); return; }}");
            Line($"if(!w.Compatible && !{type}.Matches(x.Entity)) throw new InvalidOperationException(); w.Reference(x.Entity);");
        }
        else Line($"w.{Primitive(t)}(x);");
        Line("}");
    }

    private string Primitive(string t) => s.Scalars.GetValueOrDefault(t, t) switch
    {
        "REAL" or "NUMBER" => "Real",
        "INTEGER" => "Integer",
        "STRING" => "Text",
        "LOGICAL" => "Logical",
        "BOOLEAN" => "Boolean",
        "BINARY" => "Binary",
        _ => throw new FormatException(t)
    };
}
