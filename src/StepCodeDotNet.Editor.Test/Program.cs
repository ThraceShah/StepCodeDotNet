using StepCodeDotNet.Base;

if (args.Length != 1)
{
    Console.Error.WriteLine("Usage: StepCodeDotNet.Editor.Test <file.step>");
    return 1;
}

var document = StepParser.Parse(args[0]);
Console.WriteLine($"{document.Instances.Count} instances, {document.Instances.Count(x => x.IsComplex)} complex");
return 0;
