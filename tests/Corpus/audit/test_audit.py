import unittest
from audit import express, scan


class InventoryTests(unittest.TestCase):
    def test_declarations(self):
        schema = express("""
        SCHEMA example;
        (* don't count ENTITY fake; (* TYPE fake = SELECT (t); *) END_ENTITY; *)
        -- ENTITY hidden;
        ENTITY A ABSTRACT SUPERTYPE OF (ONEOF (B,C)); END_ENTITY;
        ENTITY B SUBTYPE OF (A,C); END_ENTITY;
        TYPE choice = EXTENSIBLE GENERIC_ENTITY SELECT (A,B); END_TYPE;
        TYPE color = ENUMERATION OF (red,green); END_TYPE;
        END_SCHEMA;
        """)
        self.assertEqual(["A", "B"], schema["entities"])
        self.assertEqual({"B": ["A", "C"]}, schema["multiple"])
        self.assertEqual(["A"], list(schema["supertype"]))
        self.assertEqual(["CHOICE"], schema["select"])
        self.assertEqual(["COLOR"], schema["enumeration"])

    def test_lexical_boundaries(self):
        row = scan(rb"""ISO-10303-21;
        HEADER; /* DATA; */ FILE_SCHEMA(('CONFIG_CONTROL_DESIGN')); ENDSEC;
        /* not DATA */ DATA;
        #1=(B(TYPED(3.)) A('''#7=FAKE();/*$*/\\X2\\'));
        #2=(A(*)B($)); /* #3=F(); */
        #4=C((1,(2,3)), "0AF", '\S\A\X4\0001F680\X0\',
        '\X2\00C0\X0\'); ENDSEC; /* ignored */ END-ISO-10303-21;""")
        self.assertEqual(["A", "B", "C"], row["names"])
        self.assertEqual(
            (3, 2, ["A+B"]), (row["entities"], row["complex"], row["combos"])
        )
        self.assertEqual(
            dict(
                S=1,
                X2=1,
                X4=1,
                binary=1,
                comment=1,
                multiline=1,
                nested=1,
                **{"*": 1, "$": 1},
            ),
            row["features"],
        )
        self.assertEqual(1, row["header_features"]["comment"])


class SelectionTests(unittest.TestCase):
    def test_stop_when_only_known_features_remain(self):
        from greedy import greedy

        def row(digest, names, combos=(), features=None):
            return dict(
                ap="A",
                sha256=digest,
                bytes=10,
                names=names,
                combos=combos,
                features=features or {},
            )

        initial = row("base", ["X"])
        rows = [
            row("a", ["X", "OTHER"]),
            row("b", ["X", "Y"]),
            row("c", ["X", "Y"], ["X+Y"]),
            row("d", ["Y"], features={"S": 1}),
        ]
        result = greedy({"A": {"entities": ["X", "Y"]}}, [initial], rows, 10, 500)
        self.assertEqual(["c", "d"], [r["sha256"] for r in result])

    def test_remove_redundancy_after_later_selections(self):
        from greedy import unique_gains

        def row(name, size, *names):
            return dict(
                file=name, ap="A", bytes=size, names=names, combos=[], features={}
            )

        rows = [
            row("large", 100, "X", "Y"),
            row("left", 10, "X", "Z"),
            row("right", 20, "Y", "W"),
        ]
        kept = unique_gains({"A": {"entities": list("XYZW")}}, [], rows)
        self.assertEqual(["left", "right"], [r["file"] for r, _ in kept])
        self.assertTrue(all(len(facts) == 2 for _, facts in kept))
