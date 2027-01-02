# How well the processing service reads scans

The scripts behind `docs/reviews/2027-01-02-scan-recognition-accuracy.md`. They measure the recognition of text as a
deployment runs it: the real service of `services/processing` in its image, over mutual TLS, with its own limits. Nothing
here is built or shipped.

The test set is made, not collected: six made-up office documents in Ukrainian (an order, a letter, a contract, an act
with a table, an application, a certificate; every name, number and address is invented), each drawn by a real browser
and spoiled in ten ways — two clean fonts, a typewriter font, 150 dpi, a turned sheet, a pale blurred copy, grain with
strong JPEG compression, a stamp and a signature over the text, small print and a page photographed askew in uneven
light — and two of them once more as a PDF without text. It says how the recognizer bears each flaw; it does not say how
well it reads a given organization's archive.

```bash
# On the machine with the client's packages installed (Playwright with the installed Edge):
node tools/ScanAccuracy/make.cjs src/ODC.Client <folder>            # <folder>/in: 72 scans and the text of each
OCR_SET=causes node tools/ScanAccuracy/make.cjs src/ODC.Client <f>   # the flaws of a photographed page one by one

# Where Docker has the image odc-processing:stack (docker build -f services/processing/Dockerfile -t odc-processing:stack .):
bash tools/ScanAccuracy/run.sh <folder>                              # the service reads every scan: <folder>/out
bash tools/ScanAccuracy/try.sh <folder> <name> '*' -l ukr+eng --psm 1 --dpi 300 -c thresholding_method=1
                                                                     # other settings of Tesseract, without the service

node tools/ScanAccuracy/score.cjs <folder> --examples                # the service's answers
node tools/ScanAccuracy/score.cjs <folder> - <name>                  # a try's
```

What `score.cjs` counts, after it made the kinds of quotation marks, apostrophes, dashes and spaces alike:

- **CER**, **WER**: the edit distance in characters and in words over the length of the text.
- **words found**: the share of the text's distinct words of three characters and more that stand in the answer exactly.
  This is what the search in the texts needs.
- **numbers found**: the same for numbers of three digits and more, which the proposals for a card read.

`OCR_SET=fixture` makes the photographed page of the service's tests (`tests/fixtures/processing/photographed-page.jpg`).
