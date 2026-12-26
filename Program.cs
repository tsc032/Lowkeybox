using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Drawing.Text;
using System.Runtime.InteropServices;
using System.Collections.Concurrent;
using NAudio.Vorbis;
using NAudio.Wave;

static class Program
{
    [STAThread]
    static void Main()
    {
        // 二重起動を防ぐ
        using var mutex = new Mutex(true, @"Local\LowkeyBox", out bool first);
        if (!first) return;
        ApplicationConfiguration.Initialize();
        Application.Run(new JukeboxForm());
    }
}

sealed class JukeboxForm : Form
{
    const int W = 200, H = 304;
    static readonly string[] Exts = { ".ogg", ".mp3", ".wav", ".flac", ".m4a" };

    static readonly Rectangle _prev = new(13, 254, 30, 28), _play = new(49, 254, 30, 28),
                     _next = new(85, 254, 30, 28), _shuf = new(121, 254, 30, 28), _rep = new(157, 254, 30, 28),
                     _bar = new(14, 243, 172, 7), _vol = new(34, 291, 112, 7);
    static readonly Rectangle[] Buttons = { _prev, _play, _next, _shuf, _rep };
    static readonly ImageAttributes[] Fades = Enumerable.Range(0, 13).Select(i =>
    {
        var a = new ImageAttributes();
        a.SetColorMatrix(new ColorMatrix { Matrix33 = i / 12f });
        return a;
    }).ToArray();
    static readonly string SettingsPath = Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "LowkeyBox", "settings.json");
    Surface _surface = null!, _bg = null!;
    readonly Graphics _lg;
    List<string> _all = new();
    bool _shuffle, _volDrag;
    float _volume = 0.8f;
    int _lastFill = -1;
    string? _titleFile;
    string _title = "";
    float _titleWidth;
    readonly PrivateFontCollection _fonts = new();
    readonly Bitmap _layer = new(W, H, PixelFormat.Format32bppPArgb);
    int _hover = -1;
    double? _drag;
    double _base;
    bool _animate = true;
    static readonly float[] Sizes = { 0.5f, 0.75f, 1f, 1.5f };
    int _size = 2; // 100%
    float _scroll;
    bool _overflow;
    McMenu? _menu;
    readonly NotifyIcon _tray = new() { Text = "LowkeyBox" };
    bool _hideUi;
    readonly System.Windows.Forms.Timer _anim = new() { Interval = 33 }, _repair = new() { Interval = 500 };
    readonly List<Note> _notes = new();
    readonly Random _rng = new();
    readonly Image _box, _sheet;
    float _scale;
    readonly string _music;
    readonly Font _ui;

    List<string> _list = new();
    int _index;
    WaveOutEvent? _out;
    WaveStream? _reader;
    (string Ja, string En)? _error;
    bool _en;
    string T(string ja, string en) => _en ? en : ja;
    static readonly string[] Percent = Enumerable.Range(0, 101).Select(i => i + "%").ToArray();
    OnsetMeter? _meter;
    bool _sync = true; // true: 曲の音に合わせる / false: 本家風 (1秒ごと)
    double _lastNote;

    record struct Note(float X, float Y, float Age, int Color);

    bool Playing => !_pausing && _out?.PlaybackState == PlaybackState.Playing;
    // フェード(0.2秒)が先読み分(約0.15秒)を抜けてから実際に止める
    readonly System.Windows.Forms.Timer _fade = new() { Interval = 400 };
    bool _pausing, _loading;
    int _generation; // 読み込みの取り消し用
    bool Active => Playing || (_loading && _autoPlay);
    bool _played; // 今の曲を一度でも再生したか
    bool _autoPlay; // 読み込み後すぐ再生するか (false は先読みだけ)
    int _repeat = 1; // 0: オフ / 1: 全曲 / 2: 1曲

    public JukeboxForm()
    {
        Text = "LowkeyBox";
        FormBorderStyle = FormBorderStyle.None;
        TopMost = true;
        KeyPreview = true;
        _scale = DeviceDpi / 96f;
        ClientSize = new Size((int)(W * _scale), (int)(H * _scale));
        var screen = Screen.PrimaryScreen!.WorkingArea;
        StartPosition = FormStartPosition.Manual;
        Location = new Point(screen.Right - Width - 16, screen.Bottom - Height - 16);

        SetStyle(ControlStyles.Opaque | ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint, true);
        using (var s = Resource("app.ico")) Icon = new Icon(s, 256, 256);
        using (var s = Resource("font.ttf"))
        {
            var data = new byte[s.Length];
            s.ReadExactly(data);
            var mem = Marshal.AllocCoTaskMem(data.Length); // 終了まで保持
            Marshal.Copy(data, 0, mem, data.Length);
            _fonts.AddMemoryFont(mem, data.Length);
        }
        _ui = new Font(_fonts.Families[0], 16, GraphicsUnit.Pixel);
        _box = LoadImage("jukebox.png");
        _sheet = LoadImage("notes.png");
        _lg = Graphics.FromImage(_layer);
        _lg.TextRenderingHint = TextRenderingHint.SingleBitPerPixelGridFit;
        // exe の隣の music を優先し、なければカレントフォルダ (dotnet run 用)
        _music = Path.Combine(AppContext.BaseDirectory, "music");
        // dotnet run ではプロジェクト側の music を使う (bin にはサンプル曲だけがコピーされる)
        var here = Path.Combine(Environment.CurrentDirectory, "music");
        bool inProject = File.Exists(Path.Combine(Environment.CurrentDirectory, "LowkeyBox.csproj"));
        if (Directory.Exists(here) && (inProject || !Directory.Exists(_music))) _music = here;
        // スタートアップ起動では、登録時の music フォルダを引数で受け取る
        var args = Environment.GetCommandLineArgs();
        if (args.Length > 1 && Directory.Exists(args[1])) _music = args[1];

        _repair.Tick += (_, _) => Present(); // 画像の再転送のみ (再描画はしない)
        _anim.Tick += (_, _) => Animate();
        using (var s = Resource("tray.ico")) _tray.Icon = new Icon(s, SystemInformation.SmallIconSize);
        _tray.MouseClick += (_, e) =>
        {
            if (e.Button == MouseButtons.Left) ToggleWindow();
            else if (e.Button == MouseButtons.Right) ShowMenu();
        };
        _tray.Visible = true;
        _fade.Tick += (_, _) => FinishPause();
        var s0 = LoadSettings();
        _volume = Math.Clamp(s0.Volume, 0f, 1f);
        _en = s0.English; _shuffle = s0.Shuffle; _repeat = Math.Clamp(s0.Repeat, 0, 2); _animate = s0.Animate; _sync = s0.Sync; _hideUi = s0.HideUi;
        TopMost = s0.TopMost;
        _size = Math.Clamp(s0.Size, 0, Sizes.Length - 1);
        _scale = DeviceDpi / 96f * Sizes[_size];
        ClientSize = new Size((int)(W * _scale), (int)(H * _scale));
        Location = new Point(screen.Right - Width - 16, screen.Bottom - Height - 16);
        if (s0.X is int sx && s0.Y is int sy &&
            Screen.AllScreens.Any(m => m.WorkingArea.Contains(sx + Width / 2, sy + Height / 2)))
            Location = new Point(sx, sy);
        CreateSurfaces();
        LoadList();
    }

    static Settings LoadSettings()
    {
        try { return System.Text.Json.JsonSerializer.Deserialize<Settings>(File.ReadAllText(
            File.Exists(SettingsPath) ? SettingsPath : SettingsPath.Replace("LowkeyBox", "MinecraftJukebox"))) ?? new(); } // 旧版の設定も読む
        catch (Exception) { return new(); } // 初回や壊れたファイルは初期値
    }

    protected override void OnFormClosing(FormClosingEventArgs e)
    {
        try
        {
            Directory.CreateDirectory(Path.GetDirectoryName(SettingsPath)!);
            File.WriteAllText(SettingsPath, System.Text.Json.JsonSerializer.Serialize(new Settings
            {
                Volume = _volume, Shuffle = _shuffle, Animate = _animate, Sync = _sync,
                HideUi = _hideUi, English = _en, Repeat = _repeat, TopMost = TopMost, Size = _size, X = Left, Y = Top
            }));
        }
        catch (Exception) { /* 保存できなくても終了する */ }
        base.OnFormClosing(e);
    }

    // サイズが変わったときだけ、描画先と拡大縮小済みの背景を作る
    void CreateSurfaces()
    {
        _surface?.Dispose();
        _bg?.Dispose();
        _surface = new Surface(ClientSize.Width, ClientSize.Height);
        _bg = new Surface(ClientSize.Width, ClientSize.Height);
        _bg.G.ScaleTransform(_scale, _scale);
        _bg.G.InterpolationMode = InterpolationMode.HighQualityBicubic;
        _bg.G.DrawImage(_box, 20, 60, 160, 160);
    }

    protected override CreateParams CreateParams
    {
        get { var p = base.CreateParams; p.ExStyle |= 0x80000; /* WS_EX_LAYERED */ return p; }
    }

    protected override void OnShown(EventArgs e)
    {
        base.OnShown(e);
        UpdateEffects();
        if (_list.Count > 0) StartTrack(1, false); // 最初の ▶ を待たせない
    }

    static Stream Resource(string name) => typeof(JukeboxForm).Assembly.GetManifestResourceStream(name)!;

    static Image LoadImage(string name)
    {
        using var stream = Resource(name);
        using var source = Image.FromStream(stream);
        return new Bitmap(source);
    }

    void ShowMenu()
    {
        _menu?.Close();
        _menu = new McMenu(Rows, _ui, DeviceDpi / 96f);
        _menu.FormClosed += (_, _) => _menu = null;
        _menu.ShowAt(Visible ? this : null, Cursor.Position);
    }

    List<Row> Rows()
    {
        var rows = new List<Row>
        {
            new(T("最前面表示", "Always on top"), () => TopMost = !TopMost, TopMost),
            new(T("PC起動時に開く", "Run at startup"), ToggleStartup, RunsAtStartup()),
            new(T("UI非表示", "Hide UI"), () => { _hideUi = !_hideUi; _drag = null; Hover(-1); Render(); }, _hideUi),
            new(T("音符アニメーション", "Note animation"), () => { _animate = !_animate; _notes.Clear(); UpdateEffects(); }, _animate)
        };
        if (_animate) rows.Add(new(T("└ 音符を曲に合わせる", "└ Sync notes to music"), () => { _sync = !_sync; UpdateEffects(); }, _sync));
        rows.AddRange(new Row[]
        {
            Row.Line,
            new(T("サイズ", "Size"), Choices: new[] { "50%", "75%", "100%", "150%" }, Selected: _size, Choose: ApplyPreset),
            new("言語 / Language", Choices: new[] { "日本語", "English" }, Selected: _en ? 1 : 0, Choose: i => { _en = i == 1; Render(); }),
            Row.Line,
            new(T("曲を再読み込み", "Reload songs"), Reload, Close: true),
            new(T("曲フォルダを開く", "Open music folder"), OpenMusicFolder, Close: true),
            Row.Line,
            new(T("終了", "Quit"), Close, Close: true)
        });
        return rows;
    }

    // 右下の位置を保ったまま拡大・縮小する
    void ApplyPreset(int size)
    {
        var corner = new Point(Right, Bottom);
        var area = Screen.FromControl(this).WorkingArea;
        _size = size;
        _scale = DeviceDpi / 96f * Sizes[size];
        ClientSize = new Size((int)(W * _scale), (int)(H * _scale));
        Location = new Point(Math.Max(area.Left, corner.X - Width), Math.Max(area.Top, corner.Y - Height));
        CreateSurfaces();
        Render();
    }

    void OpenOutput()
    {
        _fade.Stop();
        _pausing = false;
        if (_out != null) { _out.PlaybackStopped -= OnStopped; _out.Dispose(); _out = null; }
        _meter = new OnsetMeter((ISampleProvider)_reader!) { Volume = _volume * _volume };
        _base = _reader!.CurrentTime.TotalSeconds;
        _lastNote = -10;
        _out = new WaveOutEvent { DesiredLatency = 150, NumberOfBuffers = 3 };
        _out.Init(_meter);
        _out.PlaybackStopped += OnStopped;
    }

    // 出力を作り直して、先読み済みの音を捨てる
    void Seek(double ratio)
    {
        if (_reader == null || _out == null) return;
        bool play = Playing;
        try
        {
            _reader.CurrentTime = TimeSpan.FromSeconds(_reader.TotalTime.TotalSeconds * Math.Clamp(ratio, 0, 0.995));
            OpenOutput();
            if (play) _out!.Play();
        }
        catch (Exception) { StopTrack(); _error = ("シークできません", "Seek failed"); }
        UpdateEffects();
    }

    // 出力を開いてから実際に聞こえた曲の長さ (秒)。一時停止で送った無音は除く
    double Played => Math.Max(0, _out!.GetPosition() / (double)_out.OutputWaveFormat.AverageBytesPerSecond
                               - (_meter?.SilentSeconds ?? 0));

    double Progress => _out == null || _reader == null || _reader.TotalTime.TotalSeconds <= 0 ? 0
        : Math.Clamp((_base + Played)
                     / _reader.TotalTime.TotalSeconds, 0, 1);

    // 画面共有の選択画面などが描画を要求しても、白で塗らせない
    protected override void WndProc(ref Message m)
    {
        switch (m.Msg)
        {
            case 0x0014: m.Result = 1; return; // WM_ERASEBKGND
            case 0x000F: ValidateRect(Handle, IntPtr.Zero); Present(); return; // WM_PAINT
            case 0x0317 when _surface != null: // WM_PRINT
            case 0x0318 when _surface != null: // WM_PRINTCLIENT
                using (var g = Graphics.FromHdc(m.WParam)) g.DrawImage(_surface.Image, 0, 0, _surface.Size.Width, _surface.Size.Height);
                BeginInvoke(Present);
                return;
        }
        base.WndProc(ref m);
    }

    void LoadList()
    {
        _all = new();
        try
        {
            Directory.CreateDirectory(_music);
            // サブフォルダの曲も読み込む
            _all.AddRange(Directory.EnumerateFiles(_music, "*", new EnumerationOptions { RecurseSubdirectories = true })
                .Where(f => Exts.Contains(Path.GetExtension(f).ToLowerInvariant()))
                .OrderBy(f => f, StringComparer.OrdinalIgnoreCase));
        }
        catch (Exception) { /* 読めない場合は「曲がありません」になる */ }
        _error = null;
        Reorder(null);
    }

    // シャッフル時は並びを混ぜる (再生中の曲は先頭に残す)
    void Reorder(string? current)
    {
        var files = _all.ToArray();
        if (_shuffle)
        {
            _rng.Shuffle(files);
            int at = Array.IndexOf(files, current);
            if (at > 0) (files[0], files[at]) = (files[at], files[0]);
        }
        _list = files.ToList();
        _index = Math.Max(0, current == null ? 0 : _list.IndexOf(current));
    }

    void CycleRepeat()
    {
        _repeat = (_repeat + 1) % 3;
        Render();
    }

    void ToggleShuffle()
    {
        var current = _list.Count > 0 && _played ? _list[_index] : null;
        _shuffle = !_shuffle;
        Reorder(current);
        if (current == null && _list.Count > 0) StartTrack(1, false); // 未再生なら選び直して先読み
        else Render();
    }

    void SetVolume(double value)
    {
        _volume = (float)Math.Clamp(value, 0, 1);
        if (_meter != null) _meter.Volume = _volume * _volume;
        Render();
    }

    void Reload()
    {
        bool resume = Active;
        StopTrack();
        LoadList();
        StartTrack(1, resume);
    }

    const string RunKey = @"Software\Microsoft\Windows\CurrentVersion\Run";

    static bool RunsAtStartup()
    {
        try
        {
            using var key = Microsoft.Win32.Registry.CurrentUser.OpenSubKey(RunKey);
            return key?.GetValue("LowkeyBox") != null;
        }
        catch (Exception) { return false; }
    }

    void ToggleStartup()
    {
        try
        {
            using var key = Microsoft.Win32.Registry.CurrentUser.CreateSubKey(RunKey);
            if (RunsAtStartup()) key.DeleteValue("LowkeyBox", false);
            else key.SetValue("LowkeyBox", $"\"{Environment.ProcessPath}\" \"{_music}\"");
        }
        catch (Exception) { /* 登録できない場合はチェックが付かない */ }
    }

    void OpenMusicFolder()
    {
        try
        {
            Directory.CreateDirectory(_music);
            System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo(_music) { UseShellExecute = true });
        }
        catch (Exception) { /* 開けなくても再生は続ける */ }
    }

    void StopTrack()
    {
        _generation++;
        _played = false;
        _loading = false;
        _fade.Stop();
        _pausing = false;
        if (_out != null) { _out.PlaybackStopped -= OnStopped; _out.Dispose(); _out = null; }
        _reader?.Dispose();
        _reader = null;
    }

    // 開けないファイルは飛ばす (最大で一周)
    // ファイルと出力の開閉は裏で行い、その間も画面(音符)を止めない
    async void StartTrack(int step = 1, bool play = true)
    {
        _autoPlay = _played = play;
        var oldOut = _out;
        var oldReader = _reader;
        if (oldOut != null) oldOut.PlaybackStopped -= OnStopped;
        _out = null; _reader = null; _meter = null;
        _fade.Stop();
        _pausing = false;
        _error = null;
        _loading = true;
        int id = ++_generation, index = _index;
        var files = _list.ToArray();
        // 通知が画面側に届くように、出力は画面のスレッドで作る
        var output = new WaveOutEvent { DesiredLatency = 150, NumberOfBuffers = 3 };
        output.PlaybackStopped += OnStopped;
        UpdateEffects();

        WaveStream? reader = null;
        OnsetMeter? meter = null;
        await Task.Run(() =>
        {
            try { oldOut?.Dispose(); oldReader?.Dispose(); }
            catch (Exception) { /* 閉じる失敗は無視して次の曲へ */ }
            for (int tries = 0; tries < files.Length && meter == null; tries++)
            {
                try
                {
                    var file = files[index];
                    reader = file.EndsWith(".ogg", StringComparison.OrdinalIgnoreCase)
                        ? new VorbisWaveReader(file) : new AudioFileReader(file);
                    var m = new OnsetMeter((ISampleProvider)reader);
                    output.Init(m);
                    meter = m;
                }
                catch (Exception)
                {
                    reader?.Dispose();
                    reader = null;
                    index = (index + step + files.Length) % files.Length;
                }
            }
        });

        if (id != _generation || IsDisposed) { output.Dispose(); reader?.Dispose(); return; } // 別の操作が先に来た
        _loading = false;
        try
        {
            if (meter == null) throw new InvalidOperationException();
            meter.Volume = _volume * _volume;
            _index = index; _reader = reader; _meter = meter; _out = output;
            _base = 0;
            _lastNote = -10;
            if (_autoPlay) output.Play(); // 読み込み中に ▶ が押された場合も含む
        }
        catch (Exception)
        {
            output.Dispose();
            _out = null;
            if (files.Length > 0) _error = ("再生できません", "Can't play"); // 空なら「曲がありません」
        }
        UpdateEffects();
    }

    // フェードが終わったら、出力は残したまま一時停止する (すぐ終わる)
    void FinishPause()
    {
        _fade.Stop();
        if (!_pausing || _out == null) return;
        _out.Pause();
        _pausing = false;
        UpdateEffects();
    }

    void OnStopped(object? sender, StoppedEventArgs e)
    {
        if (sender != _out) return; // 切替前の曲からの通知は無視
        if (e.Exception != null) { StopTrack(); _error = ("再生エラー", "Playback error"); UpdateEffects(); }
        else if (_pausing) Skip(1, false); // 一時停止の操作中に曲が終わった
        else if (_repeat == 2) StartTrack();
        else if (_repeat == 0 && _index == _list.Count - 1) { _index = 0; StartTrack(1, false); }
        else Skip(1, true);
    }

    void TogglePlay()
    {
        if (_loading)
        {
            if (_autoPlay) { StopTrack(); UpdateEffects(); } // 再生を取り消す
            else _autoPlay = _played = true;                           // 先読みが終わりしだい再生
            return;
        }
        if (_out == null) { StartTrack(); return; }
        if (_pausing) { _pausing = false; _fade.Stop(); _meter!.Target = 1; } // 止まる前に再開
        else if (Playing) { _pausing = true; _meter!.Target = 0; _fade.Start(); }
        else { _meter!.Target = 1; _out.Play(); _played = true; }
        UpdateEffects();
    }

    void Skip(int step, bool play)
    {
        if (_list.Count == 0) return;
        _index = (_index + step + _list.Count) % _list.Count;
        if (play) StartTrack(step);
        else StartTrack(step, false); // 停止中は次の曲を先読みする
    }

    // 再生中だけ描画ループを動かす
    void UpdateEffects()
    {
        UpdateTray();
        if (_meter != null) _meter.Analyze = Visible && _animate && _sync;
        // トレイに隠している間は描画用のタイマーを両方止める
        if (Visible && Playing) { _repair.Stop(); _anim.Start(); }
        else if (Visible && _notes.Count > 0) { _repair.Stop(); _anim.Start(); } // 出ている音符が消えるまで動かす
        else { _anim.Stop(); _notes.Clear(); if (Visible) _repair.Start(); else _repair.Stop(); }
        Render();
    }

    void ToggleWindow()
    {
        _menu?.Close();
        _drag = null; _volDrag = false; _hover = -1;
        if (Visible) Hide(); else { Show(); Activate(); }
        UpdateEffects();
    }

    void UpdateTray()
    {
        var text = _out != null && _list.Count > 0
            ? "LowkeyBox - " + Path.GetFileNameWithoutExtension(_list[_index]) : "LowkeyBox";
        _tray.Text = text.Length > 63 ? text[..62] + "…" : text;
    }

    void Animate()
    {
        if (Playing && _out != null && _meter != null)
        {
            if (_overflow) _scroll += _anim.Interval * 0.03f; // 約 30px/秒
            // 実際にスピーカーから出た位置 (秒)
            double now = Played;
            bool hit = false, strong = false;
            while (_meter.Onsets.TryPeek(out var t) && t.Time <= now) { _meter.Onsets.TryDequeue(out _); hit = true; strong |= t.Strong; }

            // 曲に合わせる場合も、静かな部分では 2 秒ごとに出す
            bool spawn = _sync ? (hit && now - _lastNote >= 0.2) || now - _lastNote >= 2.0 : now - _lastNote >= 1.0;
            if (_animate && spawn && _notes.Count < 8)
            {
                // 本家のジュークボックスは先頭の 4 色
                int color = _rng.Next(_sync ? 24 : 4);
                if (_sync && strong && _notes.Count <= 6)
                {
                    // 強い音は左右に 2 個、色を変えて出す
                    _notes.Add(new Note(_rng.Next(55, 76), 54, 0, color));
                    _notes.Add(new Note(_rng.Next(106, 127), 54, 0, (color + 12) % 24));
                }
                else _notes.Add(new Note(_rng.Next(68, 115), 54, 0, color));
                _lastNote = now;
            }
        }

        bool moving = _notes.Count > 0;
        for (int i = _notes.Count - 1; i >= 0; i--)
        {
            var n = _notes[i];
            n = n with { Y = n.Y - 1.2f, Age = n.Age + 0.033f };
            if (n.Age >= 1.3f) _notes.RemoveAt(i); else _notes[i] = n;
        }
        // 見た目が変わるときだけ描き直す
        if (moving || (_overflow && _scroll > 45) || (!_hideUi && (int)(170 * Progress) != _lastFill)) Render();
        if (!Playing && _notes.Count == 0) { _anim.Stop(); _repair.Start(); }
    }

    void Render()
    {
        if (!IsHandleCreated || !Visible || _surface == null) return;
        var g = _surface.G;
        var all = new Rectangle(Point.Empty, _surface.Size);
        g.ResetTransform();
        g.InterpolationMode = InterpolationMode.NearestNeighbor;
        g.PixelOffsetMode = PixelOffsetMode.Half;
        g.CompositingMode = CompositingMode.SourceCopy;
        g.DrawImage(_bg.Image, all, all, GraphicsUnit.Pixel);
        g.CompositingMode = CompositingMode.SourceOver;
        g.ScaleTransform(_scale, _scale);
        int cw = _sheet.Width / 24;
        foreach (var n in _notes)
            g.DrawImage(_sheet, new Rectangle((int)n.X, (int)n.Y, cw, _sheet.Height), n.Color * cw, 0, cw, _sheet.Height,
                GraphicsUnit.Pixel, Fades[(int)(Math.Clamp((1.3f - n.Age) / 0.4f, 0, 1) * 12)]);

        if (_hideUi) _overflow = false;
        else
        {
            DrawUi(_lg);
            g.ResetTransform();
            g.InterpolationMode = _scale < 1 ? InterpolationMode.HighQualityBilinear : InterpolationMode.NearestNeighbor;
            g.DrawImage(_layer, all, 0, 0, W, H, GraphicsUnit.Pixel);
        }
        if (Playing)
        {
            int interval = _animate || _overflow ? 33 : 200;
            if (_anim.Interval != interval) _anim.Interval = interval;
        }
        Present();
    }

    void DrawUi(Graphics g)
    {
        g.Clear(Color.Transparent);
        Mc.Box(g, new Rectangle(12, 219, 176, 21), Color.FromArgb(240, 16, 0, 16), Color.FromArgb(80, 0, 255));
        var file = _error is { } err ? T(err.Ja, err.En)
            : _list.Count == 0 ? T("musicに曲を入れてね", "Add songs to music") : _list[_index];
        if (file != _titleFile)
        {
            _titleFile = file;
            _title = Path.GetFileNameWithoutExtension(file);
            _titleWidth = Mc.Measure(g, _ui, _title);
            _scroll = 0;
        }
        _overflow = _titleWidth > 164;
        if (!_overflow) Mc.Text(g, _ui, _title, new RectangleF(15, 220, 170, 20), Color.White);
        else
        {
            float loop = _titleWidth + 32, x = 17 - (int)(Math.Max(0, _scroll - 45) % loop);
            g.SetClip(new Rectangle(16, 221, 168, 18));
            for (int i = 0; i < 2; i++)
                Mc.Text(g, _ui, _title, new RectangleF(x + i * loop, 220, _titleWidth + 4, 20), Color.White, StringAlignment.Near);
            g.ResetClip();
        }

        var green = Mc.B(Color.FromArgb(128, 255, 32));
        void Gauge(Rectangle r, int fill)
        {
            g.FillRectangle(Brushes.Black, r);
            g.FillRectangle(Mc.B(Color.FromArgb(45, 62, 30)), r.X + 1, r.Y + 1, r.Width - 2, 5);
            g.FillRectangle(green, r.X + 1, r.Y + 1, fill, 5);
            g.FillRectangle(Mc.B(Color.FromArgb(70, 0, 0, 0)), r.X + 1, r.Y + 4, r.Width - 2, 2);
            for (int x = r.X + 10; x < r.Right - 1; x += 10) g.FillRectangle(Brushes.Black, x, r.Y + 1, 1, 5);
        }
        _lastFill = (int)(170 * Progress);
        Gauge(_bar, _drag is { } d ? (int)(170 * d) : _lastFill);
        Gauge(_vol, (int)((_vol.Width - 2) * _volume));
        Mc.Box(g, new Rectangle(149, 285, 43, 19), Color.FromArgb(240, 16, 0, 16), Color.FromArgb(80, 0, 255));
        Mc.Text(g, _ui, Percent[(int)Math.Round(_volume * 100)], new Rectangle(150, 285, 41, 18), Color.White);
        // スピーカー
        g.FillRectangle(Brushes.Black, 12, 287, 18, 15);
        g.FillRectangle(Brushes.White, 14, 292, 4, 5);
        for (int c = 0; c < 3; c++) g.FillRectangle(Brushes.White, 18 + c * 2, 292 - c * 2, 2, 5 + c * 4);
        if (_volume > 0) g.FillRectangle(Brushes.White, 26, 291, 2, 7);

        for (int i = 0; i < Buttons.Length; i++)
        {
            var r = Buttons[i];
            bool hot = i == _hover;
            Mc.Button(g, r, hot);
            var color = hot ? Color.FromArgb(255, 255, 160) : Color.White;
            var brush = Mc.B((i == 3 && _shuffle) || (i == 4 && _repeat > 0) ? Color.FromArgb(128, 255, 32) : color);
            int cx = r.X + r.Width / 2, cy = r.Y + r.Height / 2;
            void Triangle(int x, int dir)
            {
                for (int c = 0; c < 4; c++) g.FillRectangle(brush, x + dir * c * 2, cy - 8 + c * 2, 2, 16 - c * 4);
            }
            if (i == 0) { g.FillRectangle(brush, cx - 7, cy - 8, 3, 16); Triangle(cx + 4, -1); }
            else if (i == 2) { Triangle(cx - 6, 1); g.FillRectangle(brush, cx + 4, cy - 8, 3, 16); }
            else if (i == 4)
            {
                // 輪になった矢印 (1曲リピートは中央に 1)
                g.FillRectangle(brush, cx - 8, cy - 6, 14, 2);
                g.FillRectangle(brush, cx - 8, cy - 4, 2, 6);
                g.FillRectangle(brush, cx - 6, cy + 5, 14, 2);
                g.FillRectangle(brush, cx + 6, cy - 1, 2, 6);
                g.FillRectangle(brush, cx + 4, cy - 8, 2, 6);
                g.FillRectangle(brush, cx - 6, cy + 3, 2, 6);
                if (_repeat == 2) { g.FillRectangle(brush, cx - 1, cy - 2, 2, 6); g.FillRectangle(brush, cx - 2, cy - 1, 1, 2); }
            }
            else if (i == 3)
            {
                // 交差する 2 本の矢印
                for (int c = 0; c < 6; c++)
                {
                    g.FillRectangle(brush, cx - 8 + c * 2, cy - 5 + c * 2, 3, 2);
                    g.FillRectangle(brush, cx - 8 + c * 2, cy + 5 - c * 2, 3, 2);
                }
                foreach (int y in Arrows) { g.FillRectangle(brush, cx + 4, cy + y - 2, 2, 6); g.FillRectangle(brush, cx + 6, cy + y, 2, 2); }
            }
            else if (Playing) { g.FillRectangle(brush, cx - 6, cy - 8, 4, 16); g.FillRectangle(brush, cx + 2, cy - 8, 4, 16); }
            else Triangle(cx - 4, 1);
        }
    }
    static readonly int[] Arrows = { -5, 5 };

    Point Logical(MouseEventArgs e) => new((int)(e.X / _scale), (int)(e.Y / _scale));
    double Ratio(Point p) => Math.Clamp((p.X - _bar.X) / (double)_bar.Width, 0, 1);

    void Hover(int index)
    {
        if (index == _hover) return;
        _hover = index;
        Cursor = index >= 0 ? Cursors.Hand : Cursors.Default;
        Render();
    }

    protected override void OnMouseMove(MouseEventArgs e)
    {
        base.OnMouseMove(e);
        var p = Logical(e);
        if (_hideUi) return;
        if (_volDrag) { SetVolume((p.X - _vol.X) / (double)_vol.Width); return; }
        if (_drag != null) { _drag = Ratio(p); Render(); return; }
        int over = -1;
        for (int i = 0; i < Buttons.Length; i++) if (Buttons[i].Contains(p)) over = i;
        Hover(over);
    }

    protected override void OnMouseLeave(EventArgs e) { base.OnMouseLeave(e); Hover(-1); }

    protected override void OnMouseDown(MouseEventArgs e)
    {
        base.OnMouseDown(e);
        if (e.Button != MouseButtons.Left) return;
        var p = Logical(e);
        if (_hideUi) { ReleaseCapture(); SendMessage(Handle, 0xA1, 2, 0); }
        else if (_prev.Contains(p)) Skip(-1, Active);
        else if (_play.Contains(p)) TogglePlay();
        else if (_next.Contains(p)) Skip(1, Active);
        else if (_shuf.Contains(p)) ToggleShuffle();
        else if (_rep.Contains(p)) CycleRepeat();
        else if (Rectangle.Inflate(_vol, 0, 3).Contains(p)) { _volDrag = true; SetVolume((p.X - _vol.X) / (double)_vol.Width); }
        else if (Rectangle.Inflate(_bar, 0, 3).Contains(p)) { if (_out != null) { _drag = Ratio(p); Render(); } }
        else { ReleaseCapture(); SendMessage(Handle, 0xA1, 2, 0); } // ドラッグ移動
    }

    protected override void OnMouseUp(MouseEventArgs e)
    {
        base.OnMouseUp(e);
        if (e.Button == MouseButtons.Right) { ShowMenu(); return; }
        _volDrag = false;
        if (e.Button != MouseButtons.Left || _drag is not { } ratio) return;
        _drag = null;
        Seek(ratio);
        Render();
    }

    protected override void OnMouseWheel(MouseEventArgs e) { base.OnMouseWheel(e); SetVolume(_volume + Math.Sign(e.Delta) * 0.05); }

    protected override void OnKeyDown(KeyEventArgs e)
    {
        base.OnKeyDown(e);
        if (e.KeyCode == Keys.S) ToggleShuffle();
        if (e.KeyCode == Keys.R) CycleRepeat();
        if (e.KeyCode is Keys.Up or Keys.Down) SetVolume(_volume + (e.KeyCode == Keys.Up ? 0.05 : -0.05));
        if (e.KeyCode == Keys.Space) TogglePlay();
        else if (e.KeyCode == Keys.Left) Skip(-1, Active);
        else if (e.KeyCode == Keys.Right) Skip(1, Active);
        else if (e.KeyCode == Keys.Escape) Close();
    }

    protected override void OnFormClosed(FormClosedEventArgs e)
    {
        _repair.Dispose();
        _anim.Dispose();
        StopTrack();
        _tray.Visible = false;
        _tray.Dispose(); // 残骸アイコンを残さない
        _lg.Dispose();
        _surface?.Dispose();
        _bg?.Dispose();
        _surface = _bg = null!; // 破棄後の再描画要求では使わない
        base.OnFormClosed(e);
    }

    // 透過ウィンドウへ画像をピクセル単位の透明度つきで転送
    void Present()
    {
        if (!IsHandleCreated || IsDisposed || _surface == null) return;
        var size = _surface.Size;
        var src = Point.Empty;
        var dst = Location;
        var blend = new Blend { Alpha = 255, Format = 1 };
        UpdateLayeredWindow(Handle, IntPtr.Zero, ref dst, ref size, _surface.Dc, ref src, 0, ref blend, 2);
    }

    [DllImport("user32.dll")] static extern bool ReleaseCapture();
    [DllImport("user32.dll")] static extern bool ValidateRect(IntPtr hwnd, IntPtr rect);
    [DllImport("user32.dll")] static extern IntPtr SendMessage(IntPtr hwnd, int msg, nint w, nint l);

    [StructLayout(LayoutKind.Sequential, Pack = 1)]
    struct Blend { public byte Op, Flags, Alpha, Format; }

    [DllImport("user32.dll")] static extern bool UpdateLayeredWindow(IntPtr hwnd, IntPtr dstDc, ref Point dst,
        ref Size size, IntPtr srcDc, ref Point src, int key, ref Blend blend, int flags);
}

// 再生する音をそのまま通しながら、音の立ち上がりを記録する
// 低音・中音・高音に分けて変化を見るので、音が大きく鳴り続ける曲でも拾える (FFT は使わない)
sealed class OnsetMeter(ISampleProvider source) : ISampleProvider
{
    public ConcurrentQueue<(double Time, bool Strong)> Onsets { get; } = new();
    public WaveFormat WaveFormat => source.WaveFormat;
    public volatile float Volume = 1;
    public volatile float Target = 1; // フェードの目標 (0: 無音 / 1: 通常)
    float _gain;
    public volatile bool Analyze = true;
    long _silent; // 一時停止中に送った無音のサンプル数
    public double SilentSeconds => Interlocked.Read(ref _silent) / (double)(WaveFormat.SampleRate * WaveFormat.Channels);

    long _total;
    int _count;
    float _mono, _low, _sub, _wide;           // フィルタの状態
    double _sumLow, _sumMid, _sumHigh, _sumAll;
    double _eLow, _eMid, _eHigh;              // 前の区間の音量 (対数)
    bool _primed, _loud;
    double _flux0, _flux1, _time1;            // 2 つ前と 1 つ前の変化量
    double _mean, _var, _typical = 1, _last = -1;

    public int Read(float[] buffer, int offset, int count)
    {
        int channels = WaveFormat.Channels, rate = WaveFormat.SampleRate;
        int wanted = count;
        // 停止に向かうときは、フェードに必要な分だけ曲を読む
        if (Target == 0) wanted = Math.Min(count, (int)Math.Ceiling(_gain * rate * 0.2f) * channels);
        int read = wanted > 0 ? source.Read(buffer, offset, wanted) : 0;
        int block = rate / 50; // 20ms
        float aLow = 1 - MathF.Exp(-2 * MathF.PI * 150 / rate), aWide = 1 - MathF.Exp(-2 * MathF.PI * 2000 / rate);
        float up = 1f / (rate * 0.05f), down = 1f / (rate * 0.2f); // 立ち上がりは速く、停止はゆっくり
        for (int i = 0; i < read; i++)
        {
            float s = buffer[offset + i];
            int channel = i % channels;
            if (channel == 0)
                _gain = Target > _gain ? Math.Min(Target, _gain + up) : Math.Max(Target, _gain - down);
            buffer[offset + i] = s * Volume * _gain;
            _total++;

            if (!Analyze) { Reset(); continue; }
            _mono += s;
            if (channel != channels - 1) continue;
            float x = _mono / channels;
            _mono = 0;
            _low += aLow * (x - _low);
            _sub += aLow * (_low - _sub);
            _wide += aWide * (x - _wide);
            float high = x - _wide, mid = x - _low - high;
            _sumLow += _sub * _sub;
            _sumMid += mid * mid;
            _sumHigh += high * high;
            _sumAll += x * x;
            if (++_count == block) EndBlock((_total / channels - block) / (double)rate);
        }
        if (read == wanted && wanted < count)
        {
            Array.Clear(buffer, offset + read, count - read);
            Interlocked.Add(ref _silent, count - read);
            _gain = 0;
            return count;
        }
        return read;
    }

    void Reset()
    {
        _count = 0;
        _mono = 0;
        _sumLow = _sumMid = _sumHigh = _sumAll = 0;
        _primed = false;
        _flux0 = _flux1 = 0;
    }

    void EndBlock(double time)
    {
        double low = Math.Log10(1e-5 + _sumLow / _count), mid = Math.Log10(1e-5 + _sumMid / _count),
               high = Math.Log10(1e-5 + _sumHigh / _count);
        double flux = _primed
            ? Math.Max(0, low - _eLow) + Math.Max(0, mid - _eMid) + Math.Max(0, high - _eHigh) : 0;

        // 1 つ前の区間が山で、最近の変化より十分大きければ音符を出す
        double threshold = _mean + 1.5 * Math.Sqrt(_var) + 0.12;
        if (_loud && _flux1 > threshold && _flux1 >= _flux0 && _flux1 > flux && _time1 - _last >= 0.22)
        {
            if (Onsets.Count < 32) Onsets.Enqueue((_time1, _flux1 > _typical * 1.35));
            _typical = 0.9 * _typical + 0.1 * _flux1;
            _last = _time1;
        }
        double d = _flux1 - _mean;
        _mean += 0.03 * d;
        _var = 0.97 * (_var + 0.03 * d * d);

        _flux0 = _flux1;
        _flux1 = flux;
        _time1 = time;
        _loud = _sumAll / _count > 1e-4; // ほぼ無音は無視
        (_eLow, _eMid, _eHigh, _primed) = (low, mid, high, true);
        _count = 0;
        _sumLow = _sumMid = _sumHigh = _sumAll = 0;
    }
}

// 本家風の描画 (ボタン・枠・影付き文字)
static class Mc
{
    static readonly Dictionary<Color, SolidBrush> Brushes_ = new();
    static readonly Dictionary<Color, Pen> Pens_ = new();
    static readonly StringFormat Center = Format(StringAlignment.Center), Near = Format(StringAlignment.Near);
    public static SolidBrush B(Color c) => Brushes_.TryGetValue(c, out var b) ? b : Brushes_[c] = new SolidBrush(c);
    static Pen P(Color c) => Pens_.TryGetValue(c, out var p) ? p : Pens_[c] = new Pen(c);
    static StringFormat Format(StringAlignment align) => new(StringFormat.GenericTypographic)
    {
        Alignment = align, LineAlignment = StringAlignment.Center,
        FormatFlags = StringFormatFlags.NoWrap | StringFormatFlags.MeasureTrailingSpaces
    };

    public static float Measure(Graphics g, Font font, string text)
    {
        return g.MeasureString(text, font, PointF.Empty, Near).Width;
    }

    public static void Text(Graphics g, Font font, string text, RectangleF r, Color color, StringAlignment align = StringAlignment.Center)
    {
        var format = align == StringAlignment.Near ? Near : Center;
        var shifted = r;
        shifted.Offset(2, 2);
        g.DrawString(text, font, B(Color.FromArgb(63, 63, 63)), shifted, format);
        g.DrawString(text, font, B(color), r, format);
    }

    public static void Box(Graphics g, Rectangle r, Color fill, Color edge)
    {
        g.FillRectangle(B(fill), r);
        g.DrawRectangle(P(edge), r.X + 1, r.Y + 1, r.Width - 3, r.Height - 3);
    }

    public static void Button(Graphics g, Rectangle r, bool hot)
    {
        var edge = B(hot ? Color.White : Color.Black);
        var light = B(Color.FromArgb(170, 170, 170));
        var dark = B(Color.FromArgb(70, 70, 70));
        var face = B(hot ? Color.FromArgb(130, 138, 170) : Color.FromArgb(112, 112, 112));
        g.FillRectangle(edge, r);
        r.Inflate(-2, -2);
        g.FillRectangle(light, r);
        g.FillRectangle(dark, r.X + 2, r.Bottom - 3, r.Width - 2, 3);
        g.FillRectangle(face, r.X + 2, r.Y + 2, r.Width - 4, r.Height - 5);
    }

}

record Row(string Text, Action? Click = null, bool? Checked = null, bool Close = false,
           string[]? Choices = null, int Selected = 0, Action<int>? Choose = null)
{
    public static readonly Row Line = new("");
    public int Height => this == Line ? 10 : Choices != null ? 56 : 28;
}

// 右クリックメニュー (幅を固定して自分で描く)
sealed class McMenu : Form
{
    const int W = 256, Pad = 6;
    readonly Func<List<Row>> _rows;
    readonly Font _font;
    readonly float _s;
    static readonly int[] Tick = { 3, 4, 5, 4, 3, 2, 1 };
    List<Row> _cache = new();
    Point _mouse = new(-1, -1);
    bool _closing;

    public McMenu(Func<List<Row>> rows, Font font, float scale)
    {
        _rows = rows; _font = font; _s = scale;
        FormBorderStyle = FormBorderStyle.None;
        StartPosition = FormStartPosition.Manual;
        ShowInTaskbar = false;
        TopMost = true;
        DoubleBuffered = true;
        KeyPreview = true;
    }

    public void ShowAt(Form? owner, Point at)
    {
        Location = at;
        Fit();
        if (owner != null) Show(owner); else Show();
        Fit();
        Activate();
    }

    // 行数に合わせて高さを変え、画面内に収める
    void Fit()
    {
        ClientSize = new Size((int)(W * _s), (int)(((_cache = _rows()).Sum(r => r.Height) + Pad * 2) * _s));
        var area = Screen.FromPoint(Location).WorkingArea;
        Location = new Point(Math.Clamp(Left, area.Left, Math.Max(area.Left, area.Right - Width)),
                             Math.Clamp(Top, area.Top, Math.Max(area.Top, area.Bottom - Height)));
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        var g = e.Graphics;
        g.ScaleTransform(_s, _s);
        g.TextRenderingHint = TextRenderingHint.SingleBitPerPixelGridFit;
        int height = (int)Math.Round(ClientSize.Height / _s);
        g.Clear(Color.Black);
        var back = Mc.B(Color.FromArgb(44, 44, 44));
        g.FillRectangle(back, 2, 2, W - 4, height - 4);

        int y = Pad;
        foreach (var row in _cache)
        {
            var r = new Rectangle(Pad, y, W - Pad * 2, row.Height);
            y += row.Height;
            if (row == Row.Line) { g.FillRectangle(Brushes.Gray, r.X, r.Y + 4, r.Width, 2); continue; }
            if (row.Choices is { } choices)
            {
                Mc.Text(g, _font, row.Text, new Rectangle(r.X + 6, r.Y, r.Width, 24), Color.White, StringAlignment.Near);
                for (int i = 0; i < choices.Length; i++)
                {
                    var b = new Rectangle(r.X + i * r.Width / choices.Length, r.Y + 26, r.Width / choices.Length - 2, 26);
                    Mc.Button(g, b, b.Contains(_mouse));
                    Mc.Text(g, _font, choices[i], b, i == row.Selected ? Color.FromArgb(128, 255, 32) : Color.White);
                }
                continue;
            }
            bool hot = r.Contains(_mouse);
            if (hot) Mc.Box(g, r, Color.FromArgb(90, 90, 90), Color.White);
            Mc.Text(g, _font, row.Text, new Rectangle(r.X + 6, r.Y, r.Width - 34, r.Height),
                    hot ? Color.FromArgb(255, 255, 160) : Color.White, StringAlignment.Near);
            if (row.Checked is not { } on) continue;
            var box = new Rectangle(r.Right - 24, r.Y + 5, 18, 18);
            Mc.Box(g, box, Color.Black, Color.Gray);
            if (!on) continue;
            var tick = Mc.B(Color.FromArgb(128, 255, 32));
            for (int i = 0; i < 7; i++) g.FillRectangle(tick, box.X + 2 + i * 2, box.Y + 2 + Tick[i] * 2, 2, 3);
        }
    }

    Point Logical(Point p) => new((int)(p.X / _s), (int)(p.Y / _s));
    protected override void OnMouseMove(MouseEventArgs e) { _mouse = Logical(e.Location); Invalidate(); }
    protected override void OnMouseLeave(EventArgs e) { _mouse = new(-1, -1); Invalidate(); }

    protected override void OnMouseUp(MouseEventArgs e)
    {
        if (e.Button != MouseButtons.Left) return;
        var p = Logical(e.Location);
        int y = Pad;
        foreach (var row in _cache)
        {
            var r = new Rectangle(Pad, y, W - Pad * 2, row.Height);
            y += row.Height;
            if (!r.Contains(p)) continue;
            if (row.Choices != null)
            {
                if (p.Y >= r.Y + 26) row.Choose!(Math.Min(row.Choices.Length - 1, (p.X - r.X) * row.Choices.Length / r.Width));
            }
            else if (row.Close) { Dismiss(); row.Click!(); return; }
            else row.Click?.Invoke();
            Fit();
            Invalidate();
            return;
        }
    }

    void Dismiss() { if (!_closing) { _closing = true; Close(); } }
    protected override void OnFormClosing(FormClosingEventArgs e) { _closing = true; base.OnFormClosing(e); }
    protected override void OnDeactivate(EventArgs e) { base.OnDeactivate(e); if (!_closing) BeginInvoke(Dismiss); }
    protected override void OnKeyDown(KeyEventArgs e) { if (e.KeyCode == Keys.Escape) Dismiss(); }
}

sealed record Settings
{
    public int Size { get; init; } = 2;
    public float Volume { get; init; } = 0.8f;
    public bool Shuffle { get; init; }
    public bool English { get; init; }
    public int Repeat { get; init; } = 1;
    public bool Animate { get; init; } = true;
    public bool Sync { get; init; } = true;
    public bool HideUi { get; init; }
    public bool TopMost { get; init; } = true;
    public int? X { get; init; }
    public int? Y { get; init; }
}

// 使い回す描画先 (毎フレーム HBITMAP を作らない)
sealed class Surface : IDisposable
{
    public readonly IntPtr Dc;
    readonly IntPtr _dib, _old;
    public readonly Bitmap Image;
    public readonly Graphics G;
    public readonly Size Size;

    public Surface(int w, int h)
    {
        Size = new Size(w, h);
        var header = new Header { Length = 40, Width = w, Height = -h, Planes = 1, Bits = 32 };
        Dc = CreateCompatibleDC(IntPtr.Zero);
        _dib = CreateDIBSection(Dc, ref header, 0, out var pixels, IntPtr.Zero, 0);
        _old = SelectObject(Dc, _dib);
        Image = new Bitmap(w, h, w * 4, PixelFormat.Format32bppPArgb, pixels);
        G = Graphics.FromImage(Image);
    }

    public void Dispose()
    {
        G.Dispose();
        Image.Dispose();
        SelectObject(Dc, _old);
        DeleteObject(_dib);
        DeleteDC(Dc);
    }

    [StructLayout(LayoutKind.Sequential)]
    struct Header
    {
        public int Length, Width, Height;
        public short Planes, Bits;
        public int Compression, ImageSize, XPels, YPels, Used, Important;
    }

    [DllImport("gdi32.dll")] static extern IntPtr CreateDIBSection(IntPtr dc, ref Header info, uint usage, out IntPtr bits, IntPtr section, uint offset);
    [DllImport("gdi32.dll")] static extern IntPtr CreateCompatibleDC(IntPtr dc);
    [DllImport("gdi32.dll")] static extern IntPtr SelectObject(IntPtr dc, IntPtr obj);
    [DllImport("gdi32.dll")] static extern bool DeleteObject(IntPtr obj);
    [DllImport("gdi32.dll")] static extern bool DeleteDC(IntPtr dc);
}
