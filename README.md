# LowkeyBox
**— a Minecraft-inspired jukebox for your desktop**

デスクトップの片隅に常駐し、自分の好きな音楽ファイルを静かに流せる軽量ミニ音楽プレイヤーです（Windows用）。  
A lightweight desktop mini music player for Windows that sits quietly in the corner of your screen and plays your local music files.

---

## 特徴 / Features
- **軽量・透過ウィンドウ**：作業の邪魔にならない小さな設計＆常時最前面表示対応
- **音に連動する音符アニメーション**：曲の音の立ち上がりに合わせて音符が浮かび上がります（オフ・一定間隔への切替も可能）
- **サブフォルダ対応**：`music` フォルダ内の楽曲（`.ogg` / `.mp3` / `.wav` / `.flac` / `.m4a`）を自動読み込み
- **設定の自動保存**：位置・サイズ・音量・シャッフル・リピート・UI表示状態を次回起動時に復元
- **タスクトレイ常駐＆日英対応**：トレイに隠して音楽だけ流せます。日本語 / English 切替対応

## 使い方 / How to Use
1. `LowkeyBox.exe` を起動し、▶ を押すとサンプル曲が流れます。  
   *(Launch `LowkeyBox.exe` and press ▶ to play the included sample track.)*
2. お手持ちの音楽ファイルを `music` フォルダ（サブフォルダ可）に入れます。  
   *(Place your audio files into the `music` folder. Subfolders are supported.)*
3. 右クリックメニューの「曲を再読み込み」を押すか、再起動すると反映されます。  
   *(Choose "Reload songs" in the right-click menu, or restart the app.)*

## 操作方法 / Controls
- **左クリック / Left Click**：再生・一時停止、曲送り、シャッフル、リピート切替
- **ドラッグ / Drag**：ウィンドウ移動、シークバー操作、音量調整
- **マウスホイール / Mouse Wheel**：音量調整（5%刻み）
- **右クリック / Right Click**：設定メニュー（最前面表示、PC起動時に開く、UI非表示、音符アニメーション、サイズ変更、言語切替、曲を再読み込み、曲フォルダを開く、終了）
- **トレイアイコン / Tray Icon**：左クリックで表示・非表示、右クリックで設定メニュー (Left click: show/hide, Right click: menu)
- **キーボード / Keyboard**：
  - `Space`：再生 / 一時停止 (Play / Pause)
  - `←` / `→`：前の曲 / 次の曲 (Previous / Next)
  - `↑` / `↓`：音量調整 (Volume Up / Down)
  - `S`：シャッフル切替 (Toggle Shuffle)
  - `R`：リピート切替 (Cycle Repeat)
  - `Esc`：終了 (Quit)

## ソースからビルド / Build from Source
[.NET 10 SDK](https://dotnet.microsoft.com/download) が必要です。 (Requires the .NET 10 SDK.)

    dotnet run -c Release

配布用のexe / Standalone release:

    dotnet publish -c Release -r win-x64 --self-contained true -p:PublishSingleFile=true -p:IncludeNativeLibrariesForSelfExtract=true -p:EnableCompressionInSingleFile=true -o release

## ライセンス・免責事項 / License & Disclaimer
- **Source Code**: [MIT License](LICENSE)
- **Third-Party Assets, Fonts & Libraries**: [Third-Party Notices](THIRD-PARTY-NOTICES.md)  
  ※ `jukebox.png` と `notes.png` は Minecraft の見た目に基づく画像で、素材の権利は Mojang AB / Microsoft Corporation に帰属します。MIT License の対象外です。
- **Contact / 連絡先**: [GitHub Issues](../../issues)
- **NOT AN OFFICIAL MINECRAFT PRODUCT. NOT APPROVED BY OR ASSOCIATED WITH MOJANG OR MICROSOFT.**  
  本ソフトウェアは個人制作の非公式ファンプロジェクトであり、Mojang Studios および Microsoft とは一切関係ありません。
