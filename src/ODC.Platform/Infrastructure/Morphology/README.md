# The Ukrainian dictionary of the search

`hunspell-uk_UA.zip` is the Hunspell dictionary of Ukrainian (`uk_UA.aff`, the rules; `uk_UA.dic`, the words) of the project
VESUM (`dict_uk`), exactly as its authors publish it: nothing in the archive is changed. `WordForms` reads it from the
assembly of the platform and gives the forms of a word (`IWordForms`); Hunspell itself is not used.

| | |
| --- | --- |
| Version | 6.8.6 |
| Source | <https://github.com/brown-uk/dict_uk/releases/tag/v6.8.6>, `hunspell-uk_UA_6.8.6.zip` |
| SHA-256 | `043ae50d3a30beda0d4aa67562fdbee576e2f862eb6120357c1e5ae5ed3d5e9e` |
| Licence | GPL 3.0 or later, LGPL 2.1 or later, or MPL 1.1; the cabinet takes it under MPL 1.1 (`licenses/MPL-1.1.txt`) |

`supplement.txt` is the cabinet's own: words whose forms the dictionary keeps apart («дитина» and «діти»), each with all of
its forms written out, since a word of a group is answered by the group alone. A word of the dictionary is never corrected
in the archive: tell its authors, or add a group. A line with a tilde names a part of words written in two ways («проєкт»
and «проект»): a word with either is looked for with both.

## A new version

1. Take `hunspell-uk_UA_<version>.zip` from the releases of the project and put it here as `hunspell-uk_UA.zip`, unpacked and
   packed by nobody in between.
2. Change the version in `WordForms.DictionaryVersion`, the SHA-256 and the counts in `WordFormsTests`, and the version, the
   address and the SHA-256 above and in `THIRD-PARTY-NOTICES.md`.
3. Run `WordFormsTests`, `SearchTermsTests` and `DocumentTextSearchTests` and read every expectation that changed. Check that the
   archive still uses only suffixes (`SFX`) with flags of one character: prefixes, longer flags and flags on endings are not read.

The index of the texts does not change with the dictionary: the forms are added to the query, so nothing is indexed again.
