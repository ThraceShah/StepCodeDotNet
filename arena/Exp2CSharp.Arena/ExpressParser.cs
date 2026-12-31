namespace ArenaGen;

// Single-schema long forms. Parse the storage declarations used by Part 21.
// WHERE and executable expressions are opaque.
internal sealed class ExpressParser(string source)
{
    private readonly Schema schema = new();
    private Dictionary<string, string> aliases => schema.Aliases;
    private int position;
    private string token = "";

    public static (string Name, Schema Schema) Parse(string text) => new ExpressParser(text).Parse();

    private FormatException Error(string expected) =>
        new($"Line {1 + source.AsSpan(0, position).Count('\n')}: expected {expected}, found '{token}'.");

    private bool At(string value) => source.AsSpan(position).StartsWith(value, StringComparison.Ordinal);

    private void Next()
    {
        while (position < source.Length)
        {
            int start = position;
            char c = source[position++];
            if (char.IsWhiteSpace(c)) continue;
            if (c == '-' && At("-"))
            {
                while (position < source.Length && source[position] is not ('\r' or '\n')) position++;
                continue;
            }
            if (c == '(' && At("*"))
            {
                position++;
                int depth = 1;
                while (depth > 0)
                {
                    if (position == source.Length) throw Error("*)");
                    if (At("(*")) { depth++; position += 2; }
                    else if (At("*)")) { depth--; position += 2; }
                    else position++;
                }
                continue;
            }
            if (c is '\'' or '"')
            {
                while (true)
                {
                    int end = source.IndexOf(c, position);
                    if (end < 0) throw Error("closing quote");
                    position = end + 1;
                    if (position == source.Length || source[position] != c) break;
                    position++;
                }
                token = "<literal>";
                return;
            }
            if (char.IsAsciiLetterOrDigit(c))
                while (position < source.Length && (char.IsAsciiLetterOrDigit(source[position]) || source[position] == '_'))
                    position++;
            token = source[start..position].ToLowerInvariant();
            return;
        }
        token = "";
    }

    private bool Take(string value)
    {
        if (token != value) return false;
        Next();
        return true;
    }

    private void Require(string value)
    {
        if (!Take(value)) throw Error(value);
    }

    private void Through(string end)
    {
        while (!Take(end))
        {
            if (token.Length == 0) throw Error(end);
            Next();
        }
    }

    // Verbatim C# names cover keywords such as class, event and operator.
    private string Identifier()
    {
        if (token.Length == 0 || !char.IsAsciiLetter(token[0])) throw Error("identifier");
        var name = token;
        Next();
        return name;
    }

    private string[] Names()
    {
        Require("(");
        List<string> names = [];
        do names.Add(Identifier()); while (Take(","));
        Require(")");
        return names.ToArray();
    }

    private (string, Schema) Parse()
    {
        Next();
        Require("schema");
        string name = Identifier();
        Require(";");
        while (!Take("end_schema"))
        {
            if (Take("entity")) Entity();
            else if (Take("type")) TypeDeclaration();
            else if (Take("subtype_constraint")) SubtypeConstraint();
            else if (token is "function" or "rule" or "procedure" or "constant")
            {
                string start = token, end = "end_" + token;
                int depth = 0;
                do
                {
                    if (token == "") throw Error(end);
                    if (token == start) depth++;
                    if (token == end) depth--;
                    Next();
                } while (depth != 0);
            }
            else throw Error("declaration or END_SCHEMA");
            Require(";");
        }
        Require(";");
        if (token != "") throw Error("end of file");

        foreach (var (alias, target) in aliases)
        {
            string type = target;
            for (int i = 0; aliases.TryGetValue(type, out var next); i++)
            {
                if (i >= aliases.Count) throw Error($"acyclic definition of {alias}");
                type = next;
            }
            if (schema.Enums.TryGetValue(type, out var values)) schema.Enums.Add(alias, values);
            else if (schema.Selects.TryGetValue(type, out var members)) schema.Selects.Add(alias, members);
            else if (schema.Aggregates.TryGetValue(type, out var element)) schema.Aggregates.Add(alias, element);
            else if (type == "LOGICAL" || schema.Scalars.ContainsKey(type)) schema.Scalars.Add(alias, type);
            else throw Error($"defined type for {alias} ({type})");
        }
        ValidateTypes();
        return (name, schema);
    }

    // Resolve forward references before opening any output files. Only direct
    // inheritance must be acyclic. References through attribute values may cycle.
    private void ValidateTypes()
    {
        var known = new HashSet<string> { "LOGICAL" };
        foreach (var name in schema.Entities.Keys.Concat(schema.Enums.Keys).Concat(schema.Selects.Keys)
            .Concat(schema.Scalars.Keys).Concat(schema.Aggregates.Keys))
            if (!known.Add(name)) throw new FormatException($"Duplicate declaration {name}.");

        foreach (var type in schema.Entities.Values.SelectMany(e => e.Attributes.Select(a => a.Type))
            .Concat(schema.Aggregates.Values).Concat(schema.Selects.Values.SelectMany(s => s)))
        {
            string item = type;
            while (item.StartsWith("List<", StringComparison.Ordinal)) item = item[5..^1];
            if (!known.Contains(item)) throw new FormatException($"Undefined type {item}.");
        }

        var visiting = new HashSet<string>();
        var done = new HashSet<string>();
        foreach (var type in schema.Entities.Keys.Concat(schema.Selects.Keys)) Visit(type);

        void Visit(string type)
        {
            if (done.Contains(type)) return;
            if (!visiting.Add(type)) throw new FormatException($"Cyclic inheritance at {type}.");
            if (schema.Entities.TryGetValue(type, out var entity))
                foreach (var parent in entity.Parents)
                {
                    if (!schema.Entities.ContainsKey(parent)) throw new FormatException($"Unknown parent {parent}.");
                    Visit(parent);
                }
            else
                foreach (var member in schema.Selects[type])
                    if (schema.Selects.ContainsKey(member)) Visit(member);
            visiting.Remove(type);
            done.Add(type);
        }
    }

    private void TypeDeclaration()
    {
        var name = Identifier();
        Require("=");
        if (Take("select")) schema.Selects.Add(name, Names());
        else if (Take("enumeration"))
        {
            Require("of");
            schema.Enums.Add(name, Names());
        }
        else
        {
            if (token is "list" or "set" or "array" or "bag") schema.CollectionKinds[name] = token;
            string type = DataType();
            if (type.StartsWith("List<", StringComparison.Ordinal)) schema.Aggregates.Add(name, type[5..^1]);
            else aliases.Add(name, type);
        }
        Require(";");
        Through("end_type");
    }

    private string DataType()
    {
        if (token is "array" or "set" or "bag" or "list")
        {
            Next();
            if (Take("[")) Through("]");
            Require("of");
            Take("optional");
            Take("unique");
            return $"List<{DataType()}>";
        }
        if (token is not ("string" or "binary" or "real" or "integer" or "logical" or "boolean" or "number"))
            return Identifier();
        var primitive = token.ToUpperInvariant();
        Next();
        if (Take("(")) Through(")");
        Take("fixed");
        return primitive;
    }

    private void SubtypeConstraint()
    {
        Identifier();
        Require("for");
        string owner = Identifier();
        Require(";");
        while (!Take("end_subtype_constraint"))
        {
            if (Take("abstract")) { Require("supertype"); schema.Abstract.Add(owner); }
            else if (Take("total_over"))
                schema.Constraints.Add((owner, "(" + string.Join("|", Names().Select(Term)) + ")", true));
            else schema.Constraints.Add((owner, Expression(), false));
            Require(";");
        }
    }

    private static string Term(string name) => $"new Combination(e.Is<{char.ToUpperInvariant(name[0]) + name[1..]}Visitor>())";

    private string Expression()
    {
        var left = Conjunction();
        while (Take("andor")) left = $"({left}|{Conjunction()})";
        return left;
    }

    private string Conjunction()
    {
        var left = Factor();
        while (Take("and")) left = $"({left}&{Factor()})";
        return left;
    }

    private string Factor()
    {
        if (Take("oneof"))
        {
            Require("(");
            var first = Expression();
            while (Take(",")) first = $"({first}^{Expression()})";
            Require(")");
            return first;
        }
        if (!Take("(")) return Term(Identifier());
        var inner = Expression();
        Require(")");
        return inner;
    }

    private void Entity()
    {
        string name = Identifier();
        string[] parents = [];
        while (!Take(";"))
        {
            if (Take("abstract")) schema.Abstract.Add(name);
            else if (Take("supertype"))
            {
                if (Take("of")) schema.Constraints.Add((name, Expression(), false));
            }
            else if (Take("subtype"))
            {
                Require("of");
                parents = Names();
            }
            else if (token == "") throw Error(";");
            else Next();
        }
        List<AttributeDef> attributes = [];
        while (token is not ("derive" or "inverse" or "unique" or "where" or "end_entity"))
        {
            // A qualified redeclaration narrows an existing inherited slot.
            bool redeclared = Take("self");
            string owner = null;
            if (redeclared)
            {
                Require("\\");
                owner = Identifier();
                Require(".");
            }
            List<string> names = [];
            do names.Add(Identifier()); while (Take(","));
            Require(":");
            bool optional = Take("optional");
            var type = DataType();
            Require(";");
            if (redeclared) schema.Narrow.Add((name, owner, names.Single()), type);
            else
                foreach (var attribute in names) attributes.Add(new(attribute, type, optional));
        }
        if (Take("derive"))
            while (token is not ("inverse" or "unique" or "where" or "end_entity")) Through(";");
        if (Take("inverse"))
            while (token is not ("unique" or "where" or "end_entity"))
            {
                string inverse = Identifier();
                Require(":");
                string from = DataType();
                if (from.StartsWith("List<")) from = from[5..^1];
                Require("for");
                string attribute = Identifier();
                if (Take(".")) attribute = Identifier();
                Require(";");
                schema.Inverses.Add((name, inverse, from, attribute));
            }
        Through("end_entity");
        schema.Entities.Add(name, new(parents, attributes.ToArray()));
    }
}
