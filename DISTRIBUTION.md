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

The runtime host for dual probes must see Desktop Runtime 10 and 11 and select 11 with LatestMajor. A different major version fails the check. The [synthetic regression](tests/VideoOnlyChecks/) loads the staged plugin and calls the writer API. The checks include page order, RGB, alpha, K100 ink, page geometry and rendering. **They do not launch YMM4.** The output under `package/` contains a ZIP, a byte-identical YMMe and checksums. Local packages carry the reserved version `0.0.0-rehearsal` and a digest of source paths and bytes. Do not distribute these builds.

## 公開時の確認 / Release checklist

- The project name is **YMMPrint PDF**. Suggested topics are `ymm4-plugin` and `ymm4-video-writer`. Description: “Export selected YMM4 frames to B5-size PDF pages with Fit, Fill and optional pure-black K100.” Keep [Distribution.cs](YMMPrint/Distribution.cs), the actual repository and the URL in the packaged guide in sync. A mismatched owner or repository stops the hosted build. The host consumes the updater metadata. The plugin performs no independent polling or installation.
- [Build and test](.github/workflows/build.yml) uses read-only repository access on main and development branch pushes, PRs targeting main and manual runs. It verifies the Lite ZIP and three DLLs, restores and builds in Release, runs the synthetic regression against 4.57 and checks the package. Only the checksum list is uploaded by ordinary CI. The shared release workflow retains the verified candidate in its own Actions artifact. Actions artifacts in a public repository can be accessible before a draft is published.
- [Draft release](.github/workflows/release.yml) runs regression before calling the [pinned shared workflow](https://github.com/hazimeyou/DevelopmentSupport/blob/2fefe0ffa98263aa15e44861ae6f9d7f8a4307a9/.github/workflows/release.yml). Run the manual rehearsal on a reviewed commit first. This path must leave releases unchanged. The caller delegates a write permission ceiling to the pinned workflow for the draft job. No product build or PR test needs write access.
- 配布先は [hazimeyou/YMMPrint](https://github.com/hazimeyou/YMMPrint) です。GitHub Actions では配布先の名前とリポジトリ ID（1519304064）を照合します。改名時は更新先、パッケージの案内、テスト、日英 README を合わせて確認してください。承認されたタグは、検証したコミットに対して一度だけ作成します。初回の公開前に、既存版からの更新判定を確認してください。同じ数値部分の RC から正式版への更新を前提にしないでください。
- A new approved `vX.Y.Z` tag triggers the hosted workflow. The plugin version drops the leading v. The source ID comes from the checkout. Verify a **draft**, matching tag, source and version, `YMMPrint.ymme`, `YMMPrint.zip`, `SHA256SUMS.txt` and `BUILD-PROVENANCE.json`. A stable tag such as `v0.1.0` creates a draft with the prerelease flag off. A suffix such as `-rc.1` sets the prerelease flag. Both require separate manual publication. Keep the tested tag and YMMe unchanged.
- 公開時の添付は `YMMPrint.ymme` と、そのファイル名・SHA-256 のみを 1 行で記した `SHA256SUMS.txt` です。承認済みの下書きで、元の 4 点とビルド記録を保全してから、重複する ZIP と生成記録の JSON を添付から外し、ハッシュ一覧を更新します。公開前後に YMMe がビルド成果物と同一であることを確認してください。GitHub が自動生成するソースアーカイブは対象外です。
- 展開時には配布一覧、権利表示、日英リソース、x64 ネイティブ依存を確認します。YMM4 本体、SDK、WPFonts、ログ、試験素材は同梱しません。下書きの YMMe で導入、動画出力、保存、中止と再試行を確認した後、公開の可否を別途判断してください。

## ビルド

Windows x64、PowerShell 7、[Microsoft .NET SDK 10](https://dotnet.microsoft.com/ja-jp/download/dotnet/10.0) を使います。開発用の SDK は [global.json](global.json)、配布用の SDK は [scripts/global.json](scripts/global.json) で指定します。対象は `net10.0-windows10.0.19041.0`、WPF、x64 です。

### YMM4 の参照を用意する

[YMM4 公式リリース v4.57.0.1](https://github.com/manju-summoner/YukkuriMovieMaker4/releases/tag/v4.57.0.1) の `YukkuriMovieMaker_v4.57.0.1_Lite.zip` を利用します。公式の利用条件を確認し、展開前に SHA-256 を照合してください。次の値はこのソースのビルド基準です。不一致時は作業を止めて版と入手先を確認します。

| 対象 | SHA-256 |
| --- | --- |
| Lite ZIP | `47837E0AA514533BDEB3D018FF28FBAC8D2A57E8D6A5665DDFB72E9329EC0553` |
| YukkuriMovieMaker.Plugin.dll | `4B64AE98A97F8FC11C374DD3409CEF368B9B3D15059DF031DBD450C2BDEBC3C0` |
| YukkuriMovieMaker.Controls.dll | `720F1B1D9BE22233B582CDBEE8CEDC5378B6FCEA45D3367922FDB516F9C2AD6B` |
| YukkuriMovieMaker.dll | `20485A97F2C5717446F0834CE35131DA13BD2F2135E7F51EA63385A211CA5C2A` |

上の DLL 3 点だけを、このフォルダーと同じ階層に新しく用意した `YMM4Refs` に置きます。ビルドのために YMM4 を起動する必要はありません。YMM4 本体と参照 DLL は再配布に含めません。

### Visual Studio で開く

上記の参照を準備し、ルートの [YMMPrint.slnx](YMMPrint.slnx) を開きます。本体は `YMMPrint/YMMPrint.csproj`、合成試験は `tests/VideoOnlyChecks/VideoOnlyChecks.csproj` です。参照先はソースの隣の `YMM4Refs` が既定です。別の場所を使う場合は Visual Studio の起動前に環境変数 `YmmDir` を設定してください。

開発時は SDK 10.0.400 以降の安定版を使います。対応する 10 がない場合は 11 以降も選択できます。配布スクリプトは `scripts/` から SDK 10.0.404 を選択し、異なる版なら停止します。既存環境との互換性のため、アセンブリ名 `ToolProbe`、名前空間 `YmmPrint.ToolProbe`、配布フォルダー名 `YMMPrintToolProbe` は維持します。

### ソースのルートから実行

```powershell
$refs = (Resolve-Path -LiteralPath ../YMM4Refs).Path
Get-ChildItem -LiteralPath $refs -File | Get-FileHash -Algorithm SHA256
```

値を確認してから実行します。復元には NuGet の公式フィードまたは必要なパッケージが揃ったローカルキャッシュが必要です。

```powershell
$env:DOTNET_GENERATE_ASPNET_CERTIFICATE = 'false'
dotnet --version
$project = './YMMPrint/YMMPrint.csproj'
dotnet restore $project "-p:YmmDir=$refs" --source https://api.nuget.org/v3/index.json
if ($LASTEXITCODE) { throw 'Restore failed' }
dotnet build $project -c Release "-p:YmmDir=$refs" --no-restore -warnaserror
if ($LASTEXITCODE) { throw 'Build failed' }
```

出力先は `YMMPrint/bin/Release/net10.0-windows10.0.19041.0/` です。本体 `ToolProbe.dll` と英語の `en/ToolProbe.resources.dll` を確認します。通常の開発ビルドは 0.1.1 です。リハーサルは 0.0.0-rehearsal、配布ビルドはタグに対応する版で上書きします。

### 依存ファイルの確認

[プロジェクト](YMMPrint/YMMPrint.csproj) では Microsoft.Extensions.Logging 10.0.0、PDFsharp 6.2.2、SkiaSharp 3.119.2 を参照します。[依存ファイル一覧](dependencies.csv) は配布物で採用した 15 種類の DLL とハッシュです。NuGet パッケージ自体のハッシュや、全依存のロックファイルではありません。

```powershell
$out = './YMMPrint/bin/Release/net10.0-windows10.0.19041.0'
$files = @(Import-Csv -LiteralPath ./dependencies.csv)
if ($files.Count -ne 15) { throw 'Unexpected dependency count' }
foreach ($entry in $files) {
    $name = if ($entry.File -eq 'libSkiaSharp.dll') { 'runtimes/win-x64/native/libSkiaSharp.dll' } else { $entry.File }
    $file = Join-Path $out $name
    if ((Get-FileHash -LiteralPath $file -Algorithm SHA256 -ErrorAction Stop).Hash -cne $entry.SHA256) {
        throw "Check dependency: $name"
    }
}
```

- ビルド出力には `PdfSharp.WPFonts.dll`、開発用 DLL、他環境用のネイティブライブラリなども含まれます。配布物にはこれらを含めず、梱包用の `ToolProbe.deps.json` から WPFonts の runtime 登録も外しています。
- 配布物には本体、英語リソース、調整済みの依存情報、一覧の DLL、利用案内、ライセンス、第三者通知とファイルハッシュを含めます。x64 の同じ `libSkiaSharp.dll` をルートと `runtimes/win-x64/native/` の2か所に置く構成です。
- 合成試験と梱包は冒頭のローカル検証を参照してください。配布版の導入は [利用ガイド](GUIDE.ja.txt) に従ってください。

## 試験

冒頭の手順で `scripts/rehearse.ps1` を実行します。[合成回帰試験](tests/VideoOnlyChecks/README.md) では、実際の動画出力インターフェイスから設定パネルとライターを呼び出し、56 ページの全範囲、分割保存、上書きの拒否・承認、キャンセル、RGB と K100 を検査します。実機ではテスト用の短いプロジェクトと新規の保存先から始めてください。

## 翻訳と保守

- 表示文言は [Texts.csv](tools/Localization/Texts.csv) の `ja-jp` と `en-us` が基準です。日本語は [Texts.resx](YMMPrint/Localization/Texts.resx)、英語は [Texts.en.resx](YMMPrint/Localization/Texts.en.resx) です。YMM4 から `ILocalizePlugin.SetCulture` で英語が設定された場合に英語リソースを使います。その他の言語は日本語へ戻ります。
- 既存の訳を直すときは CSV と該当する resx の同名項目をそろえ、`{0}` 等の置換番号を保ちます。新しいキーを追加する場合は両リソース、[Texts.g.cs](YMMPrint/Localization/Texts.g.cs) のアクセサーと使用箇所を揃えます。言語追加時にはリソースの配置、梱包対象、検査条件も見直してください。
- 生成済みのファイルを同梱し、通常ビルドでコード生成ツールを取得・実行しません。生成元は [公式ジェネレーターの固定版](https://github.com/manju-summoner/YukkuriMovieMaker.Generator/tree/3f358dd4ef27dca17f223a0f045ea40b03842081) です。辞書検査は Python 3 の標準ライブラリのみで `python -I -B tools/Localization/check.py` を実行します。
- [登録](YMMPrint/VideoPdfPlugin.cs) と [設定画面](YMMPrint/VideoPdfPanel.cs) から、[セッション](YMMPrint/VideoPdfModel.cs)、[フレーム取得](YMMPrint/VideoPdfCapture.cs)、[一時PDFと保存確定](YMMPrint/PdfExport.cs) に進みます。[逐次描画](YMMPrint/StreamingPdfWriter.cs) と [K100変換](YMMPrint/K100BlackConverter.cs) は別工程です。
- 試験画像は[回帰試験](tests/VideoOnlyChecks/)で生成します。YMM4 本体、参照 DLL、原稿は同梱しません。ビルドと辞書の確認だけでは実際のインストール、長時間動作、物理印刷の確認は完了しません。
