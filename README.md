# YMMPrint PDF

**日本語（正本）** · [English](README.en.md) · [利用ガイド](GUIDE.ja.txt) · [ビルドとリリース](DISTRIBUTION.md)

YMM4 の動画出力で受け取ったフレームを、指定順に画像 PDF にします。動画出力専用のプラグインです。ツールタブへの登録はありません。

## 動作環境と導入

Windows x64 向けです。YMM4 Lite 4.57.0.1（.NET 10）と 4.58.0.0（.NET 11）には同じパッケージを使います。[確認した範囲と制約](#動作確認と注意点)もお読みください。

[リリース一覧](https://github.com/hazimeyou/YMMPrint/releases)で公開中の版を選び、`YMMPrint.ymme` と `SHA256SUMS.txt` を入手します。公開版が表示されない場合は、公開までお待ちください。配布先の変更前に入手した試験版からは、更新通知に頼らず、この一覧から手動で更新してください。PowerShell で `Get-FileHash .\YMMPrint.ymme -Algorithm SHA256` を実行し、一覧の同名行と一致しなければ導入を中止してください。

[利用ガイド](GUIDE.ja.txt) と [YMM4 公式の導入手順](https://manjubox.net/ymm4/faq/plugin/how_to_use/) を参照してください。ビルド用のフォルダーを丸ごと YMM4 にコピーしないでください。

1. 旧版がある場合は、YMM4 の終了後に専用フォルダーを検索対象外へ退避します。導入先を確認し、配布元の SHA-256 と一致した YMMe を使います。
2. 動画出力で「YMMPrint PDF」を選び、自動再生をオフにします。どちらの方式でも保存先に `.pdf` 名を指定します。ダミーの動画は作りません。
3. 最初は短いプロジェクトで新しいファイル名を指定し、「PDFに直接保存」、フレーム `0`、Fit、K100 オフで **出力** を押します。全長分のフレームを受け取り、指定画像がそろうと、既定では新規 PDF の保存が始まります。保存完了を確認してから PDF を開きます。

**既存の PDF に直接保存する場合**は、YMM4 で上書きに「はい」と答えても自動では置き換えません。YMM4 からその回答がプラグインに伝わらないためです。動画出力の成功と取得後に表示される保存先のフルパスを確認し、置き換える場合だけ「上書き保存」を押してください。承認せずに画面を閉じるか「取得データを破棄」を選べば、元の PDF は変わりません。

## 56 ページを出力する

フレーム番号は **出力範囲の先頭が 0** です。「全範囲」（`*`）で YMM4 が送る全フレームを選べます。全長 56 フレームなら `0-55` でも同じ 56 ページです。YMM4 の `56/56` は終了位置で、`56` は範囲外です。範囲外の番号を自動で切り捨てたり、白や黒のページを除いたりしません。順序と重複も指定でき、先頭が 10 なら `2,0,2` は 12、10、12 の順です。

## 並べ替え・分割保存

「ページ管理に追加」で出力すると、追加後に別ウィンドウが開きます。動画出力で指定した名前は初回の保存案に使い、追加だけでは PDF を作りません。同じ YMM4 の起動中に別のシーンからも追加できます。閉じたら「ページ管理を開く」で戻れます。最初に追加したときの配置と K100 が全ページの初期設定になり、ページ管理でまとめて変更できます。画像は配置前の原画です。

「上へ」「下へ」「選択ページを削除」で順序を整え、保存先フォルダーを選びます。**並べ替え後のページ番号は 1 からです。** 次のように 1 行に 1 ファイルずつ入力し、「指定したPDFを保存」を押すと、再描画せずに 3 分割できます。

```text
1-20=前編.pdf
21-40=中編.pdf
41-56=後編.pdf
```

全ページを 1 冊にするなら `*=全編.pdf` と入力します。保存前にすべての保存先を調べ、既存の PDF ごとに上書きを確認します。既定は「いいえ」です。1 件でも断ると、どのファイルも保存せずに戻ります。保存開始後に中止・失敗した場合は、完了済みの PDF が残ります。そのまま残したいファイルの行を外して再試行してください。

ページ管理の上限は合計 100,000 ページです。YMM4 を終了する前に必要な PDF を保存し、不要になったページは破棄してください。

仕上がり B5 を想定した 188 × 263 mm です。Fit は余白が生じることがあり、Fill は画像の端を切り取ることがあります。K100 は完全に不透明な純黒だけが対象です。印刷所の仕様と照合してください。

## 保存先の変更やエラー

- 保存先にはローカルの NTFS を推奨します。ファイル ID や変更時刻を確認できない場合や、置換直前までに同名ファイルの出現・変更・差し替えを検出した場合は保存を止めます。リンク、読み取り専用ファイル、アクセスできないファイル、フォルダーも対象外です。元の PDF が使用中なら、閉じてから同じ保存先で再試行してください。
- 上書き時はファイルごとに保存先と同じフォルダーで一時 PDF を作成し、検証後に Windows の `File.Replace` で置き換えます。置換後の照合でエラーが出た場合は保存先と退避先を確認してください。`.YMMPrint-*.bak` が残った場合は、復旧に必要な可能性があるため削除せず保管してください。

## 動作確認と注意点

- 上書き対応の開発候補は YMM4 Lite 4.58 で実機確認しました。先行版では Lite 4.57.0.1 と 4.58.0.0 の両方で日英表示と PDF 保存を確認しています。
- 公開用ビルドの確認には両 SDK と合成画像を使います。開発候補の実機確認には、公開用に再ビルドしたファイルの導入や個々の障害条件の確認は含みません。Standard 版、旧版からの更新、ポータルでの通知、長時間の連続出力、物理印刷は未確認です。
- 1 フレームは最大 33,554,432 画素です。ページ管理の上限は直接保存には適用されません。大量出力にはメモリと空き容量が必要です。一時ファイルの削除警告が出た場合、未変換の原稿が残ることがあります。確認方法は[利用ガイド](GUIDE.ja.txt)をご覧ください。

- 「必要なフレームが届きませんでした」と表示されたら、指定番号が出力範囲に収まるか確認してください。4.58.0.0 Lite の試験では、開始 10・終点 12 で受け取れたのは 10 と 11 でした。終点を 13 にすると相対フレーム 2 を取得できました。
- 初回出力で進捗が0のまま長く止まる環境がありました。標準の連番PNG出力でも再現しました。テスト用プロファイルの初期状態を整えたところ、両バージョンでどちらも初回から出力できました。原因は未確定です。続けて出力を開始せず、応答がある場合に中止してください。作業を保全して通常終了できることを確認し、小さなテスト用プロジェクトで標準の連番PNGも試してください。再発したら出力を中断し、設定やキャッシュの削除は避けてください。
- 「全長を受信したら自動で保存または追加」の対象は新規 PDF とページ管理への追加です。設定時の全長が不明、受信数が全長と異なる、またはチェックを外した場合は、動画出力の成功を確認してから「PDFを保存」または「取得ページを追加」を押します。中止した場合は「取得データを破棄」を選んでください。確認画面を閉じたら、元のタイムラインの設定を開き直します。処理中はプロジェクトを閉じたり改名したりしないでください。
- **最終フレーム受信後に YMM4 側で中止しても、自動処理は進みます。** プラグインには動画出力の成否が通知されません。毎回確認するには自動処理をオフにしてください。PDF の確定前なら「保存を中止」を使えます。保存の中止後は取得済みの画像から再試行できます。

## ビルド

Windows x64、PowerShell 7、[Microsoft .NET SDK 10](https://dotnet.microsoft.com/ja-jp/download/dotnet/10.0) を使います。[global.json](global.json) は SDK 10.0.404 を指定します。対象は `net10.0-windows10.0.19041.0`、WPF、x64 です。

### YMM4 の参照を用意する

[YMM4 公式リリース v4.57.0.1](https://github.com/manju-summoner/YukkuriMovieMaker4/releases/tag/v4.57.0.1) の `YukkuriMovieMaker_v4.57.0.1_Lite.zip` を利用します。公式の利用条件を確認し、展開前に SHA-256 を照合してください。次の値はこのソースのビルド基準です。不一致時は作業を止めて版と入手先を確認します。

| 対象 | SHA-256 |
| --- | --- |
| Lite ZIP | `47837E0AA514533BDEB3D018FF28FBAC8D2A57E8D6A5665DDFB72E9329EC0553` |
| YukkuriMovieMaker.Plugin.dll | `4B64AE98A97F8FC11C374DD3409CEF368B9B3D15059DF031DBD450C2BDEBC3C0` |
| YukkuriMovieMaker.Controls.dll | `720F1B1D9BE22233B582CDBEE8CEDC5378B6FCEA45D3367922FDB516F9C2AD6B` |
| YukkuriMovieMaker.dll | `20485A97F2C5717446F0834CE35131DA13BD2F2135E7F51EA63385A211CA5C2A` |

上の DLL 3 点だけを、このフォルダーと同じ階層に新しく用意した `YMM4Refs` に置きます。ビルドのために YMM4 を起動する必要はありません。YMM4 本体と参照 DLL は再配布に含めません。

### ソースのルートから実行

```powershell
$refs = (Resolve-Path -LiteralPath ../YMM4Refs).Path
Get-ChildItem -LiteralPath $refs -File | Get-FileHash -Algorithm SHA256
```

値を確認してから実行します。復元には NuGet の公式フィードまたは必要なパッケージが揃ったローカルキャッシュが必要です。

```powershell
$env:DOTNET_GENERATE_ASPNET_CERTIFICATE = 'false'
dotnet --version
$project = './ToolProbe/ToolProbe.csproj'
dotnet restore $project "-p:YmmDir=$refs" --source https://api.nuget.org/v3/index.json
if ($LASTEXITCODE) { throw 'Restore failed' }
dotnet build $project -c Release "-p:YmmDir=$refs" --no-restore -warnaserror
if ($LASTEXITCODE) { throw 'Build failed' }
```

出力先は `ToolProbe/bin/Release/net10.0-windows10.0.19041.0/` です。本体 `ToolProbe.dll` と英語の `en/ToolProbe.resources.dll` を確認します。通常の開発ビルドは 0.0.0-rehearsal です。公開版のコミットや版とは異なります。

### 依存ファイルの確認

[プロジェクト](ToolProbe/ToolProbe.csproj) では Microsoft.Extensions.Logging 10.0.0、PDFsharp 6.2.2、SkiaSharp 3.119.2 を参照します。[依存ファイル一覧](dependencies.csv) は配布候補で採用した 15 種類の DLL とハッシュです。NuGet パッケージ自体のハッシュや、全依存のロックファイルではありません。

```powershell
$out = './ToolProbe/bin/Release/net10.0-windows10.0.19041.0'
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

- ビルド出力には `PdfSharp.WPFonts.dll`、開発用 DLL、他環境用のネイティブライブラリなども含まれます。配布候補にはこれらを含めず、梱包用の `ToolProbe.deps.json` から WPFonts の runtime 登録も外しています。
- 配布候補には本体、英語リソース、調整済みの依存情報、一覧の DLL、利用案内、ライセンス、第三者通知とファイルハッシュを含めます。x64 の同じ `libSkiaSharp.dll` をルートと `runtimes/win-x64/native/` の2か所に置く構成です。
- 合成画像による試験と配布用パッケージの生成方法は[ビルドとリリース](DISTRIBUTION.md)を参照してください。配布版の導入は [利用ガイド](GUIDE.ja.txt) に従ってください。

## 試験

[ビルドと配布](DISTRIBUTION.md) の手順で `scripts/rehearse.ps1` を実行します。[合成回帰試験](tools/VideoOnlyChecks/README.md) では、実際の動画出力インターフェイスから設定パネルとライターを呼び出し、56 ページの全範囲、分割保存、上書きの拒否・承認、キャンセル、RGB と K100 を検査します。実機ではテスト用の短いプロジェクトと新規の保存先から始めてください。

## 翻訳と保守

- 表示文言は [Texts.csv](tools/Localization/Texts.csv) の `ja-jp` と `en-us` が基準です。日本語は [Texts.resx](ToolProbe/Localization/Texts.resx)、英語は [Texts.en.resx](ToolProbe/Localization/Texts.en.resx) です。YMM4 から `ILocalizePlugin.SetCulture` で英語が設定された場合に英語リソースを使います。その他の言語は日本語へ戻ります。
- 既存の訳を直すときは CSV と該当する resx の同名項目をそろえ、`{0}` 等の置換番号を保ちます。新しいキーを追加する場合は両リソース、[Texts.g.cs](ToolProbe/Localization/Texts.g.cs) のアクセサーと使用箇所を揃えます。言語追加時にはリソースの配置、梱包対象、検査条件も見直してください。
- 生成済みのファイルを同梱し、通常ビルドでコード生成ツールを取得・実行しません。生成元は [公式ジェネレーターの固定版](https://github.com/manju-summoner/YukkuriMovieMaker.Generator/tree/3f358dd4ef27dca17f223a0f045ea40b03842081) です。辞書検査は Python 3 の標準ライブラリのみで `python -I -B tools/Localization/check.py` を実行します。
- [登録](ToolProbe/VideoPdfPlugin.cs) と [設定画面](ToolProbe/VideoPdfPanel.cs) から、[セッション](ToolProbe/VideoPdfModel.cs)、[フレーム取得](ToolProbe/VideoPdfCapture.cs)、[一時PDFと保存確定](ToolProbe/PdfExport.cs) に進みます。[逐次描画](ToolProbe/StreamingPdfWriter.cs) と [K100変換](ToolProbe/K100BlackConverter.cs) は別工程です。
- 試験画像は[回帰試験](tools/VideoOnlyChecks/)で生成します。YMM4 本体、参照 DLL、原稿は同梱しません。ビルドと辞書の確認だけでは実際のインストール、長時間動作、物理印刷の確認は完了しません。

## ライセンス

YMMPrint 本体は [MIT License](LICENSE) です。同梱ライブラリとコード生成ツールの [第三者ライセンス・通知](licenses/) は、配布物の同名フォルダーにまとめています。再配布の際は、著作権表示、許諾文、第三者通知と [利用ガイド](GUIDE.ja.txt) の権利表示を保持してください。
