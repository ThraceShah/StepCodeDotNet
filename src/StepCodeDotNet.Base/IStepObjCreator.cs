namespace StepCodeDotNet.Base;
public interface IStepObjCreator
{
    IStepObj[] CreateStepObjs(List<LineExpress> lineExpresses);
}
