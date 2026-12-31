namespace ArenaGen;

internal sealed partial class Emitter
{
    // Preserve the base layout for every visitor. Validate the current value through
    // the declaring visitor, including on a Complex whose local parts arrive later.
    private void Constraints()
    {
        Line("public static Redeclaration[] Redeclarations { get; } = [");
        foreach (var ((child, owner, attr), type) in s.Narrow)
            Line($"new(\"{child}\",\"{owner}\",\"{attr}\",\"{type}\"),");
        Line("];");
        Line("public static string Check(StepEntityRef e,ushort kind,bool combination) { switch(kind) {");
        foreach (var t in s.Entities.Keys)
        {
            var lineage = ParentsFirst(t);
            if (!lineage.Any(x => s.Narrow.Keys.Any(k => k.Child == x)) &&
                !lineage.Any(x => s.Abstract.Contains(x) || s.Constraints.Any(c => c.Owner == x))) continue;
            Line($"case {kinds[t]}:");
            foreach (var owner in lineage)
                if (s.Abstract.Contains(owner) || s.Constraints.Any(c => c.Owner == owner) || s.Narrow.Keys.Any(k => k.Child == owner))
                    Line($"if(kind=={kinds[owner]} || !e.IsComplex) {{ var error=Check_{owner}(e,combination); if(error!=null) return error; }}");
            Line("break;");
        }
        Line("default: break; } return null; }");
        foreach (var t in s.Entities.Keys)
        {
            var narrow = s.Narrow.Where(x => x.Key.Child == t).ToArray();
            var rules = s.Constraints.Where(x => x.Owner == t).ToArray();
            if (!s.Abstract.Contains(t) && rules.Length == 0 && narrow.Length == 0) continue;
            Line($"private static string Check_{t}(StepEntityRef e,bool combination) {{ if(combination) {{");
            if (s.Abstract.Contains(t))
            {
                var children = s.Entities.Where(x => x.Value.Parents.Contains(t)).Select(x => $"e.Is<{Visitor(x.Key)}>()");
                Line($"if(!({string.Join(" || ", children.Append("false"))})) return \"abstract {t}\";");
            }
            foreach (var rule in rules)
                Line($"if(!({rule.Expression}).{(rule.Required ? "Satisfied" : "Valid")}) return \"constraint {t}\";");
            Line("} else {");
            foreach (var ((child, owner, attr), type) in narrow)
            {
                var field = ParentsFirst(owner).SelectMany(Local).Single(f => f.Attribute.Name == attr);
                string property = $"e.As<{Visitor(field.Owner)}>()";
                Line($"if({property}.Marker_{attr}==0) {{");
                CheckType(field.Attribute.Type, type, $"{property}.@{attr}", $"{child}.{attr} requires {type}", 0);
                Line("}");
            }
            Line("} return null; }");
        }
    }

    private void CheckType(string original, string type, string value, string message, int depth)
    {
        if (original == type) return;
        if (Element(original) is string element && Element(type) is string target)
        {
            Line($"foreach(var v{depth} in {value}.Span) {{");
            CheckType(element, target, $"v{depth}", message, depth + 1);
            Line("}");
        }
        else if (s.Entities.ContainsKey(original) || s.Selects.ContainsKey(original))
        {
            if (s.Selects.ContainsKey(original)) value += ".Entity";
            if (s.Entities.ContainsKey(type) || s.Selects.ContainsKey(type) || kinds.ContainsKey(type))
                Line($"if(!{value}.Is<{Visitor(type)}>()) return \"{message}\";");
            else if (Element(type) is string narrowed)
            {
                var branch = Members(original).Single(m => Element(m) != null &&
                    s.CollectionKinds.GetValueOrDefault(m) == s.CollectionKinds.GetValueOrDefault(type));
                Line($"if(!{value}.Is<{Visitor(branch)}>()) return \"{message}\";");
                CheckType(branch, type, $"{value}.As<{Visitor(branch)}>().Value", message, depth);
            }
            else throw new FormatException(message);
        }
        else if (TypeOf(original) == "double" && TypeOf(type) == "long")
            Line($"if(Math.Truncate({value})!={value}) return \"{message}\";");
    }
}
