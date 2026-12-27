namespace StepCodeDotNet.Base;

public sealed class StepComplex : IStepObj
{
    public int line_id { get; }
    public ComplexExpress Expression { get; }
    public IReadOnlyList<StepEntity> Parts { get; }

    internal StepComplex(int id, ComplexExpress expression, StepMaterializer schema)
    {
        line_id = id;
        Expression = expression;
        var parts = new StepEntity[expression.Parts.Count];
        for (int i = 0; i < parts.Length; ++i)
        {
            var part = schema.Create(expression.Parts[i].EntityName);
            part.line_id = id;
            part.Owner = this;
            parts[i] = part;
        }
        Parts = Array.AsReadOnly(parts);
    }

    // Prefer the declaring record over a subtype. SELECTs use first match in file order.
    public bool TryGetPart<T>(out T part)
    {
        foreach (var candidate in Parts)
            if (candidate.Contract == typeof(T) && candidate is T exact)
            {
                part = exact;
                return true;
            }
        foreach (var candidate in Parts)
            if (candidate is T match)
            {
                part = match;
                return true;
            }
        part = default;
        return false;
    }

    public T GetPart<T>() => TryGetPart<T>(out var part) ? part :
        throw new KeyNotFoundException($"#{line_id} has no part matching {typeof(T).Name}.");

    public bool HasPart<T>() => TryGetPart<T>(out _);
}
