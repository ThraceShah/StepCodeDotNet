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
