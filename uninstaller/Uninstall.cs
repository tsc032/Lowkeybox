// LowkeyBox アンインストーラー (Windows 標準の csc.exe でビルドできる C# 5)
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Threading;
using System.Windows.Forms;
using Microsoft.Win32;

static class Uninstall
{
    const string Title = "LowkeyBox アンインストール / Uninstall";

    [STAThread]
    static void Main()
    {
        bool notRunning;
        using (var mutex = new Mutex(true, @"Local\LowkeyBox", out notRunning))
        {
            if (!notRunning)
            {
                MessageBox.Show("先に LowkeyBox を終了してください。\nPlease quit LowkeyBox first.", Title);
                return;
            }
            if (MessageBox.Show(
                "LowkeyBox をアンインストールしますか？\n本体・設定・サンプル曲を削除します。自分で入れた曲は残ります。\n\n" +
                "Uninstall LowkeyBox? Your own songs will be kept.",
                Title, MessageBoxButtons.YesNo, MessageBoxIcon.Question, MessageBoxDefaultButton.Button2) != DialogResult.Yes) return;

            var failed = new List<string>();
            string dir = AppDomain.CurrentDomain.BaseDirectory.TrimEnd('\\');
            // LowkeyBox.exe があるフォルダでだけファイルを消す (別の場所の同名ファイルを守る)
            bool here = File.Exists(Path.Combine(dir, "LowkeyBox.exe"));

            Try(failed, "スタートアップ登録", delegate
            {
                using (var key = Registry.CurrentUser.OpenSubKey(@"Software\Microsoft\Windows\CurrentVersion\Run", true))
                    if (key != null) key.DeleteValue("LowkeyBox", false);
            });
            Try(failed, "スタートアップの記録", delegate
            {
                using (var key = Registry.CurrentUser.OpenSubKey(
                    @"Software\Microsoft\Windows\CurrentVersion\Explorer\StartupApproved\Run", true))
                    if (key != null) key.DeleteValue("LowkeyBox", false);
            });
            Try(failed, "設定", delegate
            {
                // LowkeyBox 専用のフォルダなので中身ごと消す
                string data = Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData);
                DeleteFolder(Path.Combine(data, "LowkeyBox"));
                DeleteFolder(Path.Combine(data, "MinecraftJukebox"));
            });
            Try(failed, "一時ファイル", delegate
            {
                DeleteFolder(Path.Combine(Path.GetTempPath(), @".net\LowkeyBox"));
            });
            if (here)
            {
                foreach (var name in new[] { "LowkeyBox.exe", "LowkeyBox.pdb", "LICENSE", "THIRD-PARTY-NOTICES.md",
                                             "OFL.txt", "README.md", @"music\A_cup_of_tea-DELETE_THIS.mp3" })
                {
                    string file = Path.Combine(dir, name);
                    Try(failed, name, delegate { if (File.Exists(file)) File.Delete(file); });
                }
                Try(failed, "music", delegate { RemoveIfEmpty(Path.Combine(dir, "music")); });
            }

            string result = failed.Count == 0 ? "アンインストールしました。 / Done."
                : "次を削除できませんでした:\n" + string.Join("\n", failed.ToArray());
            if (!here) result += "\n\nLowkeyBox.exe が同じフォルダにないため、設定だけを削除しました。";
            MessageBox.Show(result, Title);

            // 自分自身は終了後に消す。フォルダは空のときだけ消える (/s は使わない)
            if (here && failed.Count == 0)
            {
                string self = Application.ExecutablePath;
                Process.Start(new ProcessStartInfo("cmd.exe",
                    "/c ping 127.0.0.1 -n 3 >nul & del \"" + self + "\" & rmdir \"" + dir + "\"")
                {
                    CreateNoWindow = true, UseShellExecute = false, WorkingDirectory = Path.GetTempPath()
                });
            }
        }
    }

    static void DeleteFolder(string folder)
    {
        if (Directory.Exists(folder)) Directory.Delete(folder, true);
    }

    static void RemoveIfEmpty(string folder)
    {
        if (Directory.Exists(folder) && Directory.GetFileSystemEntries(folder).Length == 0) Directory.Delete(folder);
    }

    static void Try(List<string> failed, string what, Action action)
    {
        try { action(); }
        catch (Exception) { failed.Add(what); }
    }
}
