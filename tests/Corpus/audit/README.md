# STEP coverage audit

From the repository root with Python 3.11+ (standard library):

```sh
(cd tests/Corpus/audit && python3 -m unittest)
python3 tests/Corpus/audit/audit.py --out /tmp/coverage.json
```

The first run fetches the [STEPcode long forms](https://github.com/stepcode/stepcode/tree/24783b448511b8f6bce2829286a3f00015430236/data)
listed in [schemas.json](schemas.json) into `~/.cache/stepcode-coverage`. Use
`--cache DIR` for a prepopulated offline directory (original basenames).
SHA-256 is mandatory on every read. STEPcode publishes the collective work under
[BSD-3-Clause](https://github.com/stepcode/stepcode/blob/24783b448511b8f6bce2829286a3f00015430236/COPYING).
ISO documents have separate rights. No independent redistribution grant for
the standards is assumed. Neither schema texts nor generated schema inventories
are vendored. The pins are N916 (STEPcode's documented dead branch edit),
N2635, AP214E3_2010 (header mentions DIS 2007), and N11521 (original, without
STEPcode's TREAT edits). One denominator per AP across identifier revisions.

The JSON contains declarations, multiple parents and SUPERTYPE headers, per-file
observations, group totals, complete combinations, hits, missing names and
out-of-schema names. The lexical scanner targets these four long forms and
ordinary single-schema Part 21 files. It does not evaluate WHERE rules, infer
SELECT branches, expand inherited types, validate syntax or enumerate all legal
complex combinations. Header literal/comment counts cover the preamble through
the first ENDSEC. DATA feature counts in summaries count files. Use
`--external DIR` for a recursive .step/.stp inventory independent of the
manifest. Unreadable or unsupported files are listed in errors and cause a
nonzero exit. No external file is copied into the repository.

## Ranking an authorized candidate directory

```sh
python3 tests/Corpus/audit/audit.py --external /path/to/candidates --out /tmp/ext.json
python3 tests/Corpus/audit/greedy.py /tmp/coverage.json /tmp/ext.json --limit 40 --bytes 6000000
```

The command prints digest, bytes and path for manual license review and regression
testing. The ranker ignores failed rows, deduplicates by digest, and checks that
the declaration snapshots agree. See [external sources](external/README.md).

The ranker stops at zero gain. A reverse pass removes redundant files, largest
first. The pinned audit compares the 46 original rows (baseline), 317 rows at
9511de5, and all current rows. The exports view excludes the original pathology
group and explicitly flagged stress cases. It still includes authored test fixtures.
The unique_gains dictionary lists surviving files and their exclusive AP-specific
features after pruning. The current manifest has no redundant expansion rows.
Complex keys are syntactic, including short names. Only declared names count for
ENTITY coverage. See [the full report](../COVERAGE.md) for attribution and limits.
