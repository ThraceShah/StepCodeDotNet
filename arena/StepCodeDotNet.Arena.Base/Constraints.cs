namespace StepCodeDotNet.Arena;

public sealed record Redeclaration(string Child, string Owner, string Attribute, string Type);

// An inactive branch is legal unless TOTAL_OVER requires it. Invalid nested
// combinations must remain invalid even under an outer ANDOR.
public readonly record struct Combination(bool Present, bool Valid = true)
{
    public bool Satisfied => Present && Valid;
    public static Combination operator &(Combination x, Combination y) =>
        new(x.Present && y.Present, x.Valid && y.Valid && x.Present == y.Present);
    public static Combination operator |(Combination x, Combination y) =>
        new(x.Present || y.Present, x.Valid && y.Valid);
    public static Combination operator ^(Combination x, Combination y) =>
        new(x.Present || y.Present, x.Valid && y.Valid && !(x.Present && y.Present));
}

public static unsafe partial class Part21<S> where S : ISchema
{
    public static string CombinationError(StepEntityRef entity)
    {
        if (entity.SchemaId != S.Id) return "Wrong schema";
        return Check(entity, true);
    }

    private static string Check(StepEntityRef entity, bool combination)
    {
        if (!entity.IsComplex) return S.Check(entity, entity.Kind, combination);
        foreach (var part in entity.Parts.Span)
            if (S.Check(entity, part.Kind, combination) is string error) return error;
        return null;
    }
}
