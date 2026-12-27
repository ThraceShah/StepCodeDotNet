namespace StepCodeDotNet.Base;

public abstract class StepComplex : IStepObj
{
    private Dictionary<int, IStepObj> references;
    public int line_id { get; set; }
    public ComplexExpress Expression { get; private set; }
    public IReadOnlyList<EntityExpress> Parts => Expression.Parts;
    public bool TryGetPart(string name, out EntityExpress part) => Expression.TryGetPart(name, out part);
    public bool TryResolve(RefExpress reference, out IStepObj target) =>
        references.TryGetValue(reference.RefLineNumber, out target);

    public void Init(IExpress expression, Dictionary<int, IStepObj> refMap)
    {
        Expression = (ComplexExpress)expression;
        references = refMap;
    }
}
