using StepCodeDotNet.Base;

namespace Exp2CSharp;

internal record AttributeDef(string Name, string Type, bool Optional = false);
internal record EntityDef(string[] Parents, AttributeDef[] Attributes);

// Managed boundary. All EXPRESS names are collected before emitting inheritance or SELECTs.
internal sealed class Schema
{
    public Dictionary<string, EntityDef> Entities { get; } = [];
    public Dictionary<string, string[]> Selects { get; } = [];
    public Dictionary<string, string[]> Enums { get; } = [];
    public Dictionary<string, string> Aggregates { get; } = [];
    public Dictionary<string, string> Scalars { get; } = new()
    {
        ["INTEGER"] = "INTEGER", ["REAL"] = "REAL", ["NUMBER"] = "NUMBER",
        ["STRING"] = "STRING", ["BOOLEAN"] = "BOOLEAN", ["BINARY"] = "BINARY"
    };

    public void WriteProject(string name, string directory)
    {
        Directory.CreateDirectory(directory);
        File.WriteAllText(Path.Combine(directory, $"{name}.csproj"), ExpResolver.CSPROJ);
        File.Copy(typeof(IStepObj).Assembly.Location, Path.Combine(directory, "StepCodeDotNet.Base.dll"), true);
        using var writer = File.CreateText(Path.Combine(directory, "Schema.g.cs"));
        new SchemaEmitter(this, writer).Write(name);
    }
}
