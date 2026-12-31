"""Generate four audited schemas in an external directory and exercise both modes."""
import csv
import hashlib
import json
from pathlib import Path
import re
import subprocess
import sys

HERE = Path(__file__).resolve().parent
ARENA = HERE.parent
sys.path.insert(0, str(ARENA.parent / "tests/Corpus/audit"))
import audit

out = Path(sys.argv[1]).resolve()
out.mkdir(parents=True)
cache = Path.home() / ".cache/stepcode-coverage"
definitions = audit.schemas(cache)
pins = json.loads((audit.HERE / "schemas.json").read_text())
manifest = json.loads((audit.DATA / "manifest.json").read_text())
if len(manifest) != 404:
    raise ValueError("expected 404 files")
for row in manifest:
    if hashlib.sha256((audit.DATA / row["file"]).read_bytes()).hexdigest() != row["sha256"]:
        raise ValueError(row["file"])
gen = ARENA / "Exp2CSharp.Arena"
base = ARENA / "StepCodeDotNet.Arena.Base/StepCodeDotNet.Arena.Base.csproj"
subprocess.run(["dotnet", "build", gen, "-c", "Release", "-warnaserror"], check=True)
with (out / "models.tsv").open("x") as stream:
    writer = csv.writer(stream, delimiter="\t", lineterminator="\n")
    writer.writerow(["ap", "group", "file", "mode", "stage", "opaque", "extensions", "shortNames", "relaxed", "inferred", "narrowing", "missing", "aliases", "complex", "violations", "error"])
    for ap, spec in definitions.items():
        d = out / ap
        d.mkdir()
        exp = cache / Path(pins[ap]["path"]).name
        src = d / "Schema.g.cs"
        subprocess.run(["dotnet", gen / "bin/Release/net10.0/Exp2CSharp.Arena.dll", exp, src], check=True)
        code = src.read_text()
        for key, pattern in [
            ("entities", r"internal struct (\w+)_local_imp "),
            ("select", r"public readonly unsafe struct (\w+)Visitor : IVisitor"),
            ("enumeration", r"public enum (\w+) "),
        ]:
            actual = {n.upper() for n in re.findall(pattern, code)}
            expected = set(spec[key])
            if key == "entities":
                additions = {"AP214": {"PRODUCT_TYPE", "DESIGN_CONTEXT", "MECHANICAL_CONTEXT"},
                             "AP203e2": {"PRODUCT_CATEGORY_RELATIONSHIP"}}.get(ap, set())
                if actual - expected != additions:
                    raise ValueError((ap, actual - expected))
                actual -= additions
            if expected - actual or (key == "entities" and actual != expected):
                raise ValueError((key, expected ^ actual))
            print(ap, key, len(expected), flush=True)
        (d / "Program.cs").write_text((HERE / "Program.cs").read_text().replace("Generated.schema", "Generated." + spec["schema"].lower()))
        (d / "Check.csproj").write_text(f'''<Project Sdk="Microsoft.NET.Sdk">
<PropertyGroup><TargetFramework>net10.0</TargetFramework><OutputType>Exe</OutputType>
<AllowUnsafeBlocks>true</AllowUnsafeBlocks><ImplicitUsings>enable</ImplicitUsings></PropertyGroup>
<ItemGroup><ProjectReference Include="{base}" /></ItemGroup></Project>''')
        subprocess.run(["dotnet", "build", d, "-c", "Release", "-warnaserror"], check=True)
        rows = [r for r in manifest if audit.version(r, definitions) == ap]
        result = subprocess.check_output(["dotnet", d / "bin/Release/net10.0/Check.dll", ap,
                                          *(audit.DATA / r["file"] for r in rows)], text=True)
        for row, line in zip(rows * 2, result.splitlines(), strict=True):
            group = "dodgy" if row.get("cohort") == "pathology" else "stress" if row.get("stress_case") else "exports"
            check = json.loads(line)
            if check["file"] != row["file"] or (check["stage"] == "ok" and
                (check["count"], check["complex"]) != (row["entities"], row["complex"])):
                raise ValueError(row["file"])
            writer.writerow([ap, group, row["file"], *(check[k] for k in ("mode", "stage", "opaque", "extensions", "shortNames", "relaxed", "inferred", "narrowing", "missing", "aliases", "complex", "violations", "error"))])
        stream.flush()

with (out / "models.tsv").open() as stream:
    results = list(csv.DictReader(stream, delimiter="\t"))
if {(r["mode"], r["file"]) for r in results} != {
    (mode, row["file"]) for mode in ("strict", "compatible") for row in manifest
} or len(results) != 808:
    raise ValueError("incomplete mode or file inventory")
for mode in ("strict", "compatible"):
    for group in ("exports", "dodgy", "stress", "all"):
        subset = [r for r in results if r["mode"] == mode and group in ("all", r["group"])]
        passed = [r for r in subset if r["stage"] == "ok"]
        print(mode, group, len(subset), "typed", sum(r["opaque"] == "0" for r in passed),
              "roundtrip", len(passed))
