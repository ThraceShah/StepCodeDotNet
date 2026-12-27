using Exp2CSharp;
using System.Diagnostics;

var schema = new Schema();
schema.Scalars["distance"] = "REAL";
schema.Selects["choice"] = ["distance", "item"];
schema.Enums["colour"] = ["red", "green"];
schema.Entities["item"] = new([], [new("number", "INTEGER")]);
schema.Entities["shape"] = new(["item"], [new("next", "item"), new("shade", "colour")]);
schema.Entities["mesh"] = new(["shape"], [new("points", "List<List<REAL>>"), new("link", "choice")]);
schema.Entities["tag"] = new([], [new("target", "choice")]);
for (int i = 0; i < 256; i++)
    schema.Entities[$"feature_{i}"] = new(["mesh"], [new("size", "distance")]);

var dir = Directory.CreateTempSubdirectory("step-bench-");
try
{
    schema.WriteProject("perf", dir.FullName);
    File.Copy(Path.Combine(AppContext.BaseDirectory, "Workload.cs"), Path.Combine(dir.FullName, "Workload.cs"));
    var start = new ProcessStartInfo("dotnet") {
        WorkingDirectory = dir.FullName,
        ArgumentList = { "run", "-c", "Release", "-p:OutputType=Exe", "--", Path.GetFullPath("tests/Corpus/data") }
    };
    using var child = Process.Start(start);
    child.WaitForExit();
    return child.ExitCode;
}
finally { dir.Delete(true); }
