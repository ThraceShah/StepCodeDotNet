namespace StepCodeDotNet.Base;

public sealed class StepComplex : IStepObj
{
    public int line_id { get; }
    private readonly StepEntity[] parts;
    public ReadOnlySpan<StepEntity> Parts => parts;

    public static StepComplex Create(int id, params ReadOnlySpan<StepEntity> records)
    {
        if (id < 0 || records.IsEmpty) throw new ArgumentException("Expected nonnegative id and at least one part.");
        var contracts = new HashSet<Type>();
        foreach (var part in records)
            if (part == null || part.Owner != null || part.line_id != 0 || !contracts.Add(part.Contract))
                throw new ArgumentException("Expected distinct, unattached, unnumbered parts.");
        foreach (var part in records) part.Number = id;
        return new StepComplex(id, records.ToArray());
    }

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
            // A sealed implementation can only match itself. Avoid querying
            // contract metadata on unrelated records in both cases.
            if (candidate is not T match) continue;
            if (typeof(T).IsSealed || candidate.Contract == typeof(T))
            {
                part = match;
                return true;
            }
            part ??= match;
        }
        return part != null;
    }

    public T GetPart<T>() where T : class => TryGetPart<T>(out var part) ? part :
        throw new KeyNotFoundException($"#{line_id} has no part matching {typeof(T).Name}.");

    public bool HasPart<T>() where T : class => TryGetPart<T>(out _);
}
