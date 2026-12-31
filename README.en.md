# YMMPrint PDF

[日本語 / Authoritative guide](README.md) · [Build and release](DISTRIBUTION.md) · [Regression tests](tools/VideoOnlyChecks/README.md)

Turn selected frames from a YukkuriMovieMaker 4 export into a PDF, one frame per page. This plugin appears in **Video output**. It does not add a tools panel.

## Install or upgrade

Use the same package for YMM4 Lite 4.57.0.1 (.NET 10) and 4.58.0.0 (.NET 11) on Windows x64. See [compatibility and limitations](#print-and-compatibility).

1. Get `YMMPrint.ymme` and `SHA256SUMS.txt` from the same [published release](https://github.com/hazimeyou/YMMPrint/releases). If no release is listed, wait for publication. If you installed a test build before the repository was renamed, update manually from this page. In PowerShell run `Get-FileHash .\YMMPrint.ymme -Algorithm SHA256` and compare it with the YMMPrint.ymme line. Stop if the hashes differ. The source archive is for developers.
2. Save your work and close YMM4. When upgrading, back up the old dedicated plugin folder outside YMM4's search path. Do not mix versions or copy old DLLs, including PdfSharp.WPFonts.dll, into the new folder. Stop if project data or other plugins share that folder.
3. Check which YMM4 installation handles YMMe files. Follow the [official installation instructions](https://manjubox.net/ymm4/faq/plugin/how_to_use/). Install one copy. Look for a single **YMMPrint PDF** entry in video output. To roll back, close YMM4 and move only the new dedicated folder out of the search path before restoring your backup.

## Save a PDF

1. Start with a short project. In video output, select **YMMPrint PDF** and turn off automatic playback. Both modes require a `.pdf` path. Neither creates a dummy video.
2. For the first test, choose a new name. Select **Save directly to PDF**, enter `0`, select **Fit entire image** and leave K100 off. Start video export. By default, a new PDF saves automatically if YMM4 delivered the full timeline length shown at setup and all requested images are available. Wait for saving to finish before opening the file.

**Replacing an existing PDF.** Even if you chose **Yes** in YMM4, the plugin cannot verify that answer and will not replace an existing PDF automatically. After capture, check that export succeeded and review the full path. Click **Replace PDF** only if you want to replace that file. Closing the panel without approval or choosing **Discard frames** leaves the original untouched.

**Frame numbers start at 0 within the export range.** Select **All frames** (`*`) for every frame YMM4 delivers. For a 56-frame range, `0-55` also gives 56 pages. YMM4's `56/56` marks the end. Frame `56` is out of range. A missing requested frame prevents saving. White and black pages are kept. You can also reorder and repeat frames with a list such as `2,0,2`. If the range starts at 10, this selects 12, 10 and 12. In a Lite 4.58.0.0 test, the range from 10 to 12 delivered only 10 and 11. Moving the end to 13 included frame 12.

**Cancellation and manual confirmation.** YMM4 does not tell the plugin whether export succeeded. Canceling video export after the last frame arrives cannot prevent automatic saving or addition. To confirm every capture, clear **Save or add automatically when all timeline frames arrive**. Confirmation is also required if the timeline length is unknown or the received count differs, including shorter exports. After a successful export, choose **Save PDF** for a new file or **Add captured pages** for the manager. For an interrupted capture, choose **Discard frames**. Reopen settings on the same timeline if needed. Keep the project open under the same name until you finish.

**Cancel save** can stop a PDF before it is finalized. Retry from the captured images after cancellation or a recoverable error. To change the direct output name, discard the capture and export again.

## Arrange and split pages

Choose **Add to page manager** and export. The manager opens when the pages are added. The first export path is only a suggestion, even if that PDF exists. Adding pages does not create or change any PDF. You can add pages from other scenes during the same YMM4 session. Use **Open page manager** to return. Placement and K100 start with the first capture's settings. Changes in the manager apply to every page. The preview shows the source image before placement.

Move or remove pages, select the output folder and enter one file per line. **Page numbers start at 1 in the current list order.** To split 56 pages into three PDFs without rendering again, enter the following and choose **Save listed PDFs**.

```text
1-20=part1.pdf
21-40=part2.pdf
41-56=part3.pdf
```

Use `*=all.pdf` for a single PDF. Before saving anything, the manager checks all paths and asks about each existing PDF separately. **No** is the default. Declining any replacement cancels the entire job before it starts. If a job stops after saving some files, those files remain. To keep them, remove their lines before retrying. Save any PDFs you need before exiting YMM4.

## File conflicts and recovery

- Use a local NTFS folder. Saving stops if file IDs or change times are unavailable, or if YMMPrint detects a new, modified or substituted destination before replacement. It also refuses links, read-only files, inaccessible files and folders. If the original is just in use, close it and retry at the same path.
- Each replacement uses a temporary PDF in the destination folder. YMMPrint validates it before calling Windows `File.Replace`. If verification after replacement fails, inspect both the destination and backup. If a `.YMMPrint-*.bak` file remains after an error, keep it for recovery.

- A cleanup warning can mean that temporary `.YMMPrint-*.tmp` files still contain unconverted page images. Check the destination folder and keep confidential material out of reports.

**Troubleshooting.** If the first export stays at zero, avoid starting another. Request cancellation once if the application responds. Allow it to finish. Protect your work and restart normally when safe. Try the built-in PNG sequence writer on a small synthetic project. Stop if the issue persists. Do not delete caches or reset settings.

## Print and compatibility

- Each page measures 188 × 263 mm, allowing 3 mm on each side of a centered 182 × 257 mm finish. **Fit** keeps the full image and can leave margins. **Fill** covers the page by cropping the edges. Confirm bleed, safe area and resolution with the printer.
- Text is rendered into pixels by YMM4. The PDF contains no editable text or font files. K100 targets only opaque RGB (0, 0, 0), using C0 M0 Y0 K100. Antialiased edges and translucent or near-black pixels remain RGB. This is not a full CMYK or ICC conversion. Check the printer's requirements before submission.
- The page manager holds up to 100,000 pages. This limit does not apply to direct output. A single frame is limited to 33,554,432 pixels. High resolution or many pages can use considerable memory and temporary storage. Split large jobs as needed.
- The development candidate with PDF replacement was manually checked in Lite 4.58. An earlier package was tested in Lite 4.57.0.1 and 4.58.0.0. The two-SDK tests use synthetic images. The manual check does not cover the rebuilt release package or every failure mode. English follows the host language. Other languages fall back to Japanese. Restart YMM4 after changing languages. Test your version with one page first. Standard, installer upgrades, online update delivery, long sessions and physical printing are unverified.

## Build and test

Use Windows x64, .NET SDK 10.0.404 and the official Lite references described in the [Japanese build instructions](README.md#ビルド). Follow the [local rehearsal steps](DISTRIBUTION.md) to package the plugin and run [synthetic checks](tools/VideoOnlyChecks/README.md) through the SDK. These checks include the 56-page range, split exports, RGB, K100, replacement and cancellation. Use a short test project and a new file before real work.

## License

YMMPrint is available under the [MIT License](LICENSE). The [third-party licenses and notices](licenses/) for the bundled libraries and code generator are also included in the package under `licenses/`. When redistributing, retain the copyright notices, permission notices, license terms and credits in the [user guide](GUIDE.ja.txt). The SDK, YMM4, project assets and fonts have separate terms. Test-only tools are listed in [the CI requirements](tools/PrintQuality/requirements-ci.txt). They are not part of the plugin package.
