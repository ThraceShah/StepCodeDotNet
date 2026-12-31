"""Independent lexical coverage inventory for long-form EXPRESS and Part 21."""

import argparse
from collections import Counter
from greedy import unique_gains
from hashlib import sha256
import json
from pathlib import Path
import re
from urllib.request import urlopen

HERE = Path(__file__).resolve().parent
DATA = HERE.parent / "data"
BASE = "https://raw.githubusercontent.com/stepcode/stepcode/24783b448511b8f6bce2829286a3f00015430236/"
FEATURES = ["S", "X2", "X4", "binary", "comment", "multiline", "nested", "*", "$"]
STRING = r"'(?:[^']|'')*'"


def express(source):
    # Remove literals, line comments and nested remarks before scanning headers.
    depth = pos = 0
    pieces = []
    normal = re.compile(STRING + r'|"[^"]*"|--[^\n]*|\(\*')
    remark = re.compile(r"\(\*|\*\)")
    while m := (remark if depth else normal).search(source, pos):
        if not depth:
            pieces.append(source[pos : m.start()])
        depth += (m[0] == "(*") - (m[0] == "*)")
        pos = m.end()
    if depth:
        raise ValueError("unbalanced EXPRESS remarks")
    text = " ".join(pieces + [source[pos:]]).upper()
    result = dict(
        schema=re.search(r"\bSCHEMA\s+(\w+)", text)[1],
        entities=[],
        enumeration=[],
        select=[],
        multiple={},
        supertype={},
    )
    for name, body in re.findall(r"\bENTITY\s+(\w+)([^;]*);", text):
        result["entities"].append(name)
        parents = re.search(r"\bSUBTYPE\s+OF\s*\(([^)]*)\)", body)
        if parents and "," in parents[1]:
            result["multiple"][name] = re.findall(r"\w+", parents[1])
        if re.search(r"\bSUPERTYPE\b", body):
            result["supertype"][name] = " ".join(body.split())
    for name, kind in re.findall(
        r"\bTYPE\s+(\w+)\s*=\s*(?:(?:EXTENSIBLE|GENERIC_ENTITY)\s+)*(SELECT|ENUMERATION)\b",
        text,
    ):
        result[kind.lower()].append(name)
    if len(set(result["entities"])) != len(re.findall(r"\bEND_ENTITY\b", text)):
        raise ValueError("incomplete entity inventory")
    return result


def schemas(cache):
    cache.mkdir(parents=True, exist_ok=True)
    result = {}
    for ap, pin in json.loads((HERE / "schemas.json").read_text()).items():
        path = cache / Path(pin["path"]).name
        raw = (
            path.read_bytes()
            if path.exists()
            else urlopen(BASE + pin["path"], timeout=90).read()
        )
        if sha256(raw).hexdigest() != pin["sha256"]:
            raise ValueError(f"schema digest mismatch: {path}")
        if not path.exists():
            path.write_bytes(raw)
        result[ap] = express(raw.decode("latin1"))
    return result


def parts(body):
    depth = 0
    names = []
    for m in re.finditer(r"!?[A-Z_]\w*\s*\(|[()]", body):
        if m[0] == ")":
            depth -= 1
        else:
            if depth == 1:
                names.append(m[0][:-1].strip())
            depth += 1
    if depth or not names:
        raise ValueError("invalid complex")
    return "+".join(sorted(names))


LITERAL = re.compile(STRING + r'|/\*.*?\*/|"[0-3][A-F0-9]*"', re.S)
SECTION = re.compile(
    LITERAL.pattern + r"|(?P<data>\bDATA\s*(?:\([^;]*\))?;)|(?P<end>\bENDSEC\s*;)",
    re.I | re.S,
)
ASSIGN = re.compile(r"\s*#\d+\s*=\s*(!?[A-Z_]\w*)?\s*\(")


def nested(body):
    # Ignore parentheses in typed parameters and the complex wrapper.
    stack = []
    for m in re.finditer(r"[()]", body):
        if m[0] == ")":
            stack.pop()
        elif m[0] == "(":
            i = m.start() - 1
            while body[i].isspace():
                i -= 1
            aggregate = body[i] in "(,"
            if aggregate and any(stack):
                return True
            stack.append(aggregate)
    return False


def scan(raw):
    text = raw.decode("latin1")
    counts = Counter()
    header = []

    def mask(m):
        token = m[0]
        if token.startswith("/*"):
            counts["comment"] += 1
            symbol = " "
        elif token.startswith('"'):
            counts["binary"] += 1
            symbol = "B"
        else:
            if header is not None:
                header.append(token[1:-1].replace("''", "'"))
            for directive in re.findall(
                r"\\(?:\\|S\\.|X[24]\\|X0\\|X\\..|P[A-I]\\)", token
            ):
                if directive[1:3] in ("X2", "X4") or directive.startswith("\\S"):
                    counts[directive[1:-1] if directive[1] == "X" else "S"] += 1
            symbol = "@"
        return symbol + ("\n" if "\n" in token or "\r" in token else "")

    # Locate the actual header terminator outside comments and strings.
    end = next(
        m.end()
        for m in re.finditer(LITERAL.pattern + r"|\bENDSEC\s*;", text, re.S | re.I)
        if m[0][0] in "eE"
    )
    hdr = LITERAL.sub(mask, text[:end]).upper()

    def fields(key):
        match = re.search(r"\b" + key + r"\s*\(([^;]+);", hdr)
        start = hdr[: match.start()].count("@") if match else 0
        return header[start : start + match[1].count("@")] if match else []

    schema, filename = fields("FILE_SCHEMA"), fields("FILE_NAME")
    if len(schema) != 1:
        raise ValueError("expected a single FILE_SCHEMA")
    schema = schema[0].split("{")[0].strip().upper()
    header = None
    header_counts = counts
    counts = Counter()
    # Only count literals between DATA and its matching ENDSEC. Ignore
    # comments in the gaps between sections and in the exchange file trailer.
    sections = []
    start = None
    for m in SECTION.finditer(text, end):
        if m.lastgroup == "data":
            if start is not None:
                raise ValueError("nested DATA")
            start = m.end()
        elif m.lastgroup == "end" and start is not None:
            sections.append(LITERAL.sub(mask, text[start : m.start()]))
            start = None
    if start is not None:
        raise ValueError("unterminated DATA")
    body = "".join(sections).upper()
    entities, combos = Counter(), Counter()
    for stmt in body.split(";"):
        if not stmt.strip():
            continue
        m = ASSIGN.match(stmt)
        if not m:
            raise ValueError(f"unexpected DATA statement: {stmt[:65]}")
        if m[1]:
            entities[m[1]] += 1
        else:
            combo = parts(stmt[m.end() - 1 :])
            combos[combo] += 1
            entities.update(combo.split("+"))
        if "\n" in stmt.lstrip() or "\r" in stmt.lstrip():
            counts["multiline"] += 1
    if not entities:
        raise ValueError("empty or unterminated DATA")
    # Outer argument list, then at least two anonymous aggregate levels.
    counts["nested"] = int(nested(body))
    for char in "*$":
        counts[char] = body.count(char)
    return dict(
        schema=schema,
        originating_system=filename[-2] if len(filename) >= 5 else "",
        bytes=len(raw),
        sha256=sha256(raw).hexdigest(),
        entities=sum(entities.values())
        - sum(k.count("+") * n for k, n in combos.items()),
        complex=sum(combos.values()),
        names=sorted(entities),
        combos=sorted(combos),
        features=dict(counts),
        header_features=dict(header_counts),
        assembly=entities["NEXT_ASSEMBLY_USAGE_OCCURRENCE"],
        rational_curves=entities["RATIONAL_B_SPLINE_CURVE"],
        rational_surfaces=entities["RATIONAL_B_SPLINE_SURFACE"],
    )


def version(row, definitions):
    # Theorem's CAx-IF files declare ISO 10303-403 and identify AP203 E2
    # in FILE_NAME. Preserve that exact identifier in the report.
    if row["schema"] == "CONFIGURATION_CONTROL_3D_DESIGN_ED2_MIM_LF":
        return "AP203e2"
    # OCCT labels AP242 with a literal dot before the ISO 10303-442 OID.
    if row["schema"] == "AP242_MANAGED_MODEL_BASED_3D_ENGINEERING_MIM_LF.":
        return "AP242"
    for ap, spec in definitions.items():
        if row["schema"] == spec["schema"] or (
            ap == "AP214"
            and row["schema"]
            in (
                "AUTOMOTIVE_DESIGN_CC1",
                "AUTOMOTIVE_DESIGN_CC2",
                "AUTOMOTIVE_DESIGN_CC02",
                "AUTOMOTIVE_DESIGN_CC04",
                "AUTOMOTIVE_DESIGN_CC6",
                "AP214IS",
            )
        ):
            return ap
    raise ValueError("unknown FILE_SCHEMA " + row["schema"])


def summary(rows, spec):
    def union(key):
        return {value for row in rows for value in row[key]}

    seen = union("names")
    defined = set(spec["entities"])
    combos = sorted(union("combos"))
    components = {part for combo in combos for part in combo.split("+")}
    hits = sorted(seen & defined)
    return dict(
        files=len(rows),
        identifiers=dict(Counter(r["schema"] for r in rows)),
        covered=len(hits),
        total=len(defined),
        percent=round(100 * len(hits) / len(defined), 2),
        hits=hits,
        missing=sorted(defined - seen),
        unknown=sorted(seen - defined),
        complex_instances=sum(r["complex"] for r in rows),
        part_count=len(components),
        parts=sorted(components),
        combination_count=len(combos),
        missing_syntax=[
            k for k in FEATURES if not any(r["features"].get(k) for r in rows)
        ],
        combinations=combos,
        **{
            section: {
                key: sum(bool(r[section].get(key)) for r in rows) for key in FEATURES
            }
            for section in ["features", "header_features"]
        },
    )


def audit(directory, definitions):
    pinned = directory == DATA
    manifest = json.loads((DATA / "manifest.json").read_text()) if pinned else None
    paths = (
        [DATA / r["file"] for r in manifest]
        if pinned
        else sorted(
            p for p in directory.rglob("*") if p.suffix.lower() in (".stp", ".step")
        )
    )
    if pinned and (
        len(paths) != len(set(paths)) or set(paths) != set(DATA.glob("*.stp"))
    ):
        raise ValueError("manifest and corpus directory disagree")
    if not paths:
        raise ValueError("no models")
    rows, errors = [], {}
    for i, path in enumerate(paths):
        name = str(path.relative_to(directory))
        try:
            row = scan(path.read_bytes())
            if pinned:
                for key in ("sha256", "schema", "bytes", "entities", "complex"):
                    if row[key] != manifest[i][key]:
                        raise ValueError(
                            f"{name} {key}: {row[key]} != {manifest[i][key]}"
                        )
                row["cohort"] = manifest[i].get("cohort", "baseline")
                row["stress_case"] = manifest[i].get("stress_case", False)
            row.update(file=name, ap=version(row, definitions))
            rows.append(row)
        except (ValueError, IndexError, StopIteration, OSError) as e:
            if pinned:
                raise
            errors[name] = str(e) or type(e).__name__
    report = dict(definitions=definitions, files=rows, errors=errors)
    groups = {"all": rows}
    if pinned:
        groups["baseline"] = [r for r in rows if r["cohort"] == "baseline"]
        groups["9511de5"] = [r for r in rows if r["cohort"] != "expansion"]
        groups["exports"] = [
            r for r in rows if r["cohort"] != "pathology" and not r.get("stress_case")
        ]
        gains = unique_gains(
            definitions,
            groups["9511de5"],
            [r for r in rows if r["cohort"] == "expansion"],
        )
        report["unique_gains"] = {r["file"]: facts for r, facts in gains}
    for group, subset in groups.items():
        report[group] = {}
        for ap, spec in definitions.items():
            result = summary([r for r in subset if r["ap"] == ap], spec)
            report[group][ap] = result
            print(
                group,
                ap,
                result["files"],
                f"{result['covered']}/{result['total']}",
                result["percent"],
                len(result["parts"]),
                len(result["combinations"]),
            )
    return report


if __name__ == "__main__":
    parser = argparse.ArgumentParser()
    parser.add_argument(
        "--cache", type=Path, default=Path.home() / ".cache/stepcode-coverage"
    )
    parser.add_argument("--external", type=Path)
    parser.add_argument("--out", type=Path, required=True)
    args = parser.parse_args()
    report = audit(args.external or DATA, schemas(args.cache))
    args.out.write_text(json.dumps(report, indent=2, sort_keys=True) + "\n")
    if report["errors"]:
        raise SystemExit(f"{len(report['errors'])} excluded files, see errors")
