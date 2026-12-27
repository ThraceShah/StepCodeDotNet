namespace StepCodeDotNet.Base;

public interface IExpress;
public record StringExpress(string Value) : IExpress;
public record IntegerExpress(int Value) : IExpress;
public record RealExpress(double Value) : IExpress;
public record BooleanExpress(bool Value) : IExpress;
public record EnumExpress(string Value) : IExpress;
public record EntityExpress(string EntityName, List<IExpress> Args) : IExpress;
public record AsteriskExpress : IExpress;
public record ListExpress(List<IExpress> ExpressList) : IExpress;
public record RefExpress(int RefLineNumber) : IExpress;
public record DollarExpress : IExpress;
/// <summary>Hexadecimal content between the quotes, including the unused-bit count.</summary>
public record BinaryExpress(string Value) : IExpress;

public record LineExpress(int LineNumber, IExpress Body) : IExpress
{
    public bool IsComplex => Body is ComplexExpress;
}

/// <summary>Ordered partial records and the original instance text from # through ;.
/// SourceText is a snapshot and does not reflect later changes to arguments.</summary>
public sealed record ComplexExpress(IReadOnlyList<EntityExpress> Parts, string SourceText) : IExpress
{
    public bool TryGetPart(string name, out EntityExpress part)
    {
        for (int i = 0; i < Parts.Count; i++)
        {
            if (string.Equals(Parts[i].EntityName, name, StringComparison.OrdinalIgnoreCase))
            {
                part = Parts[i];
                return true;
            }
        }
        part = null;
        return false;
    }
}

public sealed class StepDocument
{
    private readonly Dictionary<int, LineExpress> byId;

    internal StepDocument(List<LineExpress> instances)
    {
        Instances = instances.AsReadOnly();
        byId = new(instances.Count);
        foreach (var line in instances)
            if (!byId.TryAdd(line.LineNumber, line))
                throw new FormatException($"Duplicate instance #{line.LineNumber}.");
    }

    public IReadOnlyList<LineExpress> Instances { get; }
    public LineExpress this[int id] => byId[id];
    public bool TryResolve(RefExpress reference, out LineExpress target) =>
        byId.TryGetValue(reference.RefLineNumber, out target);
}
