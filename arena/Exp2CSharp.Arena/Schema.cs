namespace ArenaGen;

internal record AttributeDef(string Name, string Type, bool Optional = false);
internal record EntityDef(string[] Parents, AttributeDef[] Attributes);

// Managed boundary. All EXPRESS names are collected before emitting inheritance or SELECTs.
internal sealed class Schema
{
    public Dictionary<string, string> CollectionKinds { get; } = [];
    public HashSet<string> Extensions { get; } = [];
    public HashSet<string> Abstract { get; } = [];
    public List<(string Owner, string Expression, bool Required)> Constraints { get; } = [];
    public Dictionary<string, string> Aliases { get; } = [];
    public List<(string Owner, string Name, string Source, string Attribute)> Inverses { get; } = [];
    public Dictionary<(string Child, string Owner, string Attribute), string> Narrow { get; } = [];
    public Dictionary<string, EntityDef> Entities { get; } = [];
    public Dictionary<string, string[]> Selects { get; } = [];
    public Dictionary<string, string[]> Enums { get; } = [];
    public Dictionary<string, string> Aggregates { get; } = [];
    public Dictionary<string, string> Scalars { get; } = new()
    {
        ["INTEGER"] = "INTEGER", ["REAL"] = "REAL", ["NUMBER"] = "NUMBER",
        ["STRING"] = "STRING", ["BOOLEAN"] = "BOOLEAN", ["BINARY"] = "BINARY"
    };

}
