namespace StepCodeDotNet.Base;

public readonly record struct StepCounts(int Instances, int Complex);

public static class StepParser
{
    public static StepDocument Parse(string path) => StepInput.Load<StepDocument>(path, Parse);

    public static StepDocument Parse(ReadOnlySpan<byte> bytes) => new(ReadInstances(bytes));

    private static List<LineExpress> ReadInstances(ReadOnlySpan<byte> bytes)
    {
        var rows = new List<LineExpress>();
        var statements = new Statements(bytes);
        var cache = new SyntaxCache();
        try
        {
            while (statements.Next(out var reader))
                rows.Add(reader.Visit(statements.Original, true, cache, out _));
            return rows;
        }
        finally { statements.Dispose(); }
    }

    public static StepCounts Validate(string path) => StepInput.Load<StepCounts>(path, Validate);

    public static StepCounts Validate(ReadOnlySpan<byte> bytes)
    {
        var statements = new Statements(bytes);
        var cache = new SyntaxCache();
        int count = 0, complex = 0;
        using var ids = new InstanceIndex(bytes.Length);
        try
        {
            while (statements.Next(out var reader))
            {
                reader.Visit(statements.Original, false, cache, out bool composite);
                ids.Add(reader.id, count);
                count++;
                if (composite) complex++;
            }
            return new(count, complex);
        }
        finally { statements.Dispose(); }
    }
}
