using Exp2CSharp;

if (args.Length != 2 || !File.Exists(args[0]))
{
    Console.Error.WriteLine("Usage: Exp2CSharp <existing schema file> <output directory>");
    return 2;
}

try
{
    new ExpResolver(Path.GetFullPath(args[0]), Path.GetFullPath(args[1])).Resolve();
    return 0;
}
catch (TypeInitializationException ex) when (ex.InnerException is DllNotFoundException or BadImageFormatException)
{
    Console.Error.WriteLine($"Cannot initialize native EXPRESS on {System.Runtime.InteropServices.RuntimeInformation.RuntimeIdentifier}. {ex.InnerException.Message}");
    return 1;
}
