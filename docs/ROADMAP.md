# Hanamichi 開発計画 (ROADMAP)

どの段も、**動画で見せられるもの** ができたら次へ進む。設計の理由は `docs/DESIGN.md`。

| 段 | 内容 | 見せられるもの | 状態 |
|---|---|---|---|
| M0 | 骨組み：Shosa の踊りを持ち込み、固定カメラのカット (大きさ、角度、見る先)、再生、絵コンテのシート | Shosa の踊りをカット割りで見せる動画 | 文法決定 (DESIGN.md 3.2)。骨組み、`hanamichi check`、固定カメラの解決 (`cameras`、`sheet`)、VS Code のプレビューでカット割りの再生と MP4 (曲つき)。**閉じた (2026-11-23)** |
| M1 | カメラの解決：肩越し、dolly、pan、tilt、orbit、follow、動く対象を追う | 「撮影の言葉で書くとカメラが解かれる」デモ。手で置いたカメラと見比べる | 文法決定 (DESIGN.md 4.2)。実装した (4.4)：コマごとのカメラ、dolly・truck・crane・pan・tilt・orbit・follow、肩越し、`at`・`lens`、HM2003。見比べの試行 (4.5)、試行の後の直し (4.6)。**閉じた (2026-11-23)** |
| M2 | 映像の文法の検査 (DESIGN.md 1.5) と診断、上からの配置図 | 180 度の線を越えると配置図が赤くなるデモ | 文法決定 (DESIGN.md 5.2、判断を任された)。実装した (5.3、5.4)：`line`・`cross`、HM3001〜3008、`hanamichi plan`、シートとプレビュー・MP4 の配置図。見本 `samples/line.hana`。**閉じた (2026-11-23)** |
| M3 | セットと物：テキストの部屋、glTF の素材、360 度の背景、1 人ずつの `cast` (と台詞の文字) | 短い会話の場面 | 文法決定 (DESIGN.md 6.2、3 点とも第 1 案)。細部は 6.3。Shosa に依頼 1・2。**実装した (6.4)**：見本 `samples/talk.hana`、MP4 は `tools\test-extension-host.ps1 -File talk.hana`。背景の向きを直した (6.4.1)。**閉じた (2026-11-23)** |
| M4 | 書き出し：glTF (カメラ込み)、OpenTimelineIO、動画生成 AI 向けの下絵 (深度・骨格・線画) | Hanamichi の V コンテ → 動画生成 AI の本番の絵 | 文法決定 (DESIGN.md 7.2、3 点とも第 1 案：下絵＋OTIO で glTF は後、この PC で生成を走らせる、`describe`・`style`)。実装 1 (7.4)：`describe`・`style`、`hanamichi guides`、`hanamichi otio`。実装 2 (7.5)：ComfyUI と Wan2.2 Fun 5B Control、`tools\generate.ps1`、`out\gen\talk\compare.mp4` |
| M5 | ステージと照明 (MV)：舞台、本物の器具の言葉の照明、曲の小節とセクションで切り替える cue、影・もや・ブルーム (DESIGN.md 8) | `hello.shosa` (Shosa の README の 30 秒) の元の 1 曲まるごとの踊りを、舞台・照明・カット割りつきの MV に | 文法決定 (DESIGN.md 8.2、2026-12-09。1・2 は第 1 案、3 は元の長い版)。**実装した (8.4)**：見本 `samples/stage/stage.hana`、MP4 は `tools\test-extension-host.ps1 -Lily -File stage\stage.hana -Minutes 20` |
| M6 | 台詞：字幕、音声合成、口の形 (Shosa の歌の口を流用) | 台詞つきの V コンテ | — |
| M7 | 人型以外の骨のあるモデル (動物、乗り物) | — | — |

並行して：`docs/GRAMMAR_FOR_LLM.md` と、AI だけで書かせる試行 (Shosa の `trials` と同じ方法)。

## 次の一手

1. ~~ユーザーが DESIGN.md 3.2 の 7 点を決める。~~ (2026-11-23、7 点とも第 1 案)
2. ~~M0 の骨組み (ソリューション、構文と束縛、`hanamichi check`) を作る。~~ (2026-11-23。`shosa clip` を読むところまで入った。細部は DESIGN.md 3.2.1)
3. ~~固定カメラを解き (DESIGN.md 3.2 の 4〜6：大きさ、動きを全部含む位置、正面寄り)、`hanamichi cameras` で JSON、`hanamichi sheet` で 3 カットのシートを出す。~~ (2026-11-23。解き方は DESIGN.md 3.2.2)
4. ~~Shosa のプレビューを写して、カットで切り替わる再生と MP4。~~ (2026-11-23。`editors/vscode`、細部は DESIGN.md 3.2.3)
5. ~~ユーザーがプレビュー (F5) と MP4 を見て M0 を閉じるか決める。~~ (2026-11-23、閉じた。動き回る対象への close は M1 の案 4.2 の 9 へ)
6. ~~ユーザーが M1 の文法 (DESIGN.md 4.2 の 9 点) を決める。~~ (2026-11-23、9 点とも第 1 案)
7. ~~M1 の実装：コマごとのカメラ (JSON と拡張)、手で置くカメラ、pan・tilt、dolly・truck・crane、orbit、follow、肩越し、診断。~~ (2026-11-23。解き方は DESIGN.md 4.4、見本は `samples/camera-moving.hana`)
8. ~~見比べのシート (撮影の言葉 と 手で置いたカメラ) と動画で M1 を見せる。~~ (2026-11-23。`hanamichi sheet --against`、試行は DESIGN.md 4.5：手で置いても 3 回見て直せばほぼ同じ質。値打ちは手間・振付の変更への追従・検査。動画は `tools\test-extension-host.ps1 -Lily -File camera-moving.hana` の MP4)
9. ~~M1 を閉じるか、`from left` で群れが一列に重なる件、1.1 の位置づけの言い方。~~ (2026-11-23、ユーザーが「使う側が便利なように」と任せた。重なりは解き方で直し (HM2004)、`check` に見る点、1.1 を改め、`docs/GRAMMAR_FOR_LLM.md` を書いて、M1 を閉じた。DESIGN.md 4.6)
10. ~~M2 の文法の案 (映像の文法の検査と上からの配置図。DESIGN.md 1.5) を書く。~~ (2026-11-23。DESIGN.md 5：決める点 5.2、自分で決める細部 5.3)
11. ~~ユーザーが M2 の文法 (DESIGN.md 5.2 の 5 点) を決める。~~ (2026-11-23、「あなたのツールだから使いやすいように」と任され、5 点とも第 1 案)
12. ~~M2 の実装：`line`・`cross`、HM3xxx の検査、`hanamichi plan`、シートとプレビューの配置図。見本で「線を越えると赤」の動画。~~ (2026-11-23。DESIGN.md 5.3、5.4。動画は `tools\test-extension-host.ps1 -Lily -File line.hana` の MP4。M2 を閉じた)
13. ~~M3 の文法の案 (セットと物：テキストの部屋、glTF の素材、360 度の背景、1 人ずつの `cast`。会話の場面)。製品の向きに関わるので案をユーザーに見せる。使う側の細部は自分で決める。~~ (2026-11-23。DESIGN.md 6：ユーザーが決める 3 点は 6.2、細部は 6.3。Shosa に依頼 1 (座る)・2 (曲がった歩き) を出した：`docs/repro/REQUESTS.md`)
14. ~~ユーザーが M3 の 3 点 (DESIGN.md 6.2：座る場面、セットの組み込みの形、台詞の前倒し) を決める。~~ (2026-11-23、3 点とも第 1 案：立ったまま先に作る、部屋＋少しの組み込みの形、`say` を文字だけ前倒し)
15. ~~M3 の実装：`room`・形・`prop`・`put`・`cast`・`insert`・背景 (・`say`)、部屋の中に解くカメラ、HM2005・HM3009・HM1025 と遮蔽の拡張、配置図・シート・プレビューの部屋、見本 `samples/talk.hana`。~~ (2026-11-23。DESIGN.md 6.4。試験 94 件、本物の VS Code で MP4)
16. ~~ユーザーが `out\hosttest\talk.mp4` (またはプレビュー F5 で `samples/talk.hana`) を見て M3 を閉じるか決める。~~ (2026-11-23、背景の向きを直した MP4 で閉じた)
17. ~~Shosa の依頼 1 (座る) が `fixed` になったら、`chair`・`sofa` の座面に合わせて座る会話の見本を足す (DESIGN.md 6.2 の 1)。~~ (2026-11-28。置き方を楽にした：`cast … on chair` / `on sofa left`。DESIGN.md 6.4.2、見本 `samples/sit.hana`)
18. ~~M4 の文法の案 (書き出し：glTF、OpenTimelineIO、動画生成 AI 向けの下絵)。製品の向きに関わるので案をユーザーに見せる。~~ (2026-11-23。DESIGN.md 7：決める点 7.2、自分で決める細部 7.3)
19. ~~ユーザーが M4 の 3 点 (DESIGN.md 7.2：範囲、生成をこの PC で走らせるか、`describe`・`style` を言語に持つか) を決める。~~ (2026-11-23、3 点とも第 1 案)
20. ~~M4 の実装 1：`describe`・`style`、`hanamichi guides` (depth・pose・lines・mask の連番と MP4、`prompt.json`)、`hanamichi otio`。見本は `samples/talk.hana` に describe を足す。~~ (2026-11-23。DESIGN.md 7.4、試験 104 件)
21. ~~M4 の実装 2：ComfyUI と開いたモデル (Wan2.2 Fun Control か LTX-2.3、許諾を見て) をこの PC に入れ、`tools\generate.ps1` で `talk.hana` の 2〜3 カットを生成し、灰色の V コンテと本番の絵を並べた動画にする。~~ (2026-11-25。Wan2.2 Fun 5B Control、5 カットとも。DESIGN.md 7.5：制御の長さ、`-Control auto`、肩越しの文の順)
22. ~~ユーザーが `out\gen\talk\compare.mp4` (灰色の V コンテ ↔ 生成、12 秒) を見て M4 を閉じるか決める。~~ (2026-12-08：指摘 5 つを直して撮り直した (DESIGN.md 7.6)。**M4 はユーザーが閉じた**)
23. ~~M5 をステージと照明に差し替え、案を書く。~~ (2026-12-09、ユーザーと決めた：Shosa の動画に一番足りないのは体の自然な動きだが、舞台と照明があれば動きは今のままで MV として十分になりうる。照明は本物の器具の言葉で。本物の舞台の照明の DSL は別の構想。DESIGN.md 8)
24. ~~ユーザーが M5 の 3 点 (DESIGN.md 8.2) を決める。~~ (2026-12-09：§1.8 を改めて MV の絵まで上げる、組み込みの舞台はその形、見せるのは `hello.shosa` の元の 1 曲まるごと `Zunda-to-Metan-no-Jikoshokai`)
25. ~~M5 の実装：まず VRM の MToon が色のついたスポットにどう応えるかを確かめ (8.3 の危うさ)、舞台・器具・cue・描画・検査、元の 1 曲を `samples/stage/` に写して舞台に載せた MP4。~~ (2026-12-09。DESIGN.md 8.4。`out\hosttest\stage.mp4`、108.8 秒・曲つき)
26. ~~VRM の背丈をカメラの解き方に入れる (DESIGN.md 8.4 の最後：clip の骨格 1.75 m と VRM の 1.5 m の食い違いで close の顔が下端に寄る。M0 からの問題)。~~ (2026-12-09。DESIGN.md 8.5：Core が VRM の腰・頭・上端を読み、脚と道筋はプレビューと同じ倍率、腰より上は VRM の胴の長さで縮める。`out\hosttest\stage.mp4` を撮り直し、close の顔が真ん中に来た)
27. ユーザーが `out\hosttest\stage.mp4` を見て M5 を閉じるか決める。1 回目の指摘 (2026-12-09〜10) は直した (DESIGN.md 8.6)：客席からのあおりで舞台の縁が 2 人を隠す、床に模様がなく背景が真っ暗 (`floor … pattern`・`starcloth`)、歌声が入っていない、両端の星の幕が目立ちすぎ。撮り直した `stage.mp4` をもう一度見てもらう。残りの小物 (シートの cue の帯、M4 の文への照明の言葉、動画のスクリーン) は指摘しだい。
