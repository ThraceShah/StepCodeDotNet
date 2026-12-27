namespace StepCodeDotNet.Base;

public sealed class StepComplex : IStepObj
{
    public int line_id { get; }
    private readonly StepEntity[] parts;
    public ReadOnlySpan<StepEntity> Parts => parts;

    internal StepComplex(int id, StepEntity[] records)
    {
        line_id = id;
        parts = records;
        foreach (var part in parts) part.Owner = this;
    }

    // Keep the first SELECT/subtype candidate unless an exact declaration wins.
    public bool TryGetPart<T>(out T part) where T : class
    {
        part = null;
        foreach (var candidate in parts)
        {
            if (candidate.Contract == typeof(T))
            {
                part = (T)(object)candidate;
                return true;
            }
            if (part == null && candidate is T match)
            {
                part = match;
                if (typeof(T).IsSealed) return true;
            }
        }
        return part != null;
    }

    public T GetPart<T>() where T : class => TryGetPart<T>(out var part) ? part :
        throw new KeyNotFoundException($"#{line_id} has no part matching {typeof(T).Name}.");

    public bool HasPart<T>() where T : class => TryGetPart<T>(out _);
}
