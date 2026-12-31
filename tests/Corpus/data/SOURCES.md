# STEP corpus provenance

[manifest.json](manifest.json) lists each original URL, archive member where applicable,
source, license, FILE_SCHEMA identifier, AP, FILE_NAME originating_system, byte length
and SHA-256. Files are unmodified apart from local filenames. Keep all embedded
notices and the following licenses with redistributions.

* 33 files from the [NIST MBE PMI Validation and Conformance Testing Project](https://www.nist.gov/ctl/smart-connected-systems-division/smart-connected-manufacturing-systems-group/mbe-pmi-0).
  Under Disclaimers, NIST states “The test cases, CAD models, and STEP files can be used without any restrictions.”
  NIST does not endorse this project. The original ZIP has SHA-256
  `8fa78429e6d8d9b0d7681d223b6aa9ec98c3772185c55b1a0e3679b21c181911`.
* 9 files from Adafruit Industries, [upstream MIT license](https://github.com/adafruit/Adafruit_CAD_Parts/blob/0be074c1c4855bdb660f1d18809d5897756d6f3c/LICENSE).
  See [copyright and terms](Adafruit-LICENSE.txt).
* 4 files from the KiCad library collection, [upstream license](https://github.com/KiCad/kicad-packages3D/blob/b8b3cfdfad88ba66f21002b3de51dc6f7d55ba5a/LICENSE.md).
  These files remain under [CC BY-SA 4.0](https://creativecommons.org/licenses/by-sa/4.0/)
  with the [KiCad exception](KiCad-LICENSE.md). The electronic design exception
  does not exempt redistribution of this collection.

Empty originating_system fields are retained. The feature counts are textual indicators.
`entities` counts assignments, `complex` counts assignments beginning with a parenthesis,
`x2` counts literal `\X2\` markers in DATA, `comments` counts opening comment delimiters
including the header, and `multiline` indicates a newline inside an assignment.

## Assembly additions

All three are unmodified Adafruit Industries exports under the [MIT license](Adafruit-LICENSE.txt)
at commit [0be074c1](https://github.com/adafruit/Adafruit_CAD_Parts/tree/0be074c1c4855bdb660f1d18809d5897756d6f3c).
The manifest contains the raw download URLs. All three have multiline assignments and
ten header comments. The mount exercises rational curves and surfaces in Smoke,
the cable increases spline density, and the board stresses high entity counts.

| Local file | AP | Bytes | Entities | Complex | Assembly occurrences | Rational curves / surfaces | SHA-256 |
| --- | --- | ---: | ---: | ---: | ---: | ---: | --- |
| `adafruit_2629_D-Ring_Tripod_Mount.stp` | AP214 | 208316 | 2698 | 27 | 4 | 11 / 2 | `62ba61b030e1695b0f42a5a6bf7c6561b1ec3aa11d517f5d87ec1c74a587bb92` |
| `adafruit_6118_USB-C_HDMI_Extension_Cable.stp` | AP214 | 3550230 | 73285 | 67 | 3 | 46 / 8 | `2d1d0ab6ee0e0374afe81ce7e5002bc64070a53b68a1b375012192704931a7df` |
| `adafruit_6536_Metro_ESP32-P4_rev_A1.stp` | AP242 | 16893377 | 325046 | 260 | 179 | 0 / 15 | `ab95ccea0e22aa380a2e71ae5e246d426a60fc2963e7823511a81eed0c312539` |

The DATA markers counted for `assembly`, `rational_curves` and `rational_surfaces`
are respectively `NEXT_ASSEMBLY_USAGE_OCCURRENCE(`, `RATIONAL_B_SPLINE_CURVE(`
and `RATIONAL_B_SPLINE_SURFACE(`. These are literal matches, not resolved topology.
Only rows with `smoke: true` are in the fast subset.

## Four-schema expansion (271 more files)

The first 46 rows above describe the baseline at `3d49133`. For every addition
[manifest.json](manifest.json) records the exact source path (immutable raw Git
URL or ZIP member), SHA-256 of the **unmodified** bytes, contributor and terms.
The per-file notices remain in place. Relative references in multi-file exports
such as S1 are preserved as strings. Restore original paths from the URLs for
assembly software. The test reads one physical file at a time.

| Added | Upstream and scope | Terms shipped here |
|---:|---|---|
| 60 | Adafruit Industries, same revision as above | [MIT](Adafruit-LICENSE.txt) |
| 38 | KiCad library, same revision as above, with individual attributions | [CC BY-SA 4.0 with exception](KiCad-LICENSE.md) |
| 4 | [NIST D2MI](https://www.nist.gov/system/files/documents/el/msid/infotest/NIST-D2MI-Models.zip), 905–908, archive SHA-256 `f20e36fb68633129dfedadf209ba4836bb0e42e18f12e7a2c28140ecdfb26cf3` | [NIST unrestricted use, Disclaimers](https://www.nist.gov/ctl/smart-connected-systems-division/smart-connected-manufacturing-systems-group/mbe-pmi-0) |
| 18 | [STEPcode](https://github.com/stepcode/stepcode/tree/24783b448511b8f6bce2829286a3f00015430236), [CAx-IF AP214 cases](https://github.com/stepcode/stepcode/wiki/Sample-step-files) and AP242 styled item test | [BSD-3-Clause, collective work](STEPcode-COPYING.txt) |
| 2 | [Open CASCADE Technology](https://github.com/Open-Cascade-SAS/OCCT/tree/bac8398664193b20ae1c9d19f9fa7807b725ce0f/data/step), linkrods and screw | [LGPL 2.1](OCCT-LICENSE.txt) with [exception](OCCT-EXCEPTION.txt) |
| 3 | [FreeCAD test data](https://github.com/FreeCAD/FreeCAD/tree/1a873a40628015bbe432133480b8b63f060e6f46/data/tests/Step) including AP203 assembly | [LGPL 2.1](FreeCAD-LICENSE.txt) |
| 1 | [CadQuery](https://github.com/CadQuery/cadquery/tree/5d71e5f8fefd399a12443bba4a87f6506992d7a0/tests/testdata) | [Apache 2.0](CadQuery-LICENSE.txt) |
| 16 | [hducg MFCAD](https://github.com/hducg/MFCAD/tree/ef6d58a40164d5192666821ce98d0cc90e379fac), machining feature labels | [MIT](MFCAD-LICENSE.txt) |
| 129 | [Zellyn Hunter, dodgy-step-files](https://github.com/zellyn/dodgy-step-files/tree/2a27aed219fbf930218aac5f24b07c131411b3de/step-examples), deliberately pathological, original small fixtures | [MIT](Dodgy-STEP-LICENSE.txt) |

The STEPcode terms apply to the pinned collection. They are not asserted
for other CAx-IF rounds. No independent grants are inferred from the ability
to download a file. See [coverage](../COVERAGE.md) for cohort definitions.

## STEP Tools selection after 9511de5

13 unchanged samples retained from the STEP Tools [AP203](https://www.steptools.com/docs/stpfiles/ap203/index.html),
[AP203e2](https://www.steptools.com/docs/stpfiles/ap203e2/index.html) and
[AP214](https://www.steptools.com/docs/stpfiles/ap214/index.html) indexes.
**Keep [the copyright notice](STEPTools-NOTICE.txt) with these files.**
[STEP Tools terms](https://www.steptools.com/copyright.html) restrict use to informational,
non-commercial purposes and allow revocation. The project MIT license does not
relicense these models. Retain embedded author and organization records.
The exact URLs are in the manifest. The full input list is pinned in
[steptools.sha256](../audit/external/steptools.sha256). Three selected Boxy
samples listed under AP203e2 declare AUTOMOTIVE_DESIGN and count toward AP214.

## Additional collections after 9511de5

Every entry with `cohort: expansion` is byte-for-byte upstream data for non-commercial
interoperability testing. The project license does not replace individual original
rights. The manifest records the original name via a pinned URL or archive member,
attribution, terms, digest and bytes. Keep notices and embedded FILE_NAME records.
The STEP Tools pass initially selected 15 files. The second selection made teampart
and f1-db-214 redundant, leaving 13 STEP Tools samples plus the 74 below.

| Files | Collection | Origin and terms |
|---:|---|---|
| 26 | [BRL-CAD](https://github.com/BRL-CAD/brlcad/tree/ec5f390918a26a3b0db73e1b8d28cad7f7c69a17/src/conv/step) | [COPYING](notices/brlcad.txt) applies [LGPL](notices/br-lgpl.txt) to unmarked files. |
| 25 | [Public OCCT test dataset](https://github.com/a-betenev/opencascade-dataset/blob/d78a7a9e6de57699261fa03641ec1b5bafac39a1/Readme.md) | Release data and public issue attachments. The dataset states no blanket license. Original rights retained, redistribution rights unverified. Do not infer OCCT's library license. |
| 4 | [occt-import-js](https://github.com/kovacsv/occt-import-js/tree/41e470890ae0f9dc69ac50ffd5fc73e03576f4eb/test/testfiles) | [Repository LGPL 2.1](notices/occt-import-js.txt). Includes Theorem Solutions CAx-IF AS1, IO1 and S1. No separate grant inferred for third-party examples. |
| 3 | [conway](https://github.com/bldrs-ai/conway/tree/1c4fde0f27050851496bc123effbf64fc985da6c/data) | [AGPL 3.0](notices/conway.txt) |
| 3 | [stepq](https://github.com/jchultarsky/stepq/tree/78e46e87f55e8aafc7e50e8b80f87519dd329b6f/fuzz/seeds/read) | [MIT](notices/stepq.txt) |
| 3 | [pmix](https://github.com/jchultarsky101/pmix/tree/7fdaed5404678bdda689aa879c27b36441b1fc55/tests/fixtures/synthetic) | [MIT](notices/pmix.txt) |
| 2 | [draftwright](https://github.com/pzfreo/draftwright/tree/e47d4d87a72ca3ef670d089bba63360c67cb8828/tests/fixtures/turned_knurl) | [AGPL 3.0](notices/draftwright.txt) |
| 2 | [NIST SFA release data](https://github.com/usnistgov/SFA/tree/67d4a82ead56166f0e5a8de6dadafc1c2e5b9111/Release) | [NIST terms](https://www.nist.gov/ctl/smart-connected-systems-division/smart-connected-manufacturing-systems-group/mbe-pmi-0). The edition 4 STC-09 and FTC-08 tessellated exports come from ZIP SHA-256 `1fb91bb8ff0fe02032b948fda0775bc74591cd0bebc0988347d32574e5884f90`. |
| 1 | FreeCAD-MBDWorkbench | [LGPL 2.1](notices/FreeCAD-MBDWorkbench.txt) |
| 1 | KiCad cm5_minima demo | [CERN OHL S 2.0](notices/cm5_minima.txt) for this demo |
| 1 | cadmpeg | [Apache 2.0](notices/cadmpeg.txt) |
| 1 | cadtokens | [Apache 2.0](notices/cadtokens.txt), [NOTICE](notices/ctnotice.txt) |
| 1 | oxideav-step | [MIT](notices/oxideav-step.txt) |
| 1 | DW-Tas Crossbow | [CC BY-NC-SA 4.0](notices/cross.txt), non-commercial, unchanged |

The public OCCT dataset is distinct from the two named OCCT distribution files
above. No private bug tracker files were accessed. S1 is a single exchange file
with external references. This test does not resolve its companion assembly files.
