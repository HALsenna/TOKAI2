# TOKAI2のPR品質チェック

## 何が起きるか

`quality_queue.py` は open PR の未処理の先端を1件ずつ取り、専用の一時環境で処理する。GitHub上のBot作成PRで自動レビューが始まることや、Botの `@codex review` に依存しない。古いPRでも同じキューに入る。

1. 差分と既存のレビュー指摘をCodex CLIの読み取り専用セッションが検証する。過去の指摘が現行コードで解消済みなら再修正しない。
2. **同じコミット**を指定バージョンのUnity Editorで起動し、Play ModeテストまたはPR固有のデバッグ項目を実行する。単なるビルド成功・試験ゼロ・スキップ・別のコミットでは合格にしない。
3. **正常に動いた場合も動画を残す。** 正常操作と不具合再現はそれぞれ実際の操作を含む横長16:9の動画を保存し、対象SHA・Unity版・シナリオと結びつける。結果に対応する動画がない場合は完了扱いにしない。不具合にはID・再現手順・期待結果・実際の結果も記録する。
4. 指摘が残る場合は別のCodexセッションが最小修正し、1周ごとにコミットと修正履歴に残す。新SHAに対し、再レビューとUnity再検証を最初からやり直す。既存の要件が不明、変更範囲が広い、または上限に達した場合は未完了で止める。
5. 最新SHAで両方に指摘がないときだけ結果をPRに記録する。公開モードでは、修正を既存PRへ通常のfast-forwardで反映し、コミットの列とUnity不具合IDを同じPRに残す。テストで確認できた範囲を超えて無欠陥とは扱わない。自動承認・マージ・マージ設定変更はしない。

検証専用PR、ドラフト、外部fork、許可した作成者（HALsennaと当該リポジトリのGitHub Actions）以外は除外する。昇格PRは読み取り専用で再レビュー・Unity検証する。問題は元の実装で直して再昇格し、スナップショットは書き換えない。別の人がPRを更新したら止める。公開前の失敗やローカルだけで完了した修正はキューの証跡ディレクトリにパッチとして残る。実装PRは元のブランチから、既存の取り込み先を勝手に変えずに扱う。

## 実行に必要なもの

- TOKAI2専用の隔離Linux作業機（通常のデスクトップ、組織の秘密、他のリポジトリを共有しない）。Codex CLI、GitHub CLI、Git LFS、Python 3.10+、FFmpeg/ffprobe、Xvfb、xdpyinfo、Openbox。録画ドライバーにはトークンを渡さない。権限の広い汎用セルフホストランナーや、外部forkのコードを実行するGitHub Actionsに組み込まない。
- プロジェクトと同じUnity Editor（現在の `plan-main` は 6000.6.6f1）、有効なライセンス、Editorで実行できるPlay Modeシナリオ。付属Linuxドライバーはユーザーのデスクトップとは無関係な専用の1280×720仮想画面でEditorを起動し、合否にかかわらず動画を保存する。この録画はEditorやテスト画面を含むローカル技術証跡であり、Game Viewのみの公開動画としては使わない。PR固有の操作を単独のテストで実行できないときは、外部の信頼済みドライバーでシーンと入力を操作・録画する。プロジェクトで自動テストが未整備の場合は合格にしない。
- 公開モードのみ、既存PRブランチへの最小権限と**動画を公開可能なGitHub添付・Actions成果物に登録する公開アダプター**。アダプターは `PR番号 証跡ID 動画の絶対パス` を受け取り、アップロード完了後の動画URLを1行で返す。対象外のリポジトリや、トークン付きURLは受理しない。このリポジトリは公開なので、コード以外の秘密・会話・端末画面を写した動画を出さない。アダプターなしではローカルで修正・証跡を残すだけで、PRには書き込まない。
- ランナー上の**承認済みスクリプトのコピー**から実行する。PRからダウンロードした版でランナー自身の処理を置き換えない。

```bash
export TOKAI_UNITY_EDITOR=/absolute/path/to/Editor/Unity
python3 Tools/PRQuality/quality_queue.py \
  --state /var/lib/tokai2-pr-quality \
  --unity-driver /opt/tokai2/Tools/PRQuality/unity_driver_linux.py
```

公開が明示的に承認された場合に限り、同じコマンドに `--publish --video-publisher /opt/tokai2/bin/publish-pr-video` を追加する。正常動画まで公開する場合は、専用Game Viewの実映像を確認してから `--publish-normal-video` を追加する。公開用の動画はすべて `game-view` の録画に限る。録画のみの依頼では動画は非公開のまま扱う。自動起動する場合はOSのタイマーからこのコマンドを呼ぶ（例: 10分おき）。ロックにより同時に複数のキューを走らせない。同一PRの同一SHAは再実行しない。原因を解消して再実行する場合は該当SHAの `result.json` だけを除く。過去のログと動画は消さない。公開設定・タイマー・ブランチの必須チェック設定はこのPRでは変更しない。

### 独自Unityドライバーの出力

引数は `作業ツリー headの40文字SHA Unityのバージョン 出力ディレクトリ`。実行終了時に `unity.json` と、同じディレクトリ内の動画を書き出す。一つでも正常操作が確認できた場合、`normal_video` を必ず指定する。`capture_scope` は Unity の Game View のみなら `game-view`、付属Linuxドライバーの専用Unity仮想画面なら `isolated-unity-editor`。物理デスクトップや別ウィンドウのキャプチャは対象外。`ffprobe` で正の長さ、横長16:9、縦向き回転なしを検査する。画面内で盤面とHUDが見えることは別途確認する。`executed: true` はEditorの実行結果とログがある場合のみ。動画は実際の再現から作る。正常に動いた回の証跡は不具合動画として再利用しない。

```json
{
  "head_sha": "0123456789abcdef0123456789abcdef01234567",
  "editor_version": "6000.6.6f1",
  "mode": "editor-play-mode",
  "executed": true,
  "capture_scope": "game-view",
  "normal_video": "normal-turn.mp4",
  "scenarios": [{"name": "配置と交代", "result": "pass"},
                {"name": "交代待ちに画面を回転", "result": "fail"}],
  "issues": [{"id": "UNITY-HUD-001", "title": "回転後の表示エラー",
    "steps": "交代画面を開き、縦から横に切り替える",
    "expected": "盤面全体が画面内に収まる", "actual": "コンソールに例外が出る",
    "video": "rotation.mp4"}]
}
```

この例は書式見本であり、実機での再現結果ではない。

## Codexから使う

このプロジェクトの `$tokai2-unity-pr-check` スキルで、Unity実機のPR検証と、正常・異常の両方の録画を行う。

## 検証と導入

`python3 -m unittest discover -s Tools/PRQuality -v` は証跡・権限範囲・結果分類を検証する。GitHub Actionsの `PR quality tools / harness-tests` はツールのテスト専用で、Unity実行の代わりではない。

有効化前に、動作するUnity環境で既知の成功例1件、録画が必要な失敗例1件、修正から再レビューに移る例1件を試し、PR上の動画を別セッションで開けることを確認する。必要なら最後に完了ステータスを人のマージ判断／必須チェックに接続する。
