namespace StepCodeDotNet.Base;

public interface IStepObj
{
    int line_id { get; }
}

public abstract class StepEntity(Type contract, int kind) : IStepObj
{
    internal Type Contract { get; } = contract;
    public int line_id { get; internal set; }
    public StepComplex Owner { get; internal set; }
    internal int Kind { get; } = kind;
}
