namespace StepCodeDotNet.Base;

public readonly record struct StepCounts(int Instances, int Complex);

public class StepParser(IStepObjCreator creator)
{
    public IStepObj[] Resolve(string path) => creator.CreateStepObjs(StepInput.Load(path, ReadInstances));

    public static StepDocument Parse(string path) => StepInput.Load<StepDocument>(path, Parse);

    public static StepDocument Parse(ReadOnlySpan<byte> bytes) => new(ReadInstances(bytes));

    private static List<LineExpress> ReadInstances(ReadOnlySpan<byte> bytes)
    {
        var rows = new List<LineExpress>();
        var statements = new Statements(bytes);
        try
        {
            while (statements.Next(out var reader))
                rows.Add(reader.Visit(statements.Original, true, out _));
            return rows;
        }
        finally { statements.Dispose(); }
    }

    public static StepCounts Validate(string path) => StepInput.Load<StepCounts>(path, Validate);

    public static StepCounts Validate(ReadOnlySpan<byte> bytes)
    {
        var statements = new Statements(bytes);
        int count = 0, complex = 0;
        using var ids = new InstanceIndex(bytes.Length);
        try
        {
            while (statements.Next(out var reader))
            {
                reader.Visit(statements.Original, false, out bool composite);
                ids.Add(reader.id, count);
                count++;
                if (composite) complex++;
            }
            return new(count, complex);
        }
        finally { statements.Dispose(); }
    }
}
