# Viewing files, less motion, the install manifest

Notes for merging into `CLAUDE.md`, `src/ODC.Client/CLAUDE.md` and `docs/CLIENT.md`. Nothing here was built or run yet.

## Viewing a document's file (`src/ODC.Client/src/shared/preview`)

- `FilePreviewDialog` is the one window for reading a file, on the card and in the signing window. It gives a PDF to
  `PdfDialog` and shows the rest in `FilePreview`. `previewKind(fileName, isPdf)` decides; null means "only the download",
  and the page then says «Перегляд цього формату недоступний — завантажте файл».
- The caller's `load` gives **checked bytes**: `readCheckedPdf` on the card (it reads any file, not only a PDF), the very
  buffer that is signed in the signing window.
- **Images**: PNG and JPEG, the ones a document may be. They are an `<img>` at a `blob:` address made of those bytes, given
  back when the window closes. A new type goes into `imageTypes` of `fileContent.ts`; SVG never does.
- **Texts**: TXT and XML; JSON and CSV work too, for the day `DocumentFileRules` allows them. The encoding is that of the byte
  order mark, UTF-8 when the whole file is valid UTF-8, else Windows-1251. The first 200 KB are shown; of a CSV the first
  200 rows and 50 columns as a table, with a switch to its text. What was left out is always said.
- The content of a file never becomes HTML, a frame, an object or a tab of its own.

## Less motion (`prefers-reduced-motion: reduce`)

This replaces the former decision that animations ignore the setting (`docs/CLIENT.md` still says so).

- One rule at the end of `global.module.css` ends every animation and transition at once and turns smooth scrolling off. The
  durations are 0.01 ms, not zero: `AppShell` waits for `transitionend`. The duration tokens are set too, for `::backdrop` and
  `::details-content`, which a universal selector does not reach.
- Exceptions stand beside their component: `Progress` becomes still stripes, `Skeleton` keeps its pause before it appears,
  `OtpInput` keeps the endless transition that hides the browser's autofill colour.
- A script scrolls with `behavior: scrollBehavior()` (`shared/lib/motion.ts`), never with a bare `"smooth"`: that would win over
  the styles.

## The install manifest

`public/manifest.webmanifest`, linked from `index.html`. ASP.NET Core knows the type of `.webmanifest`, so the server needed no
change; `ClientFilesTests` holds it. The page keeps a single `theme-color`, which `theme-init.js` and `interfaceColors.ts`
rewrite for the theme and the person's colours. No service worker: nothing works offline.

## Client texts

They wait in `src/ODC.Client/src/locales/pending/client-polish.json`.
