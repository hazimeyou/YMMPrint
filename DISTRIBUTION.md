# ビルドと配布 / Build and release

## ローカル検証 / Local rehearsal

Windows x64、PowerShell 7.4 以降、.NET SDK 10.0.404、Desktop Runtime 10、Python と [試験用パッケージ](tools/PrintQuality/requirements-ci.txt) が必要です。CI の Python は 3.13.5 です。追加の 4.58 試験には Desktop Runtime 11 と照合可能な 4.58.0.0 Lite の参照が必要です。

Use a clean **source-only** copy outside the checkout. A GitHub source download or an extracted archive of the reviewed commit works. Include dotfiles and workflows. A folder containing `.git`, binaries, generated files or links is rejected. Do any ordinary development builds in another copy. For the offline check, put the [official 4.57.0.1 Lite ZIP](https://github.com/manju-summoner/YukkuriMovieMaker4/releases/tag/v4.57.0.1) in a separate cache directory without renaming it. Prepopulate the NuGet cache for both projects and install the test-only Python packages in a suitable environment. The local rehearsal does not download missing SDK files or perform a live NuGet advisory check.

次の例はソース専用コピーのルートで実行します。隣の `sdk-cache` に公式 ZIP を置きます。新しい出力先を指定し、以前の出力先を再利用しないでください。

```powershell
$params = @{
    CacheDir = (Resolve-Path -LiteralPath ../sdk-cache).Path
    OutputDir = [IO.Path]::GetFullPath('../check-' + [guid]::NewGuid().ToString('N'), $PWD.Path)
}
# Optional second probe using the same package and an isolated copy of Lite 4.58.
# $params.Ymm11Dir = (Resolve-Path -LiteralPath ../references-458).Path
# $params.DotnetRuntimeHost = (Get-Command dotnet).Source
./scripts/rehearse.ps1 @params
```

The runtime host for dual probes must see Desktop Runtime 10 and 11 and select 11 with LatestMajor. A different major version fails the check. The [synthetic regression](tools/VideoOnlyChecks/) loads the staged plugin and calls the writer API. The checks include page order, RGB, alpha, K100 ink, page geometry and rendering. **They do not launch YMM4.** The output under `package/` contains a ZIP, a byte-identical YMMe and checksums. Local packages carry the reserved version `0.0.0-rehearsal` and a digest of source paths and bytes. Do not distribute these builds.

## 公開時の確認 / Release checklist

- The project name is **YMMPrint PDF**. Suggested topics are `ymm4-plugin` and `ymm4-video-writer`. Description: “Export selected YMM4 frames to B5-size PDF pages with Fit, Fill and optional pure-black K100.” Keep [Distribution.cs](ToolProbe/Distribution.cs), the actual repository and the URL in the packaged guide in sync. A mismatched owner or repository stops the hosted build. The host consumes the updater metadata. The plugin performs no independent polling or installation.
- [Build and test](.github/workflows/build.yml) uses read-only repository access on main and development branch pushes, PRs targeting main and manual runs. It verifies the Lite ZIP and three DLLs, restores and builds in Release, runs the synthetic regression against 4.57 and checks the package. Only the checksum list is uploaded by ordinary CI. The shared release workflow retains the verified candidate in its own Actions artifact. Actions artifacts in a public repository can be accessible before a draft is published.
- [Draft release](.github/workflows/release.yml) runs regression before calling the [pinned shared workflow](https://github.com/hazimeyou/DevelopmentSupport/blob/2fefe0ffa98263aa15e44861ae6f9d7f8a4307a9/.github/workflows/release.yml). Run the manual rehearsal on a reviewed commit first. This path must leave releases unchanged. The caller delegates a write permission ceiling to the pinned workflow for the draft job. No product build or PR test needs write access.
- 配布先は [hazimeyou/YMMPrint](https://github.com/hazimeyou/YMMPrint) です。GitHub Actions では配布先の名前とリポジトリ ID（1519304064）を照合します。改名時は更新先、パッケージの案内、テスト、日英 README を合わせて確認してください。承認されたタグは、検証したコミットに対して一度だけ作成します。初回の公開前に、既存版からの更新判定を確認してください。同じ数値部分の RC から正式版への更新を前提にしないでください。
- A new approved `vX.Y.Z` tag triggers the hosted workflow. The plugin version drops the leading v. The source ID comes from the checkout. Verify a **draft**, matching tag, source and version, `YMMPrint.ymme`, `YMMPrint.zip`, `SHA256SUMS.txt` and `BUILD-PROVENANCE.json`. A stable tag such as `v0.1.1` creates a draft with the prerelease flag off. A suffix such as `-rc.1` sets the prerelease flag. Both require separate manual publication. Never overwrite an existing tag or asset.
- 展開時には配布一覧、権利表示、日英リソース、x64 ネイティブ依存を確認します。YMM4 本体、SDK、WPFonts、ログ、試験素材は同梱しません。下書きの YMMe で導入、動画出力、保存、中止と再試行を確認した後、公開の可否を別途判断してください。
