# STEP corpus provenance

[manifest.json](manifest.json) lists each original URL, archive member where applicable,
source, license, FILE_SCHEMA identifier, AP, FILE_NAME originating_system, byte length
and SHA-256. Files are unmodified apart from local filenames. Keep all embedded
notices and the following licenses with redistributions.

* 33 files from the [NIST MBE PMI Validation and Conformance Testing Project](https://www.nist.gov/ctl/smart-connected-systems-division/smart-connected-manufacturing-systems-group/mbe-pmi-0).
  Under Disclaimers, NIST states “The test cases, CAD models, and STEP files can be used without any restrictions.”
  NIST does not endorse this project. The original ZIP has SHA-256
  `8fa78429e6d8d9b0d7681d223b6aa9ec98c3772185c55b1a0e3679b21c181911`.
* 6 files from Adafruit Industries, [upstream MIT license](https://github.com/adafruit/Adafruit_CAD_Parts/blob/0be074c1c4855bdb660f1d18809d5897756d6f3c/LICENSE).
  See [copyright and terms](Adafruit-LICENSE.txt).
* 4 files from the KiCad library collection, [upstream license](https://github.com/KiCad/kicad-packages3D/blob/b8b3cfdfad88ba66f21002b3de51dc6f7d55ba5a/LICENSE.md).
  These files remain under [CC BY-SA 4.0](https://creativecommons.org/licenses/by-sa/4.0/)
  with the [KiCad exception](KiCad-LICENSE.md). The electronic design exception
  does not exempt redistribution of this collection.

Empty originating_system fields are retained. The feature counts are textual indicators.
`entities` counts assignments, `complex` counts assignments beginning with a parenthesis,
`x2` counts literal `\X2\` markers in DATA, `comments` counts opening comment delimiters
including the header, and `multiline` indicates a newline inside an assignment.
