namespace StepCodeDotNet.Base;

public interface IExpress;
public record StringExpress(string Value) : IExpress;
public record IntegerExpress(int Value) : IExpress;
public record RealExpress(double Value) : IExpress;
public record BooleanExpress(bool Value) : IExpress;
public record EnumExpress(string Value) : IExpress;
public record EntityExpress(string EntityName, IExpress[] Args) : IExpress;
public record AsteriskExpress : IExpress;
public record ListExpress(IExpress[] ExpressList) : IExpress;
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
    private readonly LineExpress[] dense;
    private readonly Dictionary<int, LineExpress> sparse;

    public StepHeader Header { get; }

    public StepDocument(IEnumerable<LineExpress> lines, StepHeader header = null)
        : this(lines.ToList(), header ?? new()) { }

    internal StepDocument(List<LineExpress> instances, StepHeader header)
    {
        Header = header;
        Instances = instances.AsReadOnly();
        dense = new LineExpress[instances.Count + 1];
        foreach (var line in instances)
        {
            int id = line.LineNumber;
            if (id < 0) throw new FormatException($"Negative instance #{id}.");
            if (id < dense.Length)
            {
                if (dense[id] == null)
                {
                    dense[id] = line;
                    continue;
                }
            }
            else if ((sparse ??= []).TryAdd(id, line)) continue;
            throw new FormatException($"Duplicate instance #{id}.");
        }
    }

    public IReadOnlyList<LineExpress> Instances { get; }
    public LineExpress this[int id] => Find(id) ?? throw new KeyNotFoundException($"No instance #{id}.");
    private LineExpress Find(int id) => (uint)id < dense.Length ? dense[id] : sparse?.GetValueOrDefault(id);
    public bool TryResolve(RefExpress reference, out LineExpress target) =>
        (target = Find(reference.RefLineNumber)) != null;
}
