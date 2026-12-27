namespace StepCodeDotNet.Base;

public interface IStepObj
{
    int line_id { get; }
}

public abstract class StepEntity(Type contract) : IStepObj
{
    internal Type Contract { get; } = contract;
    public int line_id { get; internal set; }
    public StepComplex Owner { get; internal set; }
    public abstract void Bind(EntityExpress record, StepBinding binding);

    protected void RequireArity(EntityExpress record, int count)
    {
        if (record.Args.Count != count)
            throw new FormatException($"#{line_id} {record.EntityName} expects {count} arguments, got {record.Args.Count}.");
    }
}
