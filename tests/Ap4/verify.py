"""Build the four pinned long forms and check every manifest entry on Linux."""
import argparse
import csv
import json
from pathlib import Path
import re
import subprocess
import sys
from time import perf_counter

HERE = Path(__file__).resolve().parent
ROOT = HERE.parents[1]
sys.path.insert(0, str(HERE.parent / "Corpus/audit"))
import audit


def timed(*args):
    start = perf_counter()
    subprocess.run(args, cwd=ROOT, check=True)
    return round(perf_counter() - start, 4)


def save(path, rows):
    with path.open("x", newline="") as stream:
        writer = csv.DictWriter(stream, rows[0].keys(), delimiter="\t", lineterminator="\n")
        writer.writeheader()
        writer.writerows(rows)


def generate(cache, out, definitions):
    pins = json.loads((audit.HERE / "schemas.json").read_text())
    builds = []
    for ap, spec in definitions.items():
        project = out / ap
        exp = cache / Path(pins[ap]["path"]).name
        generate_s = timed("dotnet", "src/Exp2CSharp/bin/Release/net10.0/Exp2CSharp.dll", exp, project)
        source = (project / "Schema.g.cs").read_text()
        # Compare names, not just totals. SELECT/enum aliases add generated types.
        for kind, pattern in [
            ("entities", r"public sealed class @(\w+)_imp\(\) : StepEntity"),
            ("enumeration", r"public enum @(\w+)"),
            ("select", r"public interface @(\w+)"),
        ]:
            found = {name.upper() for name in re.findall(pattern, source)}
            expected = set(spec[kind])
            if expected - found or (kind == "entities" and found != expected):
                raise ValueError((ap, kind, expected ^ found))
        build_s = timed("dotnet", "build", project, "-c", "Release", "-warnaserror")
        builds.append(dict(ap=ap, entities=len(spec["entities"]), enums=len(spec["enumeration"]),
                           selects=len(spec["select"]), generate_s=generate_s, build_s=build_s))
    save(out / "builds.tsv", builds)


def verify(out, report):
    rows, probes = [], []
    for ap, spec in report["definitions"].items():
        dll = out / ap / "bin/Release/net10.0" / (spec["schema"].lower() + ".dll")
        models = [r for r in report["files"] if r["ap"] == ap]
        result = subprocess.check_output(
            ["dotnet", HERE / "bin/Release/net10.0/Ap4.dll", dll,
             *(audit.DATA / row["file"] for row in models)], text=True)
        for row, line in zip(models, result.splitlines(), strict=True):
            run = json.loads(line)
            if row["file"] != run["file"]:
                raise ValueError(run["file"])
            group = ("dodgy" if row["cohort"] == "pathology" else
                     "stress" if row["stress_case"] else "exports")
            rows.append(dict(ap=ap, group=group, file=row["file"], bytes=row["bytes"],
                             entities=row["entities"], complex=row["complex"], **run["result"]))
            passed = run["result"]["stage"] == "ok"
            if not passed and sorted(run["probes"]) != row["combos"]:
                raise ValueError(f"Complex inventory mismatch: {row['file']}")
            for combo in row["combos"]:
                probes.append(dict(ap=ap, file=row["file"], combo=combo,
                                   scope="file" if passed else "closure",
                                   result="ok" if passed else run["probes"][combo]))
    save(out / "models.tsv", rows)
    save(out / "complex.tsv", probes)
    for group in ["exports", "dodgy", "stress", "all"]:
        subset = [r for r in rows if group == "all" or r["group"] == group]
        ok = [r for r in subset if r["stage"] == "ok"]
        print(group, len(subset), "resolved", sum(r["stage"] != "resolve" for r in subset),
              "roundtrip", len(ok))
        for stages in [("resolve",), ("resolve", "write", "reread", "rewrite")]:
            seconds = sum(r[s] for r in ok for s in stages) / 1000
            if seconds:
                print(stages, f"{seconds:.5f}s", f"{sum(r['bytes'] for r in ok)/1e6/seconds:.3f} MB/s",
                      f"{sum(r['entities'] for r in ok)/seconds:.0f} entities/s")
    print("Complex", len({r["combo"] for r in probes if r["result"] == "ok"}),
          "/", len({r["combo"] for r in probes}))
    for filename, keys in [("models.tsv", ("file", "stage", "error")),
                           ("complex.tsv", ("file", "combo", "scope", "result"))]:
        def signatures(path):
            with path.open() as stream:
                return sorted(tuple(r[k] for k in keys) for r in csv.DictReader(stream, delimiter="\t"))
        baseline = ROOT / "docs/ap4" / filename
        if signatures(out / filename) != signatures(baseline):
            raise SystemExit(f"Review changed results in {out / filename} against {baseline}")


if __name__ == "__main__":
    parser = argparse.ArgumentParser()
    parser.add_argument("--cache", type=Path, default=Path.home() / ".cache/stepcode-coverage")
    parser.add_argument("output", type=Path, help="new directory outside the source tree")
    args = parser.parse_args()
    output = args.output.resolve()
    output.mkdir(parents=True)
    definitions = audit.schemas(args.cache.resolve())
    report = audit.audit(audit.DATA, definitions)
    timed("dotnet", "build", "src/Exp2CSharp", "-c", "Release")
    timed("dotnet", "build", HERE, "-c", "Release")
    generate(args.cache.resolve(), output, definitions)
    verify(output, report)
