using ArenaGen;

if (args.Length != 2) throw new ArgumentException("Expected input.exp output.g.cs");
var (name, schema) = ExpressParser.Parse(File.ReadAllText(args[0]));
using var output = File.CreateText(args[1]);
new Emitter(schema, output).Generate(name);
