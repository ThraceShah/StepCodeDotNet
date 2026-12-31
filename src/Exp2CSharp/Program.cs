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
catch (Exception ex) when (ex is FormatException or IOException or ArgumentException)
{
    Console.Error.WriteLine($"{args[0]}: {ex.Message}");
    return 1;
}
