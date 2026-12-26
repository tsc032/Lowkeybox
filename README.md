# LowkeyBox

<img width="462" height="534" alt="lowkeybox" src="https://github.com/user-attachments/assets/585e79fb-f007-429a-9afb-26dd81e29af4" />

**— a Minecraft-inspired jukebox for your desktop**

デスクトップの片隅に常駐し、自分の好きな音楽ファイルを静かに流せる軽量ミニ音楽プレイヤーです（Windows用）。

A lightweight desktop mini music player for Windows that sits quietly in the corner of your screen and plays your local music files.

---

## 日本語

### 特徴

- **軽量・透過ウィンドウ**：作業の邪魔にならない小さな設計＆常時最前面表示対応
- **音に連動する音符アニメーション**：曲の音が急に大きくなる瞬間に合わせて音符が浮かびます（特に強い音では2個同時）
- **サブフォルダ対応**：`music` フォルダ内の楽曲（`.ogg` / `.mp3` / `.wav` / `.flac` / `.m4a`）を自動読み込み
- **設定の自動保存**：位置・サイズ・音量・シャッフル・リピート・UI表示状態を次回起動時に復元
- **タスクトレイ常駐＆日英対応**：トレイに隠して音楽だけ流せます。日本語 / English 切替対応

### ダウンロードと使い方

.NET のインストールは不要です。

1. [Releases](https://github.com/tsc032/Lowkeybox/releases) から最新のZIPをダウンロードして展開します。
2. `LowkeyBox.exe` を起動し、▶ を押すとサンプル曲が流れます。
3. 好きな曲を `music` フォルダ（サブフォルダ可）に入れ、右クリックの「曲を再読み込み」を押します。

※ 署名のないアプリのため、初回起動時にWindowsの警告が出る場合があります。

### 削除方法

アプリを終了して、`Uninstall.exe` を実行します。本体・設定・サンプル曲・スタートアップ登録を削除します。自分で入れた曲は残ります。

手動で削除する場合：

1. 右クリックメニューの「PC起動時に開く」をオフにして、アプリを終了します。
2. 展開したフォルダを削除します（残したい曲は先に移してください）。
3. 設定も消す場合は、`%APPDATA%\LowkeyBox` フォルダを削除します。

### 操作方法

- **左クリック**：再生・一時停止、曲送り、シャッフル、リピート切替
- **ドラッグ**：ウィンドウ移動、シークバー操作、音量調整
- **マウスホイール**：音量調整（5%刻み）
- **右クリック**：設定メニュー（最前面表示、PC起動時に開く、UI非表示、音符アニメーション、サイズ変更、言語切替、曲を再読み込み、曲フォルダを開く、終了）
- **トレイアイコン**：左クリックで表示・非表示、右クリックで設定メニュー

#### キーボード操作

| キー | 操作 |
|---|---|
| `Space` | 再生 / 一時停止 |
| `←` / `→` | 前の曲 / 次の曲 |
| `↑` / `↓` | 音量調整 |
| `S` | シャッフル切替 |
| `R` | リピート切替 |
| `Esc` | 終了 |

### アップデート方法

1. 最新版のZIPファイルをダウンロードします。
2. LowkeyBoxを終了します。
3. ダウンロードしたZIPファイルを展開して開き、中にあるファイルとフォルダをすべて選択します。
4. 選択したファイルとフォルダを、現在LowkeyBoxを使用しているフォルダにコピーします。
5. 同じ名前のファイルがある場合は、「ファイルを置き換える」を選択してください。

音楽ファイルと設定はそのまま引き継がれます。

### ソースからビルド

[.NET 10 SDK](https://dotnet.microsoft.com/download) が必要です。

```bash
dotnet run -c Release
```

#### 配布用exeの作成

Windowsで実行すると、`Uninstall.exe` も一緒に作られます。

```bash
dotnet publish -c Release -r win-x64 --self-contained true -p:PublishSingleFile=true -p:IncludeNativeLibrariesForSelfExtract=true -p:EnableCompressionInSingleFile=true -o release
```

### ライセンス・免責事項

- **ソースコード**：[MIT License](LICENSE)
- **サードパーティ素材・フォント・ライブラリ**：[Third-Party Notices](THIRD-PARTY-NOTICES.md)
- `jukebox.png` と `notes.png` はMinecraftの見た目に基づく画像で、素材の権利はMojang AB / Microsoft Corporationに帰属します。MIT Licenseの対象外です。
- **連絡先**：[GitHub Issues](https://github.com/tsc032/Lowkeybox/issues)

**本ソフトウェアはMinecraftの公式製品ではなく、Mojang StudiosおよびMicrosoftとは一切関係ありません。**

---

## English

### Features

- **Lightweight & Transparent Window**: A compact design that stays out of your way, with support for always-on-top mode.
- **Sound-Reactive Note Animation**: Musical notes float up in response to sudden increases in audio volume, two at a time on especially strong ones. During quieter sections, notes appear approximately every 2 seconds. You can also switch to a fixed interval or disable the animation entirely.
- **Subfolder Support**: Automatically loads music files from the `music` folder, including subfolders. Supported formats: `.ogg` / `.mp3` / `.wav` / `.flac` / `.m4a`.
- **Automatic Settings Persistence**: Restores window position, size, volume, shuffle, repeat, and UI visibility settings on the next launch.
- **System Tray & Bilingual Support**: Keep the music playing while LowkeyBox is hidden in the system tray. Supports Japanese and English.

### Download & Usage

No .NET installation is required.

1. Download the latest ZIP from [Releases](https://github.com/tsc032/Lowkeybox/releases) and extract it.
2. Run `LowkeyBox.exe` and press ▶ to play the sample track.
3. Add your favorite music to the `music` folder (subfolders are supported), then right-click and select **Reload Songs**.

*Windows may show a warning on first launch because the application is not code-signed.*

### Uninstall

Exit the application, then run `Uninstall.exe`. It removes the app, settings, sample track, and startup entry. Your own music files are kept.

To remove it manually:

1. Turn off **Run at Startup** from the right-click menu, then exit the application.
2. Delete the extracted folder. Move any music files you want to keep beforehand.
3. To remove your settings as well, delete the `%APPDATA%\LowkeyBox` folder.

### Controls

- **Left Click**: Play / Pause, Next Track, Shuffle, Repeat
- **Drag**: Move Window, Control Seek Bar, Adjust Volume
- **Mouse Wheel**: Adjust Volume (5% increments)
- **Right Click**: Open the settings menu (Always on Top, Run at Startup, Hide UI, Note Animation, Resize, Switch Language, Reload Songs, Open Music Folder, Quit)
- **Tray Icon**: Left-click to show or hide the window; right-click to open the settings menu.

#### Keyboard Shortcuts

| Key | Action |
|---|---|
| `Space` | Play / Pause |
| `←` / `→` | Previous / Next Track |
| `↑` / `↓` | Adjust Volume |
| `S` | Toggle Shuffle |
| `R` | Cycle Repeat Mode |
| `Esc` | Quit |

### How to update

1. Download the latest ZIP file.
2. Quit LowkeyBox.
3. Extract and open the downloaded ZIP file, then select all files and folders inside.
4. Copy the selected files and folders into your existing LowkeyBox folder.
5. If Windows asks whether to replace files with the same names, select **Replace the files in the destination**.

Your music files and settings will be preserved.

### Build from Source

Requires the [.NET 10 SDK](https://dotnet.microsoft.com/download).

```bash
dotnet run -c Release
```

#### Create a Standalone Executable

On Windows, this also builds `Uninstall.exe`.

```bash
dotnet publish -c Release -r win-x64 --self-contained true -p:PublishSingleFile=true -p:IncludeNativeLibrariesForSelfExtract=true -p:EnableCompressionInSingleFile=true -o release
```

### License & Disclaimer

- **Source Code**: [MIT License](LICENSE)
- **Third-Party Assets, Fonts & Libraries**: [Third-Party Notices](THIRD-PARTY-NOTICES.md)
- `jukebox.png` and `notes.png` are based on Minecraft's visual style. All rights to these assets belong to Mojang AB / Microsoft Corporation. They are not covered by the MIT License.
- **Contact**: [GitHub Issues](https://github.com/tsc032/Lowkeybox/issues)

**NOT AN OFFICIAL MINECRAFT PRODUCT. NOT APPROVED BY OR ASSOCIATED WITH MOJANG STUDIOS OR MICROSOFT.**
