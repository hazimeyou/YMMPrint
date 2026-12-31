# 動画出力の合成回帰試験 / Video writer regression checks

Windows x64 で展開済みの同じ配布物を使います。通常は `scripts/build-package.ps1` から実行します。YMM4 本体を起動せず、実際の SDK インターフェイスから WPF 設定パネルと動画ライターを呼び出します。テスト専用の書き込み可能な空ディレクトリを用意してください。元の原稿や既存 PDF は不要です。

Use one verified, extracted package for both runs on Windows x64. From `scripts/`, build `../tests/VideoOnlyChecks/VideoOnlyChecks.csproj` in Release with the pinned SDK. Pass absolute paths to the matching SDK directory, the extracted plugin directory containing `ToolProbe.dll` and a **new** PDF in a disposable test directory. The final argument must match the selected repository name, `YMMPrint`.

| SDK | Desktop runtime | dotnet option |
| --- | --- | --- |
| 4.57.0.1 | 10 | `--roll-forward LatestPatch` |
| 4.58.0.0 | 11 | `--roll-forward LatestMajor` |

From the repository root, run the following commands for each row with its own PDF path. Use a runtime host where the option selects the listed major version. Install the test dependencies listed in `tools/PrintQuality/requirements-ci.txt` in your Python environment.

```powershell
dotnet --roll-forward $rollForward $checksDll $sdk $pluginDirectory $pdf $repository
if ($LASTEXITCODE) { throw 'Writer checks failed' }
python -I -B tests/VideoOnlyChecks/verify.py $pdf
if ($LASTEXITCODE) { throw 'PDF checks failed' }
```

- The SDK test checks one writer, zero tools, update URL and version, English and Japanese UI strings and fallback. No update service is contacted.
- It feeds three 65 × 97 premultiplied BGRA frames, checks overlapping and incomplete captures, reopens the WPF settings, tests a late filename collision and a substituted PNG, cancels at the start of saving and retries the same capture.
- For `sample.pdf` the original output pair is `sample.pdf` (K100, Fill) and `sample.rgb.pdf` (RGB, Fit). Both represent frames 2, 1, 0, 2. The Python test derives expected pixels from coordinates, checks all RGB and opacity samples, the 167-pixel pure-black stencil on each K100 page, page size, placement, rendered repetition, visible center ink and an undisturbed color patch.
- Each runtime produces **14 PDFs / 135 pages** for independent verification. The replacement suite adds one Japanese manual replacement, two four-page RGB/K100 replacements and three single-page split outputs. It checks cancellation, retry after a lock, a changed image or destination, simulated recovery from a partially completed OS replacement, read-only files, hard links (requires a local file system supporting them), refusal of the final split prompt, and fresh approvals before retry. The six other documents are a 56-page automatic RGB Fit export, three K100 Fill files (20 + 20 + 16), one RGB Fit page committed before stopping the next file, and two solid pages (white then black). All source images are synthetic. The Python verifier checks original resolution, pixel data, page order, placement and masks independently of staging.
- The direct-save cases use the SDK's settings length and a synthetic writer callback stream. An invalid second buffer after a valid frame, a zero-frame run, requests for frame 56 or 0-56 in a 56-frame range, and a cancel before publication must not produce a PDF. Shorter or unknown-length streams require confirmation. The test also exercises a queued completion with an offscreen dispatcher during discard.
- For manager tests, two output contexts supply 29 and 28 pages. Delete a duplicate, swap the first two pages and export the result as three files. Check invalid plans, substituted images, a collision on the last path, a canceled save, reusing captures, stale clear requests and removal of pages with identical labels. These tests drive real WPF controls without showing a window. Some checks use reflection on the internal book and model to stop at a deterministic commit boundary or replace a modal confirmation.
- These checks do not exercise the live host, real video timing, cancellation during a disk write, installation, online updates or physical print quality.
