using YukkuriMovieMaker.Plugin;

namespace YmmPrint.ToolProbe.Localization
{
    public partial class Texts : ILocalizePlugin
    {
        public string Name => "Texts多言語対応プラグイン（自動生成）";
        public void SetCulture(System.Globalization.CultureInfo cultureInfo) => Texts.Culture = cultureInfo;


        private static System.Resources.ResourceManager _resourceManager;
        private static System.Globalization.CultureInfo _cultureInfo;

        public static System.Resources.ResourceManager ResourceManager
        {
            get
            {
                if (_resourceManager is null)
                    _resourceManager = new System.Resources.ResourceManager(typeof(Texts));
                return _resourceManager;
            }
        }

        public static System.Globalization.CultureInfo Culture
        {
            get => _cultureInfo;
            set => _cultureInfo = value;
        }

        public static string GetString(string key)
        {
            return ResourceManager.GetString(key, Culture);
        }
        ///<summary>
        /// 言語コード
        ///</summary>
        public static string CurrentCulture => GetString("CurrentCulture");
        ///<summary>
        /// YMMPrint PDF
        ///</summary>
        public static string PluginName => GetString("PluginName");
        ///<summary>
        /// PDFにするフレーム
        ///</summary>
        public static string Frames => GetString("Frames");
        ///<summary>
        /// 先頭は出力範囲の 0。56 枚は 0-55、逆順・重複は 2,0,2 のように指定します。
        ///</summary>
        public static string FramesExample => GetString("FramesExample");
        ///<summary>
        /// 出力範囲の全フレームは *、個別指定はカンマ区切りです。YMM の終了位置は含まず、0-55 の場合は 55 を含みます。
        ///</summary>
        public static string FrameHelp => GetString("FrameHelp");
        ///<summary>
        /// {0} ページ
        ///</summary>
        public static string Count => GetString("Count");
        ///<summary>
        /// 1 ページ
        ///</summary>
        public static string OnePage => GetString("OnePage");
        ///<summary>
        /// フレーム番号を半角数字で入力してください。例：0,1-3,0
        ///</summary>
        public static string InvalidFrames => GetString("InvalidFrames");
        ///<summary>
        /// フレーム番号またはページ数が大きすぎます。範囲を短くしてください。
        ///</summary>
        public static string FrameLimit => GetString("FrameLimit");
        ///<summary>
        /// 画像の配置
        ///</summary>
        public static string Placement => GetString("Placement");
        ///<summary>
        /// 全体を収める（Fit）
        ///</summary>
        public static string Fit => GetString("Fit");
        ///<summary>
        /// 全面に配置する（Fill）
        ///</summary>
        public static string Fill => GetString("Fill");
        ///<summary>
        /// 縦横比を保ちます。余白ができる場合があります。
        ///</summary>
        public static string FitHelp => GetString("FitHelp");
        ///<summary>
        /// 縦横比を保ち、はみ出す部分を中央基準で切り取ります。
        ///</summary>
        public static string FillHelp => GetString("FillHelp");
        ///<summary>
        /// 完全な黒だけを K100 に変換
        ///</summary>
        public static string Ink => GetString("Ink");
        ///<summary>
        /// 不透明なRGB（0, 0, 0）のみを黒インキ100%にします。他の色はRGBのままです。
        ///</summary>
        public static string InkHelp => GetString("InkHelp");
        ///<summary>
        /// 多ページでは一時領域とメモリにご注意ください。
        ///</summary>
        public static string Memory => GetString("Memory");
        ///<summary>
        /// 自動再生をオフにして「出力」を押してください。
        ///</summary>
        public static string Guide => GetString("Guide");
        ///<summary>
        /// PDFを保存
        ///</summary>
        public static string Save => GetString("Save");
        ///<summary>
        /// 取得データを破棄
        ///</summary>
        public static string Discard => GetString("Discard");
        ///<summary>
        /// 一時データの削除を再試行
        ///</summary>
        public static string RetryCleanup => GetString("RetryCleanup");
        ///<summary>
        /// 保存を中止
        ///</summary>
        public static string Cancel => GetString("Cancel");
        ///<summary>
        /// 取得したページを破棄しますか？
        ///</summary>
        public static string Confirm => GetString("Confirm");
        ///<summary>
        /// 出力元を確認できません。対象のタイムラインでYMMPrint PDFの設定を開き直してください。
        ///</summary>
        public static string SourceMissing => GetString("SourceMissing");
        ///<summary>
        /// 取得元のプロジェクトで設定画面を開き直してください。
        ///</summary>
        public static string WrongProject => GetString("WrongProject");
        ///<summary>
        /// 取得元：{0}
        ///</summary>
        public static string Project => GetString("Project");
        ///<summary>
        /// 前回の取得データを保存または破棄してください。削除に失敗した場合は再試行してください。
        ///</summary>
        public static string Pending => GetString("Pending");
        ///<summary>
        /// 別のPDF処理が実行中です。終了後に再試行してください。
        ///</summary>
        public static string Busy => GetString("Busy");
        ///<summary>
        /// PDFを保存しています…
        ///</summary>
        public static string Saving => GetString("Saving");
        ///<summary>
        /// 保存を中止しました。再保存または破棄できます。
        ///</summary>
        public static string Cancelled => GetString("Cancelled");
        ///<summary>
        /// 同名のファイルまたはフォルダーは上書きできません。保存先が空いたら再保存できます。別名で保存するには「取得データを破棄」後、動画出力をやり直してください。
        ///</summary>
        public static string Collision => GetString("Collision");
        ///<summary>
        /// PDFを保存できませんでした。保存先と空き容量を確認し、再試行してください。
        ///</summary>
        public static string SaveError => GetString("SaveError");
        ///<summary>
        /// 空き容量が不足しています。保存先と一時フォルダーの空き容量を確認してください。
        ///</summary>
        public static string Storage => GetString("Storage");
        ///<summary>
        /// 書き込みが許可されていません。保存先と一時フォルダーの権限を確認してください。
        ///</summary>
        public static string Access => GetString("Access");
        ///<summary>
        /// 画像またはPDFの検証に失敗しました。取得データを破棄し、もう一度出力してください。
        ///</summary>
        public static string InvalidData => GetString("InvalidData");
        ///<summary>
        /// 取得データを破棄しました。
        ///</summary>
        public static string Discarded => GetString("Discarded");
        ///<summary>
        /// PDFを保存しました。
        ///</summary>
        public static string Saved => GetString("Saved");
        ///<summary>
        /// 取得失敗：{0}
        ///</summary>
        public static string Failed => GetString("Failed");
        ///<summary>
        /// 動画出力が成功した場合だけ続行し、中止した場合は破棄してください。
        ///</summary>
        public static string Ready => GetString("Ready");
        ///<summary>
        /// フレームを取得しています…
        ///</summary>
        public static string Receiving => GetString("Receiving");
        ///<summary>
        /// 一時データの削除に失敗しました。削除を再試行してください。
        ///</summary>
        public static string Cleanup => GetString("Cleanup");
        ///<summary>
        /// 保存先に一時PDFが残っています。出力後に .YMMPrint-*.tmp を確認してください。
        ///</summary>
        public static string PdfCleanup => GetString("PdfCleanup");
        ///<summary>
        /// 画像サイズが無効です。上限は32メガピクセルです。
        ///</summary>
        public static string ImageSize => GetString("ImageSize");
        ///<summary>
        /// {0}ページ／{1}／K100 {2}
        ///</summary>
        public static string Summary => GetString("Summary");
        ///<summary>
        /// 有効
        ///</summary>
        public static string On => GetString("On");
        ///<summary>
        /// 無効
        ///</summary>
        public static string Off => GetString("Off");
        ///<summary>
        /// 保存先：{0}
        ///</summary>
        public static string Destination => GetString("Destination");
        ///<summary>
        /// この取得処理は終了しています。
        ///</summary>
        public static string Closed => GetString("Closed");
        ///<summary>
        /// BGRAフレームのサイズが一致しません。
        ///</summary>
        public static string FrameSize => GetString("FrameSize");
        ///<summary>
        /// 一時画像を作成できません。空き容量と書き込み権限を確認してください。
        ///</summary>
        public static string Encode => GetString("Encode");
        ///<summary>
        /// 必要なフレームが届きませんでした（{0} フレーム受信）。先頭は 0 です。終点を除く範囲と中止の有無を確認してください。
        ///</summary>
        public static string Incomplete => GetString("Incomplete");
        ///<summary>
        /// 保存できるページがありません。
        ///</summary>
        public static string NotReady => GetString("NotReady");
        ///<summary>
        /// 取得または保存が終わってから破棄してください。
        ///</summary>
        public static string WaitDiscard => GetString("WaitDiscard");
        ///<summary>
        /// 有効なPDFファイルの保存先を指定してください。拡張子は .pdf です。
        ///</summary>
        public static string InvalidPath => GetString("InvalidPath");
        ///<summary>
        /// 保存先フォルダーが見つかりません。
        ///</summary>
        public static string NoDirectory => GetString("NoDirectory");
        ///<summary>
        /// 保存先を使用できません。フォルダー、リンク、読み取り専用、使用中のファイルを避けてください。
        ///</summary>
        public static string Exists => GetString("Exists");
        ///<summary>
        /// 全範囲
        ///</summary>
        public static string AllFrames => GetString("AllFrames");
        ///<summary>
        /// 選択範囲の全フレームを取得します。全長 {0} フレームなら 0～{1} です。
        ///</summary>
        public static string AllHint => GetString("AllHint");
        ///<summary>
        /// 全長 {0} フレームの場合、最後は {1} です。範囲を直すか「全範囲」を選んでください。
        ///</summary>
        public static string OutOfRange => GetString("OutOfRange");
        ///<summary>
        /// PDFに直接保存
        ///</summary>
        public static string Direct => GetString("Direct");
        ///<summary>
        /// ページ管理に追加
        ///</summary>
        public static string Manage => GetString("Manage");
        ///<summary>
        /// 既存の PDF は、取得後に「上書き保存」を押した場合のみ置き換えます。
        ///</summary>
        public static string DirectHelp => GetString("DirectHelp");
        ///<summary>
        /// 動画出力の保存先は初回の候補です。配置と K100 はページ管理で全ページまとめて変更できます。
        ///</summary>
        public static string ManageHelp => GetString("ManageHelp");
        ///<summary>
        /// 全長を受信したら自動で保存または追加
        ///</summary>
        public static string Automatic => GetString("Automatic");
        ///<summary>
        /// 新規保存・追加では、全長受信後に動画出力を中止しても処理が進みます。部分出力・上書きは手動です。
        ///</summary>
        public static string AutoHelp => GetString("AutoHelp");
        ///<summary>
        /// 取得後、動画出力が成功したことを確認してから保存または追加します。
        ///</summary>
        public static string ManualHelp => GetString("ManualHelp");
        ///<summary>
        /// 受信 {0} フレーム（設定時の全長 {1}）。部分出力と中止は自動判別できません。
        ///</summary>
        public static string PartialRange => GetString("PartialRange");
        ///<summary>
        /// 元のタイムラインで動画出力の設定を開き直してください。
        ///</summary>
        public static string Reopen => GetString("Reopen");
        ///<summary>
        /// 取得ページを追加
        ///</summary>
        public static string AddPages => GetString("AddPages");
        ///<summary>
        /// {0} ページ追加しました（合計 {1} ページ）。
        ///</summary>
        public static string Added => GetString("Added");
        ///<summary>
        /// ページ管理を開く
        ///</summary>
        public static string OpenBook => GetString("OpenBook");
        ///<summary>
        /// YMMPrint ページ管理
        ///</summary>
        public static string BookTitle => GetString("BookTitle");
        ///<summary>
        /// ページ管理は一度に 100,000 ページまでです。保存済みのページを削除してください。
        ///</summary>
        public static string BookLimit => GetString("BookLimit");
        ///<summary>
        /// 別のシーンからも追加できます。閉じても YMM4 の終了まで保持します。右の画像は配置前の原画です。
        ///</summary>
        public static string BookHelp => GetString("BookHelp");
        ///<summary>
        /// {0}　{1} ／ 相対フレーム {2}
        ///</summary>
        public static string PageRow => GetString("PageRow");
        ///<summary>
        /// {0:0.00} DPI
        ///</summary>
        public static string Dpi => GetString("Dpi");
        ///<summary>
        /// 画像を表示できません
        ///</summary>
        public static string NoPreview => GetString("NoPreview");
        ///<summary>
        /// 上へ
        ///</summary>
        public static string Up => GetString("Up");
        ///<summary>
        /// 下へ
        ///</summary>
        public static string Down => GetString("Down");
        ///<summary>
        /// 選択ページを削除
        ///</summary>
        public static string Remove => GetString("Remove");
        ///<summary>
        /// 全ページを破棄
        ///</summary>
        public static string Clear => GetString("Clear");
        ///<summary>
        /// 管理中の全ページを破棄しますか？ 保存済みの PDF は残ります。
        ///</summary>
        public static string ConfirmClear => GetString("ConfirmClear");
        ///<summary>
        /// 全ページ共通の設定（最初に追加したときの設定を使用）
        ///</summary>
        public static string BookSettings => GetString("BookSettings");
        ///<summary>
        /// 保存先フォルダー
        ///</summary>
        public static string Folder => GetString("Folder");
        ///<summary>
        /// 参照…
        ///</summary>
        public static string Browse => GetString("Browse");
        ///<summary>
        /// 保存するページ番号とファイル名（1 ページ目から）
        ///</summary>
        public static string Plan => GetString("Plan");
        ///<summary>
        /// 1 行に 1 ファイル。例：1-20=前編.pdf　全ページは *=全編.pdf。既存の PDF は保存開始前に個別に確認します。
        ///</summary>
        public static string PlanHelp => GetString("PlanHelp");
        ///<summary>
        /// 1 行に「開始-終了=名前.pdf」と入力してください。ページ番号、重複名、使用できない文字を確認してください。
        ///</summary>
        public static string PlanError => GetString("PlanError");
        ///<summary>
        /// 指定したPDFを保存
        ///</summary>
        public static string SaveParts => GetString("SaveParts");
        ///<summary>
        /// 同名のファイルまたはフォルダーを置き換えられません。保存先の状態と保存済みの行を確認してください。
        ///</summary>
        public static string BookConflict => GetString("BookConflict");
        ///<summary>
        /// 保存済み：{0}
        ///</summary>
        public static string Completed => GetString("Completed");
        ///<summary>
        /// ページが変更されたため、全破棄を取りやめました。
        ///</summary>
        public static string BookChanged => GetString("BookChanged");
        ///<summary>
        /// ページ管理を表示できません。動画出力の設定から開き直してください。
        ///</summary>
        public static string OpenError => GetString("OpenError");
        ///<summary>
        /// フォルダーを選択できません。パスを直接入力してください。
        ///</summary>
        public static string PickError => GetString("PickError");
        ///<summary>
        /// 一時画像を整理しています…
        ///</summary>
        public static string Clearing => GetString("Clearing");
        ///<summary>
        /// 上書き保存
        ///</summary>
        public static string Replace => GetString("Replace");
        ///<summary>
        /// 保存先の PDF を置き換えます。動画出力の成功と保存先を確認してから「上書き保存」を押してください。
        ///</summary>
        public static string ConfirmReplace => GetString("ConfirmReplace");
        ///<summary>
        /// 元の PDF の退避先を確認してください：{0}
        ///</summary>
        public static string Recovery => GetString("Recovery");
        ///<summary>
        /// 元の PDF が変更されたか、使用中です。使用中なら閉じて再試行し、変更された場合は動画出力をやり直してください。
        ///</summary>
        public static string ReplaceConflict => GetString("ReplaceConflict");
        ///<summary>
        /// 次の PDF を上書きしますか？「いいえ」を選ぶと今回の保存をすべて中止します。対象：{0}
        ///</summary>
        public static string BookReplace => GetString("BookReplace");
    }
}
