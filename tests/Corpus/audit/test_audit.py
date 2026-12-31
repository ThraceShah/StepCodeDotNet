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
