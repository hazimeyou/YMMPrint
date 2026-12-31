# YMMPrint PDF

[日本語 / Authoritative guide](README.md) · English · [User guide (Japanese)](GUIDE.ja.txt) · [Developer information](DISTRIBUTION.md)

Export selected YMM4 timeline frames to a PDF, one frame per page. Collect pages from several scenes, reorder them, or split them into separate PDFs.

## Install

Download **YMMPrint.ymme** from [Releases](https://github.com/hazimeyou/YMMPrint/releases). Verify its SHA-256 against `SHA256SUMS.txt` from the same release.

Save your work, close YMM4 and check the target installation. If another version is installed, move its dedicated folder outside YMM4's search path as a backup. **Double-click the YMMe file** and follow the prompts. You do not need the ZIP as well.

[Verification and removal (Japanese)](GUIDE.ja.txt) · [Official installation instructions](https://manjubox.net/ymm4/faq/plugin/how_to_use/)

## Export a PDF

In **Video output**, select **YMMPrint PDF**. Turn off automatic playback, choose **Save directly to PDF**, enter your frames and a `.pdf` path, and start export. The plugin does not add a tools panel.

| Frames | Pages |
| --- | --- |
| `0` | First frame of the export range |
| `*` | Every frame in the export range |
| `0-55` | First 56 frames |
| `2,0,2` | Third, first, then third again |

Frames start at **0 within the export range**. For 56 frames, `56/56` marks the end and the last frame is `55`. An out-of-range request prevents saving. White and black pages are kept.

To reorder or split pages, choose **Add to page manager**. Adding pages does not save a PDF. Page numbers start at **1 after reordering**. Enter one file per line, for example `1-20=part1.pdf`. Save before closing YMM4.

## Saving and cancellation

- By default, receiving the full timeline starts a new PDF or adds pages automatically. **Canceling in YMM4 after the last frame arrives cannot stop this.** Turn off automatic processing to confirm every capture. When confirmation is required, including for partial exports, verify that export succeeded before saving. Discard interrupted captures.
- **Replacing a PDF** requires checking the path and clicking **Replace PDF** after capture, even if you already clicked Yes in YMM4. Split exports ask about each existing file. Completed PDFs remain if you cancel.
- Use **Cancel save** before the PDF is finalized and retry from captured images. Keep the project open under the same name until the operation finishes.
- Use a local NTFS folder. Saving stops if the destination changes or conflicts with another file. Keep any remaining `.bak` file for recovery. Temporary `.tmp` files may contain your artwork. If the first export stalls, avoid starting another. Cancel once if the app responds and protect your work before restarting.

## Printing and compatibility

- Pages measure 188 × 263 mm with a centered B5 trim of 182 × 257 mm. Fit can leave margins and Fill can crop edges. Check bleed and effective DPI against your printer's requirements.
- Output is RGB. K100 converts only fully opaque pure black to C0/M0/Y0/K100. Text is rasterized. The plugin does not convert the entire page to CMYK or embed fonts.
- Use the same Windows x64 package with YMM4 Lite 4.57.0.1 (.NET 10) and 4.58.0.0 (.NET 11). The interface follows YMM4's English setting and falls back to Japanese for other languages.
- Each frame is limited to 33,554,432 pixels. The page manager holds up to 100,000 pages. This page count limit does not apply to direct output. High resolution and large exports require memory and disk space.
- Both SDKs are tested with synthetic images. Live installation of this build, Standard edition, update notifications, long sessions and physical printing are unverified.

## License

YMMPrint is available under the [MIT License](LICENSE). The [third-party licenses and notices](licenses/) for the bundled libraries and code generator are also included in the package under `licenses/`. When redistributing, retain the copyright notices, permission notices, license terms and credits in the [user guide](GUIDE.ja.txt). The SDK, YMM4, project assets and fonts have separate terms. Test-only tools are listed in [the CI requirements](tools/PrintQuality/requirements-ci.txt). They are not part of the plugin package.
