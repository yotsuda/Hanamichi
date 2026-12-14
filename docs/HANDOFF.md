# Hanamichi 引き継ぎ (HANDOFF)

撮影 (カメラとカット) をテキストで書き、動く絵コンテにする言語。Lily# (音)、Shosa (人の動き) の上に重なる 3 つ目。
リポジトリは `C:\MyProj\Hanamichi`。下のパスはリポジトリの根から。

- ★ **2026-12-11：名前を Bamen から Hanamichi (花道) に変えた** (オーナー：「発音がきらきらしていない」。候補と重なりの調べは DESIGN.md 9)。拡張子 `.hana`、診断コード `HMxxxx`、プログラム `hanamichi`、拡張 `yotsuda.hanamichi`、環境変数 `HANAMICHI_*`。古い名前の別名は置かない。フォルダと GitHub のリポジトリ・remote はオーナーが移した。Shosa (`47af59c`：`tools/icons.js` の name・folder、コメント、文書) と Lily# (`eefd50eb9`：コメント、設定の説明、文書) の中の Bamen もこのセッションが Hanamichi に直した。
- ★ **2026-12-14：0.1.0 は出せる状態** (Shosa 0.4.0 が出た)。公開版 0.4.0 の vsix の shosa.exe で見本 6 本 (stage 含む) の check が通り、`samples\stage\stage.hana` の preview JSON は動画を撮った開発版の shosa とバイト単位で同じ (Shosa 51cafe7 は 0.4.0 に入っている)。CHANGELOG を「Shosa 0.4.0 or later」・日付 2026-12-14 に直した。dotnet test 136 件、npm check・npm test 9 件、pack (35.9 MB) が通る。残りはユーザーの手 (下の「残り」の 4 つ。日付が変われば CHANGELOG も)。
- ★ **2026-12-13：YouTube のチャンネル Lily# Studio (https://www.youtube.com/@lilysharpstudio) を作った**。1 本目は Lily# のサイトの楽譜の動画 (`C:\MyProj\LilySharp\site\videos\songs\Zunda-to-Metan-no-Jikoshokai.mp4`)、**2 本目が舞台の `out\hosttest\stage.mp4`** (オーナー決定)。終わり方を足した (`ending`、既定で 1 秒止まり 2 秒で黒へ、DESIGN.md 8.10)、動画には左下の配置図を入れない (見直し用は `-Plan`、DESIGN.md 8.10)。今の stage.mp4 はそれで撮った 111.8 秒。概要欄のクレジット：NEUTRINO:ずんだもん・NEUTRINO:四国めたん、キャラクターと 3D モデルは © SSS合同会社、公式でない旨。
- ★ **2026-12-13：VST の音を踊りに (Lily# と Suonatore に依頼済み、急がない)**。Hanamichi の曲は Lily# の renderStems から来るが、今はサウンドフォントだけ。`sound "…"` のパートを Suonatore が VST で描き、renderStems が kind 'part' の stem として返す形を頼んだ。**済み (22:24)**：Suonatore 071cb47・Lily# のデプロイ後に `test-extension-host.ps1 -Lily -Folder C:\MyProj\LilySharpStudio\videos\002-zunda-to-metan-dance -File stage.hana -Minutes 20` で撮り (111.8 s)、低域の相関が 001 の MP4 と 0.967 (サウンドフォントの stage-v5 は 0.18)＝VST の音。動画の素材は今は LilySharpStudio リポジトリにある。
- 2026-12-11：`stage-v5.mp4` をオーナーが「最初に公開する動画としては水準を達成できている」と言った。Shosa の依頼 3 (自然な動き) は `fixed 8d1a18e`。**撮り直した (2026-12-11)**：`out\hosttest\stage.mp4` (1920×1080・108.8 秒・歌つき、Shosa 51cafe7 の拡張で 17:22 に撮り直し。腕組みと拍手の両手の直しも入った)。REQUESTS.md の 3 はオーナーが動きを見てから `done` にする。

- **2026-12-10 (Shosa のセッションから)：キャラクターは Shosa の拡張の部品で描くようにした** (DESIGN.md 3.2.3、`src/preview/shosaparts.js`)。古い写しの characters・arms・clearance・mic・juggle は消し、控えは `src/preview/shosa/` (`tools\sync-shosa-preview.ps1` の生成物)。握手は 2026-12-11 に確かめた：本編の shot 21 は肩越しで手が隠れるので、正面に手で置いたカメラ (`at 0 1.6 3.2 lens 50`、小節 41〜44) で撮り、右手どうしが 2 人の真ん中で合い、めり込まないのを見た (`out\hosttest\hs.mp4`、写しの .hana は消した)。

## 現在地 (2026-12-10、ユーザーの 5 回目の声 (pan to は三分割、中央に寄せすぎない) を入れた (DESIGN.md 8.9 末)。次は 27 の続き：stage-v4.mp4 をユーザーが見て M5 を閉じるか)

- この日にリポジトリを作った。中身は文書だけで、コードはまだない。
- 製品の大きな絵、リポジトリを Shosa と分けた理由、名前 (Konte を退けて Hanamichi) は `docs/DESIGN.md` 1〜2 (ユーザーと決めた)。
- M0 の文法の 7 点 (`docs/DESIGN.md` 3.2) は、ユーザーが 7 点とも第 1 案に決めた。実装で決めた細部は 3.2.1。
- M0 の骨組みは入った：`Hanamichi.Core` (Syntax：字句と構文、Semantics：束縛と時間、Dances：`shosa clip` を走らせて読む、Cameras：固定カメラの解決、Output：check の報告・カメラの JSON・絵コンテのシート・プレビューの JSON、Canvas は Shosa の写し)、`Hanamichi.Cli` (`hanamichi check`、`cameras`、`sheet`、`preview`)、`Hanamichi.Tests` (30 件)。LSP はまだ。
- 固定カメラの解き方は `docs/DESIGN.md` 3.2.2 (レンズは大きさで 35/50/85 mm など、実装で決めた細部)。見本のシートは `tools\build.ps1` が `out\sample\dance.png` に出す。
- VS Code 拡張 `editors/vscode` (未公開)：Shosa のプレビューを写し、解いたカメラでカットごとに切り替えて再生、MP4 (1920×1080、曲つき) を書く。言語サーバーなしで `hanamichi preview --stdin` を走らせる。細部は DESIGN.md 3.2.3。`tools\test-extension-host.ps1 -Lily` で本物の VS Code で確かめ済み (診断、MP4 の映像と音、各カットのコマは `hanamichi sheet` と同じ構図)。
- 自動で確かめていないこと：Shots の箱の切り替え、再生中の shot の行の強調、カーソルで shot へ飛ぶ (F5 で目で見る)。
- **M0 はユーザーが閉じた (2026-11-23)**。
- リポジトリを GitHub に public で出した (2026-11-23、`yotsuda/Hanamichi`。push はユーザー)。
- **M1 の文法はユーザーが 9 点とも第 1 案に決めた** (`docs/DESIGN.md` 4.2)。**実装した** (4.4)：カメラはコマごとの姿 (`SolvedCamera.Poses`)、dolly・truck・crane・pan・tilt・orbit・follow、肩越し (`over`)、手で置くカメラ (`at`、`lens`)、HM2003 (固定カメラで対象が小さい)、組み合わせの誤り HM1017〜1023。JSON と拡張のプレビュー・MP4 も動くカメラをなぞる。見本は `samples/camera-moving.hana` (シートは `tools\build.ps1` が `out\sample\camera-moving.png` に)。試験 60 件。本物の VS Code で `tools\test-extension-host.ps1 -Lily -File camera-moving.hana` を通し、動くコマを見た。
- 見比べ (ROADMAP 8) は済んだ：`hanamichi sheet A --against B`、試行は `trials/m1-hand/` と DESIGN.md 4.5。**手で置いたカメラも 3 回見て直せばほぼ同じ質** (別のエージェント、39 回の呼び出し・7 分)。`from left` の群れは解いた方が一列に重なり、手の方が良かった。
- **ユーザーの方針 (2026-11-23)**：「これはあなた (Claude) が使う道具だから、便利だと思うように直して」。道具の使い勝手 (解き方の細部、診断、出力、文法書) は自分で決めて実装し、判断を仰がない。大きな方向 (段の目標、製品の絵) は従来どおり案を見せる。
- その方針で直した (DESIGN.md 4.6)：群れを横から撮ると重なる → 側を正面寄りへ回す (HM2004)、`check` が見る点を出す、1.1 の値打ちの言い方を改めた、**`docs/GRAMMAR_FOR_LLM.md`** (エージェント向けの文法書。試験が語の漏れを見張る)。**M1 は閉じた**。試験 63 件。
- ユーザーがプレビュー (F5) で M1 の動きを見るのはいつでも。
- **M2 を実装して閉じた (2026-11-23)**。文法の 5 点はユーザーが「あなたのツールだから、あなたが使いやすいように」と任せ、第 1 案にした (`docs/DESIGN.md` 5.2)。`line alice bob` / `line none`、shot の `cross`、線の追跡 (`Cameras/LineOfAction.cs`、肩越しの肩と HM2004 の向きも線で決める)、映像の文法の検査 HM3001〜3008 (`Cameras/FilmGrammar.cs`)、配置図 (`Output/PlanView.cs`：`hanamichi plan`、シートの各段の左) とプレビュー・MP4 の左下の配置図 (`editors/vscode/src/preview/plan.js`、Plan の箱)。細部と値は 5.3、見たことは 5.4。見本 `samples/line.hana`。試験 77 件。本物の VS Code で MP4 の左下の図が越えたカットで赤くなるのを見た。
- M1 の見本 (`camera-moving.hana`) の shot 4・6 に HM3001 が出るのは本当の越え (5.4)。見本はそのまま。
- **M3 の案を書いた (2026-11-23、`docs/DESIGN.md` 6)**。部屋の中の立ったままの会話 (手紙を渡す) を撮る。**6.2 の 3 点はユーザーが第 1 案に決めた**：立ったまま先に作る (座るは Shosa の依頼 1 を待たない)、部屋＋少しの組み込みの形 (table、chair、sofa、shelf、bed、box)、`say` を文字だけ M3 に前倒し。細部は 6.3 に自分で決めた。
- **Shosa への依頼の一覧 `docs/repro/REQUESTS.md`** (Shosa → Lily# と同じ使い方。Shosa の HANDOFF の頭から指した)。1 座る (と立ち上がる)、2 曲がった道の歩き (急がない)。**セッションの頭に状態を見る**：`fixed` なら確かめて `done` に。
- **M3 を実装した (2026-11-23、DESIGN.md 6.4)**：`room`・`open`・`window`・`door`、組み込みの形 (table chair sofa shelf bed box)、`prop` (glb の箱を Core が読む。glb なしは灰色の箱)、`put`、`backdrop`、`cast` (1 人ずつを合成した `Dance` に。`Scenes/Casting.cs`)、`insert`、`say`。部屋の中に解くカメラ (HM2005・HM3009)、遮蔽に家具と物、HM1025 (骨が家具を通る)、HM3010・HM1026。check・シート (z バッファで灰色の部屋)・配置図・プレビュー (`editors/vscode/src/preview/set.js`：部屋・glb・背景の球・字幕、MP4 にも字幕) に出る。試験 94 件。
- 見本 `samples/talk.hana` + `talk.shosa`、素材は `tools\make-sample-assets.ps1` が作る (`letter.glb`・`lamp.glb`・`dusk.png`)。本物の VS Code で `tools\test-extension-host.ps1 -File talk.hana` を通し、`out\hosttest\talk.mp4` とカットごとのコマを見た (窓の外の夕暮れ、字幕、手紙の insert)。
- **M3 はユーザーが閉じた (2026-11-23)**。
- **Shosa 依頼 1・2 は done (2026-11-25、Shosa f9ae160)**。座る `height { sit(0.45m) }`：腰はかかとから 0.45 m 後ろ・座面の 0.09 m 上。椅子に座る人は HM1025 なしで撮れた。奥行きのある `sofa` は真ん中を腰に合わせるとすねが前の縁に当たる → 前の縁をかかとより後ろに置く (ROADMAP 17 の見本で、置き方を楽にするかも決める)。曲がった歩きは `@turn` の歩で足り、行き先の語は頼まない。
- 試しで見えた Hanamichi 側の小さな傷 2 つは直した (2026-11-28)：`follow` の相手が壁の外へ出ると、カメラは最後に入れた位置で止まって向きだけ追う (DESIGN.md 6.4、HM3009 に何秒か)。HM3003 は `follow` の shot に `follow` を勧めない。試験 108 件。
- **M4 の案を書いた (2026-11-23、`docs/DESIGN.md` 7)**：書き出し。**7.2 の 3 点はユーザーが第 1 案に決めた**：下絵＋OTIO (glTF は後)、この PC で生成を走らせる (モデルを入れるのも許された)、`describe`・`style` を持つ。細部は 7.3。**ROADMAP 20 を実装した (DESIGN.md 7.4)**：`describe`・`style`、`hanamichi guides` (shot ごとに depth・pose・lines・mask の PNG と MP4、`first.png`、`prompt.json`、`guides.json`、`.otio`)、`hanamichi otio`。試験 104 件。見本 `talk.hana` に describe と style。**次は 21**：ComfyUI と開いたモデルをこの PC に入れ、下絵から生成する (入れることはユーザーが 7.2 の 2 で許した)。
- 背景の向きを数で確かめたら、真ん中が東で鏡像だった → 直した (DESIGN.md 6.4.1：真ん中が北、`turn 90` で東。試験は `editors\vscode` の `npm test`、`tools\build.ps1` からも)。MP4 を撮り直し、北の窓に夕日が正面から映る。
- 自動で確かめていないこと (M3)：VRM の人を `facing` で回したときの腰の `turns`。
- **ROADMAP 21 を実装した (2026-11-25、DESIGN.md 7.5)**：ComfyUI を `C:\Tools\ComfyUI` に入れた (.venv、torch cu130)。モデルは Wan2.2 Fun 5B Control (Apache 2.0) と umt5・VAE (計 17 GB)。`tools\generate.ps1` が ComfyUI を起こし、下絵と文を送って shot を生成し、`out\gen\talk\compare.mp4` (灰色の V コンテ ↔ 生成、5 カット 12 秒) を作る。1 shot 70〜165 秒。決めたこと：制御の動画を 4k+1 コマまで伸ばす (足りないと終わりがぼける)、`-Control auto` (wide・insert は depth、medium・close は pose：depth のカプセルの体は寄りで漫画になる)、肩越しの文は見る相手を先に、手前の人を「In the foreground, seen from behind:」で後に (`GuidePrompt.cs`。人の取り違えが直った)。試験 104 件。**次は 22：ユーザーが compare.mp4 を見て M4 を閉じるか**。
- **ROADMAP 17 を実装した (2026-11-28、DESIGN.md 6.4.2)**：座る人は `cast … on chair` (`on sofa left|right`)。Shosa の `height { sit(…) }` で座ったコマに、腰が席の上 (前の縁から最大 0.25 m) に来て家具の向きを向くよう道筋ごと動かす。HM1044 (座らない・座面の高さ違い・ひとり分の席に left/right)。見本 `samples/sit.hana` + `sit.shosa` (`tools\build.ps1` がシートを `out\sample\sit.png` に)。試験 107 件。本物の VS Code で `tools\test-extension-host.ps1 -File sit.hana` を通し、MP4 のコマでソファと椅子に座る 2 人と字幕を見た。
- Lily# の stemsVersion 2 に合わせた (2026-12-04、`56674a0`)。
- **ユーザーが compare.mp4 を見て 2 つ指摘し、直した (2026-12-08、DESIGN.md 7.6)**：shot 3 で 2 人の間に壁と窓 → 文に「In the background: …」、見えない窓は `prompt.json` の `avoid` (generate.ps1 が負の文へ)。shot 4 で手紙が手のひらに吸いつく → 手に持つ物は縁を親指と人差し指でつまむ (`Scenes/Hands.cs`、`Scene.PropBox`)、下絵とプレビューの棒人形に手首から先の手、文は「held by its edge …」、`talk.shosa` の手を `pinch`。試験 111 件。全 5 カットを撮り直した。続けて 3 つ目の指摘 (shot 4 で渡した花子の手が太郎の腕を掴んで見える) → 見本の振付で受け渡しの瞬間に 2 人の腕を同時に離す、文法書に一行、shot 3〜5 と V コンテを撮り直した。4・5 つ目 (shot 1 で 2 人が観客を向く、shot 5 だけアニメ調) → depth の頭に顎と鼻、横から見る向き合いは「seen in profile …」、負の文に anime など。shot 1・5 を撮り直した。**M4 はユーザーが閉じた (2026-12-08)**。アイコンは幕のかかった舞台 (Emmentaler の `noteheads.svaticana.linea.punctum.cavum`、ユーザー決定 2026-12-09。前の発音器 `accordion.discant` は次の照明の DSL に取っておく)。Marketplace の表示名は **Hanamichi 3D Storyboard** (ユーザー決定 2026-12-09)。
- ★ **0.1.0 (最初のリリース) の準備を済ませた (2026-12-09、版はユーザー決定)**。Shosa の仕組みを写した：`.github/workflows/ci.yml` (dotnet test・npm check・npm test。試験は shosa も lysc も使わない)、`release.yml` (タグ `v*` で試験 → pack → GitHub のリリース → Marketplace。手で走らせると pack だけ)、`tools\pack-extension.ps1` (hanamichi.exe を自己完結で `server\` に、`artifacts\extension\hanamichi-win32-x64-<版>.vsix`)、`deploy-extension.ps1` (この PC に入れる)、`publish-marketplace.ps1`、`third-party-notices.ps1` (npm・.NET・アイコンのフォント)。拡張の `README.md` (Marketplace のページ)・`CHANGELOG.md`、package.json は 0.1.0・repository・keywords・**`extensionDependencies: yotsuda.shosa`** (どの .hana も Shosa の踊りを読むので一緒に入る。`test-extension-host.ps1` は Shosa を写した拡張フォルダーで走るように直した)。拡張は自分の `server` をターミナルの PATH に足す (Shosa と同じ)。**`hanamichi grammar [-o F]`** を足した (文法書をプログラムに埋め込み、Marketplace 版のエージェントも読める)。根の README の Status を直した。
- 確かめたこと：公開中の **Shosa 0.3.0 の shosa で見本 5 本の check が通る** (GitHub のリリースの vsix から取り出して HANAMICHI_SHOSA で)。dotnet test 111 件、npm test 4 件、vsix (35.8 MB) をこの PC に入れ、入れた `hanamichi.exe` で grammar と check、`test-extension-host.ps1 -Lily` が緑。
- **残り (ユーザーの手)**：(1) GitHub の Hanamichi の Settings → Secrets → Actions に **`VSCE_PAT`** を足す (Shosa と同じトークン、2027-10-16 まで)。(2) `git push`。(3) できれば Actions で Release を手で 1 回 (pack だけ、版を使わない)。(4) `git tag v0.1.0` → `git push origin v0.1.0`。CHANGELOG の日付は 2026-12-09：出す日が変われば直す (Release は版と CHANGELOG の頭の節を確かめる)。
- 次の版から CHANGELOG に Unreleased の節を作って書く。
- ★ **M5 をステージと照明 (MV) に差し替えた (2026-12-09、ユーザーと決めた)**。台詞は M6、人型以外は M7。案は `docs/DESIGN.md` 8 (見本 8.1、ユーザーが決める 3 点は 8.2、自分で決める細部は 8.3)。照明は本物の器具の言葉で作る (後で本物の舞台のプリビズになるように)。本物の舞台の照明の DSL は Hanamichi とは別の構想 (8.0)。**8.2 の 3 点はユーザーが決めた** (同じ日)：§1.8 を改めて MV の絵まで上げる (§1.8 を書き直した)、組み込みの舞台は 8.2 の形、見せるのは `hello.shosa` の元の 1 曲まるごと (Shosa の `scratch\Zunda-to-Metan-no-Jikoshokai.shosa`・`.lys`、git に入っていない)。**次は ROADMAP 25 の実装**。MToon の確かめは済んだ (同じ日、DESIGN.md 8.3：色のスポットに素直に応える、強さと床の色の目安、`out\m5\probe\`)。**見本は公開のリポジトリに入れてよい** (ユーザー、同じ日)：元の曲と踊りを `samples/stage/` に写して使う (キャラクターのモデルは入れない)。
- ★ **ROADMAP 25 (M5 の実装) を済ませた (2026-12-09、DESIGN.md 8.4)**：`stage`・`floor`・`screen back`・`haze`・`riser`・`stairs`・`truss`・`fixture`・`cue` (`Syntax/Parser.Stage.cs`、`Stages/`)。曲のセクション名で shot と cue の時刻 (`Chorus`・`Chorus.2`)。cue は卓のトラッキングで、Core (`Stages/LightShow.cs`) が器具ごと・コマごとの光を一度だけ解き、プレビュー・`hanamichi cues`・検査 HM4001〜4004 が同じ光を見る。プレビューは `editors/vscode/src/preview/stage.js` (SpotLight・影・もやの円錐・ACES・ブルーム)。配置図にトラスと器具と光の輪、`check` に cue と各ショットの被写体に当たる光。見本 `samples/stage/stage.hana` + 元の 1 曲 (モデルは `samples/stage/models/README.md`、ローカルには Shosa の `samples\models` から写した)。試験 125 件。**本物の VS Code で 1 曲まるごとの MP4 を撮った**：`out\hosttest\stage.mp4` (108.8 秒・曲つき、撮影 21 秒)。`test-extension-host.ps1` に `-Minutes` と `samples\` の下のフォルダ。
- **ROADMAP 26 を直した (2026-12-09、DESIGN.md 8.5)**：clip の骨格 (頭の関節 1.72 m) と VRM の `height 150cm` の食い違いで close の顔が下端に寄っていた。`Dances/Characters.cs` が VRM (glb の JSON だけ) の腰・頭の骨・上端を読み、束縛の中で `Dance.Figures` を縮める (脚と道筋はプレビューと同じ倍率、腰より上は VRM の胴の長さ。`ClipJson` はそのまま)。カメラ・検査・配置図・シート・下絵がみな見えている体を見る。試験 130 件。`out\hosttest\stage.mp4` を撮り直し、close (shot 4・5・13・22) と肩越し (16) で顔が真ん中に来た。残り (cast の人の model、座る高さ、shot 6 で舞台の縁が脚を隠す件) は DESIGN.md 8.5 の最後。
- ★ **stage.mp4 へのユーザーの 1 回目の指摘を直した (2026-12-09〜10、DESIGN.md 8.6)**：(1) 客席から見上げる `wide low` で舞台の縁が 2 人を隠す → 足への視線が縁を越える高さまでカメラを上げる (`CameraSolver.Clear`、HM2001 が縁と言う)。(2) 床に何もなく背景が真っ暗 → `floor … pattern stars|rings|tiles` と `starcloth [色]` (スクリーンのチャンネルに乗って光る。JSON にコマごとの拍 `stage.beats`。描画は `stage.js` のシェーダー)。見本は `pattern stars` と `starcloth`。(3) 歌声が入っていない → 楽譜はもう `singer` を持っていた。MP4 の書き出しが Lily# のパートの出来上がりを待つ (`main.js` の `songSound`)、`test-extension-host.ps1 -Lily` が Cantoria と設定の `cantoria.*` を写す、テストが音の出どころを確かめる (`hanamichi.lastVideoSound`)。(4) 両端の星の幕が目立ちすぎ → 1/4 に暗くし、舞台の幅より外で消す。試験 131 件。`out\hosttest\stage.mp4` を撮り直した (音は「stems: voice zunda, voice metan, part keys, gtr, bass, kit」)。
- ★ **2 回目の声 (2026-12-10、DESIGN.md 8.7)**：ユーザーは stage.mp4 を「なかなか良い」(寄りが表情を捉える、リップシンクが揃う。カメラワークには改善の余地)。床と壁を単調でなく → 各柄に大きな形 (回る星、スポーク、菱形と市松、新しい `hearts`)、拍と小節の頭で明滅 (JSON `stage.bars`)、`cue … floor hearts` で柄を替える (真ん中から 1 拍で広がる)、星の幕に放射・輪・帯の走る柄。見本はセクションごとに柄を替えた。試験 132 件。撮り直しは **`out\hosttest\stage-v2.mp4`** (`stage.mp4` は開かれていて上書きできなかった。`samples\stage\stage-v2.hana` は写しで git の外、要らなければ消してよい)。
- ★ **3 回目の声 (2026-12-10、DESIGN.md 8.8)**：カメラをもっと大胆に・一人から一人へ振る → `track left|right` (横へ大きく、向きは被写体へ)、`zoom in|out [to SIZE]` (その場でレンズ、一人の wide → close は 35→150 mm)、`look A pan to B` (A で留まり、30〜70% で B へ振る)。HM3003 は寄る動きの終わりの大きさで見る。見本は 29 ショットに書き直した。試験 135 件。撮り直しは `out\hosttest\stage-v2.mp4`。
- ★ **4 回目の声 (2026-12-10、DESIGN.md 8.9)**：「だいぶそれっぽくなった」。`pan to` は遠くから → 85 mm 以上で二人の正面の遠く (見本で 7〜10 m) に立ち、片方を真ん中に置いてもう片方が画に残る幅で撮る。撮り直しは **`out\hosttest\stage-v3.mp4`** (`stage-v2.mp4` が開かれていた。`samples\stage\stage-v2.hana`・`stage-v3.hana` は写しで git の外)。`test-extension-host.ps1` は途中で止まった回の作業フォルダを始めに消す。
- ★ **5 回目の声 (2026-12-10、DESIGN.md 8.9 末)**：「二人を入れて一人にフォーカスすると余白が広い、中央に寄せすぎ」→ 見ている人を画の三分の一に置き、もう片方が反対の端に入るぎりぎりの幅 (半幅 0.75 (間隔＋0.45 m))。撮り直しは **`out\hosttest\stage-v4.mp4`** (写し `samples\stage\stage-v4.hana` は git の外)。
- 残りの小物 (指摘しだい)：シートの cue の帯、M4 の文 (`guides`) への照明の言葉、動画のスクリーン。見本の HM3003 (shot 1・20 の終わりに一瞬枠の外) はそのまま。
- `samples/stage/try.hana` は試し撮り用 (頭 20 小節だけ)、git に入れていない。要らなければ消してよい。
- ComfyUI は `generate.ps1` が要るときに起こす (ポート 8188。走っている間は VRAM を持つ)。止めるのは `Get-Process python | Where-Object Path -like 'C:\Tools\ComfyUI*' | Stop-Process`。

## よく使うコマンド

```
tools\build.ps1                     # ビルド、テスト、見本 5 本の check・cameras・sheet・plan (本物の shosa で、out\sample へ)。-NoTest、-Configuration Release
tools\build.ps1 -Publish            # さらに hanamichi.exe を自己完結で out\cli へ
tools\pack-extension.ps1 [-SkipPublish]   # artifacts\extension\hanamichi-win32-x64-<版>.vsix (hanamichi.exe 同梱)
tools\deploy-extension.ps1 [-NoPack]      # pack してこの PC の VS Code に入れる (Reload Window で効く)
Hanamichi.Cli\bin\Debug\net10.0\hanamichi.exe grammar [-o F]   # 文法書 (docs/GRAMMAR_FOR_LLM.md を埋め込んだもの)
dotnet test Hanamichi.slnx
dotnet build Hanamichi.Cli
Hanamichi.Cli\bin\Debug\net10.0\hanamichi.exe check samples\dance.hana   # shosa は HANAMICHI_SHOSA → PATH → VS Code の Shosa 拡張の順に探す
Hanamichi.Cli\bin\Debug\net10.0\hanamichi.exe cameras samples\dance.hana [-o x.json]   # 解いたカメラの JSON
Hanamichi.Cli\bin\Debug\net10.0\hanamichi.exe sheet samples\dance.hana [-o x.png]      # 各カットの最初・真ん中・最後のコマのシート
Hanamichi.Cli\bin\Debug\net10.0\hanamichi.exe plan samples\line.hana [-o x.png]       # 上からの配置図 (全カットと各カット)
Hanamichi.Cli\bin\Debug\net10.0\hanamichi.exe preview samples\dance.hana [--stdin] [-o x.json]   # 拡張が読む JSON
Hanamichi.Cli\bin\Debug\net10.0\hanamichi.exe guides samples\talk.hana [-o DIR] [--size 832x480] [--fps 16] [--shot N]   # 動画生成 AI 向けの下絵と文、.otio (M4)
Hanamichi.Cli\bin\Debug\net10.0\hanamichi.exe otio samples\talk.hana [--media DIR]   # 編集の時間割 (DIR\shotNN.mp4 を指す)
Hanamichi.Cli\bin\Debug\net10.0\hanamichi.exe cues samples\stage\stage.hana [-o x.json]   # 器具ごと・コマごとの level・色・pan・tilt・zoom (M5)
tools\test-extension-host.ps1 -Lily -File stage\stage.hana -Minutes 20   # 舞台の 1 曲まるごとの MP4 (out\hosttest\stage.mp4)
tools\generate.ps1 samples\talk.hana [-Shots 2,3] [-Control auto|depth|pose] [-Seed 1] [-Prompt "…"] [-KeepGuides] [-NoGenerate]   # ComfyUI (C:\Tools\ComfyUI、HANAMICHI_COMFY) で生成、out\gen\talk\compare.mp4。複数の shot は pwsh -Command で渡す (-File だと 2,3 が 23 になる)
tools\make-sample-assets.ps1        # 見本の素材 (letter.glb, lamp.glb, dusk.png) を samples\ に作り直す
cd editors\vscode; npm install; npm run build; npx tsc --noEmit   # 拡張 (F5 は .vscode\launch.json)
tools\test-extension-host.ps1 [-Lily] [-File camera-moving.hana]   # 本物の VS Code で拡張を試す。MP4 と各カットのコマを out\hosttest へ (動く shot は始め・終わり近くも)。-Lily で曲つき (歌は Cantoria、設定の cantoria.* を写す。音の出どころを "sound:" で言う)、-File で samples\ の別の見本
```

## 最初に読むもの

- `docs/ROADMAP.md` — 段の計画と次の一手。
- `docs/DESIGN.md` — 設計の決定とその理由。
- `docs/GRAMMAR_FOR_LLM.md` — 言語の全体 (エージェント向け、手で書く。語を足したら直す。試験が見張る)。
- 隣のリポジトリ：`C:\MyProj\Shosa` (動きの供給元。`shosa clip` を読む。拡張の基盤もここから写す)、`C:\MyProj\LilySharp` (曲)。

## 決まりごと

- `git push` はしない (ユーザーが行う)。
- セッションの終わりに、「このまま続行か、コンテキストをクリアするか」を理由つきで報告する (Shosa と同じ)。
