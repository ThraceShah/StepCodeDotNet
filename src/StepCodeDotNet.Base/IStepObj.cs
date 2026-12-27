namespace StepCodeDotNet.Base;

public interface IStepObj
{
    int line_id { get; }
}

public abstract class StepEntity(int kind) : IStepObj
{
    protected internal abstract Type Contract { get; }
    internal int Number;
    public int line_id { get => Number; init => Number = value; }
    public StepComplex Owner { get; internal set; }
    internal int Kind { get; } = kind;
    public abstract void WriteRecord(ref StepWriter writer);

    private byte[] missing;
    protected void MarkMissing(int slot, int count, char token) => (missing ??= new byte[count])[slot] = (byte)token;
    protected void ClearMissing(int slot)
    {
        if (missing != null) missing[slot] = 0;
    }
    protected bool WriteMissing(ref StepWriter writer, int slot)
    {
        if (missing == null || missing[slot] == 0) return false;
        writer.Raw(missing[slot] == '*' ? "*"u8 : "$"u8);
        return true;
    }
}
