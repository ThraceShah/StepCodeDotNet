"""Greedy cover on audit rows. Candidate licensing is checked before selection."""

from collections import Counter


def features(row, declared):
    ap = row["ap"]
    valid = declared[ap]
    return (
        {(ap, "entity", k) for k in valid.intersection(row["names"])}
        | {(ap, "complex", k) for k in row["combos"]}
        | {(ap, "syntax", k) for k, v in row["features"].items() if v}
    )


def unique_gains(definitions, baseline, candidates):
    """Prune expensive redundant witnesses, then list facts unique to each survivor."""
    declared = {ap: set(d["entities"]) for ap, d in definitions.items()}
    counts = Counter(k for r in baseline for k in features(r, declared))
    pool = [(r, features(r, declared)) for r in candidates]
    for _, facts in pool:
        counts.update(facts)
    for _, facts in sorted(pool, key=lambda item: -item[0]["bytes"]):
        if all(counts[k] > 1 for k in facts):
            counts.subtract(facts)
            facts.clear()
    return [
        (r, sorted(k for k in facts if counts[k] == 1)) for r, facts in pool if facts
    ]


def greedy(definitions, baseline, candidates, limit, byte_limit):
    declared = {ap: set(d["entities"]) for ap, d in definitions.items()}
    frequencies = Counter()
    seen = set()

    def include(row):
        seen.add(row["sha256"])
        frequencies.update(features(row, declared))

    for row in baseline:
        include(row)
    pool = [(row, features(row, declared)) for row in candidates]
    weights = {"entity": 1, "complex": 5, "syntax": 4}
    chosen = []
    while pool and len(chosen) < limit:
        pool = [
            (r, k)
            for r, k in pool
            if r["sha256"] not in seen and r["bytes"] <= byte_limit
        ]
        if not pool:
            break

        def rank(item):
            row, features = item
            gain = sum(weights[k[1]] for k in features if not frequencies[k])
            # Prefer small witnesses for rare features on equal gain.
            rarity = sum(10000 // (1 + frequencies[k]) for k in features)
            return (-gain, -rarity / (row["bytes"] ** 0.5), row["bytes"], row["sha256"])

        winner = min(pool, key=rank)
        if rank(winner)[0] == 0:
            break
        best = winner[0]
        chosen.append(best)
        include(best)
        byte_limit -= best["bytes"]
    return [r for r, _ in unique_gains(definitions, baseline, chosen)]


if __name__ == "__main__":
    import argparse
    import json
    from pathlib import Path

    parser = argparse.ArgumentParser(
        description="Rank an external audit against an existing corpus audit"
    )
    parser.add_argument("baseline", type=Path)
    parser.add_argument("external", type=Path)
    parser.add_argument("--limit", type=int, required=True)
    parser.add_argument("--bytes", type=int, required=True)
    args = parser.parse_args()
    current = json.loads(args.baseline.read_text())
    source = json.loads(args.external.read_text())
    if source["definitions"] != current["definitions"]:
        raise SystemExit("inconsistent EXPRESS snapshots")
    for row in greedy(
        current["definitions"],
        current["files"],
        source["files"],
        args.limit,
        args.bytes,
    ):
        print(row["sha256"], row["bytes"], row["file"], sep="\t")
