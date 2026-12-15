using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Globalization;
using System.IO;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;
using System.Windows.Forms;
using Microsoft.Web.WebView2.Core;
using Microsoft.Web.WebView2.WinForms;

namespace AppLibrary
{
    [ComImport, Guid("A5CD92FF-29BE-454C-8D04-D82879FB3F1B"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    interface IVirtualDesktopManager
    {
        [PreserveSig] int IsWindowOnCurrentVirtualDesktop(IntPtr topLevelWindow, out int onCurrentDesktop);
        [PreserveSig] int GetWindowDesktopId(IntPtr topLevelWindow, out Guid desktopId);
        [PreserveSig] int MoveWindowToDesktop(IntPtr topLevelWindow, ref Guid desktopId);
    }

    [ComImport, Guid("AA509086-5CA9-4C25-8F95-589D3C07B48A")]
    class VirtualDesktopManagerClass
    {
    }


    // Minimal two-language lookup. Chinese is the source language; English is
    // used when the system UI language is not Chinese or via --lang en.
    static class L
    {
        public static string Lang = "zh";

        public static string T(string zh, string en)
        {
            return Lang == "en" ? en : zh;
        }

        public static string AppName
        {
            get { return Lang == "en" ? "AppLibrary" : "应用库"; }
        }
    }

    // Central paths so installed copies work without write access to their
    // own folder. An existing library.cfg next to the exe (or portable.txt)
    // keeps the old portable layout.
    static class AppPaths
    {
        static string dataOverride;
        static bool portableFlag;

        public static void Init(string[] args)
        {
            if (args != null)
            {
                for (int i = 0; i < args.Length; i++)
                {
                    if (args[i] == "--portable") portableFlag = true;
                    else if (args[i].StartsWith("--data-dir=", StringComparison.OrdinalIgnoreCase) && args[i].Length > 11)
                        dataOverride = args[i].Substring(11).Trim('"');
                }
            }
            string env = Environment.GetEnvironmentVariable("APPLIBRARY_DATA_DIR");
            if (!string.IsNullOrEmpty(env)) dataOverride = env.Trim('"');
        }

        public static string BaseDir
        {
            get { return AppDomain.CurrentDomain.BaseDirectory; }
        }

        public static bool Portable
        {
            get
            {
                if (portableFlag) return true;
                if (File.Exists(Path.Combine(BaseDir, "library.cfg"))) return true;
                return File.Exists(Path.Combine(BaseDir, "portable.txt"));
            }
        }

        public static string ConfigDir
        {
            get
            {
                if (Portable) return BaseDir;
                string appData = Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData);
                if (string.IsNullOrEmpty(appData))
                    appData = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
                return Path.Combine(appData, "AppLibrary");
            }
        }

        public static string ConfigPath
        {
            get
            {
                string legacy = Path.Combine(BaseDir, "library.cfg");
                if (Portable) return legacy;
                return Path.Combine(ConfigDir, "library.cfg");
            }
        }

        public static string LocalDataDir
        {
            get
            {
                if (!string.IsNullOrEmpty(dataOverride)) return dataOverride;
                return Path.Combine(
                    Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
                    "AppLibrary");
            }
        }

        public static string CachePath
        {
            get { return Path.Combine(LocalDataDir, "library.cache.txt"); }
        }

        public static string LayoutPath
        {
            get { return Path.Combine(LocalDataDir, "layout.txt"); }
        }

        public static string BackdropPath
        {
            get { return Path.Combine(LocalDataDir, "backdrop.jpg"); }
        }

        public static string LogsDir
        {
            get { return Path.Combine(LocalDataDir, "logs"); }
        }

        public static void EnsureDir(string dir)
        {
            try { if (!string.IsNullOrEmpty(dir)) Directory.CreateDirectory(dir); } catch { }
        }
    }

    static class AppLog
    {
        static readonly object gate = new object();

        public static void Write(string name, string message)
        {
            try
            {
                lock (gate)
                {
                    AppPaths.EnsureDir(AppPaths.LogsDir);
                    File.AppendAllText(Path.Combine(AppPaths.LogsDir, name + ".log"),
                        DateTime.Now.ToString("s") + " " + message + "\n", new UTF8Encoding(false));
                }
            }
            catch { }
        }
    }

    static class HotkeyUtil
    {
        public static string KeyName(int vk)
        {
            if (vk >= 65 && vk <= 90) return ((char)vk).ToString();
            if (vk >= 48 && vk <= 57) return ((char)vk).ToString();
            if (vk >= 112 && vk <= 123) return "F" + (vk - 111);
            switch (vk)
            {
                case 32: return "Space";
                case 13: return "Enter";
                case 9: return "Tab";
                case 8: return "Backspace";
                case 46: return "Delete";
                case 45: return "Insert";
                case 36: return "Home";
                case 35: return "End";
                case 33: return "PageUp";
                case 34: return "PageDown";
                case 37: return "Left";
                case 38: return "Up";
                case 39: return "Right";
                case 40: return "Down";
                case 192: return "`";
                case 189: return "-";
                case 187: return "=";
                case 219: return "[";
                case 221: return "]";
                case 220: return "\\";
                case 186: return ";";
                case 222: return "'";
                case 188: return ",";
                case 190: return ".";
                case 191: return "/";
            }
            return "VK" + vk;
        }

        public static string Text(int word)
        {
            if (word == 0) return L.T("未设置", "Not set");
            int mods = (word >> 8) & 0xFF;
            int vk = word & 0xFF;
            string text = "";
            if ((mods & 2) != 0) text += "Ctrl+";
            if ((mods & 4) != 0) text += "Alt+";
            if ((mods & 1) != 0) text += "Shift+";
            return text + KeyName(vk);
        }
    }

    // Explorer context-menu registration (HKCU, no admin).
    static class ShellIntegration
    {
        const string FileKey = @"Software\Classes\*\shell\AppLibraryAdd";
        const string FolderKey = @"Software\Classes\Directory\shell\AppLibraryAdd";

        public static bool IsEnabled()
        {
            try
            {
                using (Microsoft.Win32.RegistryKey k = Microsoft.Win32.Registry.CurrentUser.OpenSubKey(FileKey + @"\command"))
                    if (k != null && k.GetValue("") != null) return true;
            }
            catch { }
            return false;
        }

        public static bool SetEnabled(bool on)
        {
            try
            {
                if (on)
                {
                    string exe = Application.ExecutablePath;
                    string icon = Path.Combine(AppPaths.BaseDir, "app.ico");
                    string[] keys = { FileKey, FolderKey };
                    foreach (string key in keys)
                    {
                        using (Microsoft.Win32.RegistryKey k = Microsoft.Win32.Registry.CurrentUser.CreateSubKey(key))
                        {
                            k.SetValue("MUIVerb", L.T("在应用库中创建快捷方式", "Create shortcut in AppLibrary"));
                            k.SetValue("Icon", File.Exists(icon) ? icon + ",0" : exe + ",0");
                            using (Microsoft.Win32.RegistryKey cmd = k.CreateSubKey("command"))
                                cmd.SetValue("", "\"" + exe + "\" --add \"%1\"");
                        }
                    }
                }
                else
                {
                    try { Microsoft.Win32.Registry.CurrentUser.DeleteSubKeyTree(FileKey, false); } catch { }
                    try { Microsoft.Win32.Registry.CurrentUser.DeleteSubKeyTree(FolderKey, false); } catch { }
                }
                return true;
            }
            catch (Exception ex)
            {
                AppLog.Write("app", "explorer integration failed: " + ex.Message);
                return false;
            }
        }

        public static string EnsureDesktopShortcut()
        {
            string dir = Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory);
            string preferred = Path.Combine(dir, L.AppName + ".lnk");
            string legacy = Path.Combine(dir, "应用库.lnk");
            string lnk;
            if (File.Exists(preferred)) lnk = preferred;
            else if (File.Exists(legacy)) lnk = legacy;
            else lnk = preferred;
            if (!File.Exists(lnk))
            {
                try
                {
                    Type t = Type.GetTypeFromProgID("WScript.Shell");
                    object sh = Activator.CreateInstance(t);
                    object l = t.InvokeMember("CreateShortcut", BindingFlags.InvokeMethod, null, sh, new object[] { lnk });
                    t.InvokeMember("TargetPath", BindingFlags.SetProperty, null, l, new object[] { Application.ExecutablePath });
                    t.InvokeMember("WorkingDirectory", BindingFlags.SetProperty, null, l, new object[] { AppPaths.BaseDir });
                    t.InvokeMember("IconLocation", BindingFlags.SetProperty, null, l, new object[] { Path.Combine(AppPaths.BaseDir, "app.ico") });
                    t.InvokeMember("Save", BindingFlags.InvokeMethod, null, l, null);
                }
                catch { }
            }
            return lnk;
        }
    }

    static class StartupHelper
    {
        const string RunKey = @"Software\Microsoft\Windows\CurrentVersion\Run";
        const string ValueName = "AppLibrary";

        public static bool SetAutostart(bool on)
        {
            try
            {
                using (Microsoft.Win32.RegistryKey k = Microsoft.Win32.Registry.CurrentUser.CreateSubKey(RunKey))
                {
                    if (on)
                        k.SetValue(ValueName, "\"" + Application.ExecutablePath + "\" --tray");
                    else if (k.GetValue(ValueName) != null)
                        k.DeleteValue(ValueName, false);
                }
                return true;
            }
            catch (Exception ex)
            {
                AppLog.Write("app", "autostart failed: " + ex.Message);
                return false;
            }
        }
    }

    static class Program
    {
        static Mutex InstanceMutex;
        public static string ForcedLanguage;
        public static EventWaitHandle ShowEvent;
        public const string AppVersion = "1.1.0";

        public static void ReleaseInstance()
        {
            try
            {
                if (InstanceMutex != null)
                {
                    InstanceMutex.ReleaseMutex();
                    InstanceMutex.Dispose();
                    InstanceMutex = null;
                }
            }
            catch { }
        }

        [STAThread]
        static void Main(string[] args)
        {
            AppPaths.Init(args);
            bool startHidden = false;
            for (int i = 0; i < args.Length; i++)
            {
                if (args[i] == "--lang" && i + 1 < args.Length)
                {
                    string v = args[i + 1].ToLowerInvariant();
                    if (v == "zh" || v == "en") ForcedLanguage = v;
                }
                else if (args[i] == "--tray" || args[i] == "--background" || args[i] == "--minimized")
                {
                    startHidden = true;
                }
            }

            if (args.Length >= 3 && args[0] == "--icon")
            {
                string data = IconExtractor.Get(args[1], 256);
                if (data != null && data.StartsWith("data:image/png;base64,", StringComparison.Ordinal))
                    File.WriteAllBytes(args[2], Convert.FromBase64String(data.Substring("data:image/png;base64,".Length)));
                return;
            }
            if (args.Length >= 2 && args[0] == "--add")
            {
                AddToVault(args[1]);
                return;
            }
            if (args.Length > 0 && args[0] == "--scan")
            {
                Config c = Config.Load(AppPaths.ConfigPath);
                List<Entry> list = Scanner.Scan(c.Roots, c.Hidden, c.Files, Application.ExecutablePath, c.Aliases);
                StringBuilder sb = new StringBuilder();
                foreach (Entry e in list)
                    sb.AppendLine(e.Source + "|" + e.KindName + "|" + e.Name + "|" + e.Path);
                AppPaths.EnsureDir(AppPaths.LogsDir);
                File.WriteAllText(Path.Combine(AppPaths.LogsDir, "scan_dump.txt"), sb.ToString(), new UTF8Encoding(false));
                return;
            }

            try { ShowEvent = new EventWaitHandle(false, EventResetMode.AutoReset, "AppLibrary.ShowRequest"); }
            catch { ShowEvent = null; }
            bool createdNew;
            InstanceMutex = new Mutex(true, "AppLibrary.SingleInstance", out createdNew);
            if (!createdNew)
            {
                try { if (ShowEvent != null) ShowEvent.Set(); } catch { }
                return;
            }

            Application.EnableVisualStyles();
            Application.SetCompatibleTextRenderingDefault(false);
            L.Lang = ForcedLanguage ?? Config.SystemLanguage();
            EnsureFirstRunConfig();
            Config boot = Config.Load(AppPaths.ConfigPath);
            if (ForcedLanguage == null) L.Lang = boot.ResolveLanguage();

            if (boot.Backdrop == "desktop") CaptureBackdrop();

            LogoForm logo = null;
            if (!startHidden)
            {
                logo = new LogoForm();
                logo.Show();
            }
            LauncherForm launcher = new LauncherForm(logo, startHidden);
            Application.Run(launcher);
        }

        internal static void CaptureBackdrop()
        {
            try
            {
                Screen scr = Screen.FromPoint(Cursor.Position);
                Rectangle r = scr.WorkingArea;
                AppPaths.EnsureDir(AppPaths.LocalDataDir);
                using (Bitmap bmp = new Bitmap(r.Width, r.Height))
                {
                    using (Graphics g = Graphics.FromImage(bmp))
                        g.CopyFromScreen(r.Location, Point.Empty, r.Size);
                    string tmp = AppPaths.BackdropPath + ".tmp";
                    bmp.Save(tmp, ImageFormat.Jpeg);
                    if (File.Exists(AppPaths.BackdropPath)) File.Delete(AppPaths.BackdropPath);
                    File.Move(tmp, AppPaths.BackdropPath);
                }
            }
            catch (Exception ex) { AppLog.Write("app", "backdrop capture failed: " + ex.Message); }
        }

        // First-run setup: language, vault, optional imports/startup/hotkey.
        static void EnsureFirstRunConfig()
        {
            try
            {
                string cfgPath = AppPaths.ConfigPath;
                if (File.Exists(cfgPath)) return;

                bool ok = false;
                bool includeStart = false, includeDesktop = false, autostart = false;
                bool useBackdrop = false, makeShortcut = true, explorerMenu = true;
                string language = "auto";
                int hotkey = 0;
                string vault = Config.DefaultVaultPath;
                using (FirstRunForm f = new FirstRunForm(vault))
                {
                    if (f.ShowDialog() == DialogResult.OK)
                    {
                        ok = true;
                        vault = f.VaultPath;
                        language = f.LanguageChoice;
                        includeStart = f.IncludeStartMenu;
                        includeDesktop = f.IncludeDesktop;
                        autostart = f.Autostart;
                        useBackdrop = f.UseDesktopBackdrop;
                        makeShortcut = f.CreateDesktopShortcut;
                        explorerMenu = f.ExplorerMenu;
                        hotkey = f.HotkeyWord;
                    }
                }
                if (!ok)
                {
                    // Dialog closed without setup: still write safe defaults.
                    vault = Config.DefaultVaultPath;
                }
                try { Directory.CreateDirectory(vault); }
                catch
                {
                    vault = Config.DefaultVaultPath;
                    try { Directory.CreateDirectory(vault); } catch { }
                }

                AppPaths.EnsureDir(Path.GetDirectoryName(cfgPath));
                Config c = new Config();
                c.FilePath = cfgPath;
                c.Language = language;
                c.AddRoot(vault, 2, ScanMode.Vault);
                if (includeStart) c.AddStartMenuRoots();
                if (includeDesktop)
                {
                    string desktop = Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory);
                    if (!string.IsNullOrEmpty(desktop)) c.AddRoot(desktop, 1, ScanMode.Auto);
                }
                c.Autostart = autostart;
                c.Tray = autostart || hotkey != 0 || startHiddenDefault;
                c.Hotkey = hotkey;
                c.Backdrop = useBackdrop ? "desktop" : "solid";
                c.ExplorerMenu = explorerMenu;
                c.Save();

                L.Lang = ForcedLanguage ?? (language == "zh" || language == "en" ? language : Config.SystemLanguage());
                if (explorerMenu && !testModeDefault) ShellIntegration.SetEnabled(true);
                if (autostart && !testModeDefault) StartupHelper.SetAutostart(true);
                if (makeShortcut && !testModeDefault) ShellIntegration.EnsureDesktopShortcut();
                if (useBackdrop) CaptureBackdrop();
            }
            catch (Exception ex)
            {
                AppLog.Write("app", "first run setup failed: " + ex.Message);
                try
                {
                    MessageBox.Show(L.T("初始化配置失败：\n" + ex.Message, "Could not create the configuration:\n" + ex.Message),
                                    L.AppName, MessageBoxButtons.OK, MessageBoxIcon.Warning);
                }
                catch { }
            }
        }

        static bool testModeDefault
        {
            get { return Array.IndexOf(Environment.GetCommandLineArgs(), "--test") >= 0; }
        }

        static bool startHiddenDefault
        {
            get
            {
                string[] args = Environment.GetCommandLineArgs();
                return Array.IndexOf(args, "--tray") >= 0 || Array.IndexOf(args, "--background") >= 0 ||
                       Array.IndexOf(args, "--minimized") >= 0;
            }
        }

        internal static string UniquePath(string dir, string baseName, string ext)
        {
            string p = Path.Combine(dir, baseName + ext);
            int n = 2;
            while (File.Exists(p) && n < 1000)
            {
                p = Path.Combine(dir, baseName + " (" + n + ")" + ext);
                n++;
            }
            return p;
        }

        internal static bool MakeShortcut(string linkPath, string target, string workDir)
        {
            try
            {
                Type t = Type.GetTypeFromProgID("WScript.Shell");
                if (t == null) return false;
                object sh = Activator.CreateInstance(t);
                object lnk = t.InvokeMember("CreateShortcut", BindingFlags.InvokeMethod, null, sh, new object[] { linkPath });
                t.InvokeMember("TargetPath", BindingFlags.SetProperty, null, lnk, new object[] { target });
                if (!string.IsNullOrEmpty(workDir))
                    t.InvokeMember("WorkingDirectory", BindingFlags.SetProperty, null, lnk, new object[] { workDir });
                t.InvokeMember("Save", BindingFlags.InvokeMethod, null, lnk, null);
                return true;
            }
            catch { return false; }
        }

        static void AddToVault(string src)
        {
            AppPaths.EnsureDir(AppPaths.LogsDir);
            try
            {
                src = (src ?? "").Trim().Trim('"');
                Config c = Config.Load(AppPaths.ConfigPath);
                string vault = c.PrimaryVault;
                if (string.IsNullOrEmpty(vault)) vault = Config.DefaultVaultPath;
                Directory.CreateDirectory(vault);

                bool isDir = Directory.Exists(src);
                if (!isDir && !File.Exists(src))
                {
                    AppLog.Write("add", "missing " + src);
                    return;
                }

                int added = 0, skipped = 0;
                List<string> created = uniquePathsForImport(vault, src, ref added);
                if (created == null)
                {
                    AppLog.Write("add", "shortcut failed " + src);
                    return;
                }
                foreach (string dest in created)
                    AppLog.Write("add", "added " + dest + " -> " + src);
            }
            catch (Exception ex)
            {
                AppLog.Write("add", "ERROR " + ex.Message);
            }
        }

        static List<string> uniquePathsForImport(string vault, string src, ref int added)
        {
            bool isDir = Directory.Exists(src);
            string ext = Path.GetExtension(src).ToLowerInvariant();
            string baseName = isDir
                ? new DirectoryInfo(src).Name
                : Path.GetFileNameWithoutExtension(src);
            string dest;
            if (!isDir && (ext == ".lnk" || ext == ".url"))
            {
                dest = UniquePath(vault, baseName, ext);
                File.Copy(src, dest, false);
            }
            else
            {
                dest = UniquePath(vault, baseName, ".lnk");
                string work = isDir ? src : Path.GetDirectoryName(src);
                if (!MakeShortcut(dest, src, work)) return null;
            }
            added++;
            List<string> list = new List<string>();
            list.Add(dest);
            return list;
        }
    }

    enum EntryKind { Program, Web, Script }
    enum ScanMode { Auto, Vault, Programs, Projects }

    class Entry
    {
        public int Id;
        public string Path;
        public string Name;
        public string Args;
        public EntryKind Kind;
        public string Source;   // vault | project | installed | manual
        public string Group;    // vault subfolder name, "" = root
        public string Icon;     // data:image/png;base64,...
        public string Alias = ""; // optional extra search aliases

        public string KindName
        {
            get
            {
                if (Kind == EntryKind.Web) return "web";
                if (Kind == EntryKind.Script) return "script";
                return "app";
            }
        }
    }

    class ScanRoot
    {
        public string Path;
        public int MaxDepth;
        public ScanMode Mode;
        public bool Enabled = true;

        public ScanRoot(string path, int maxDepth, ScanMode mode)
        {
            Path = path;
            MaxDepth = maxDepth;
            Mode = mode;
        }
    }

    class Config
    {
        public string FilePath;
        public List<ScanRoot> Roots = new List<ScanRoot>();
        public List<string> Files = new List<string>();
        public HashSet<string> Hidden = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        public string Display = "fullscreen";
        public string Language = "auto";
        public int Hotkey = 0;
        public string Backdrop = "solid";
        public bool Autostart = false;
        public bool Tray = false;
        public bool ExplorerMenu = true;
        public Dictionary<string, string> Aliases = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);

        public string PrimaryVault
        {
            get
            {
                foreach (ScanRoot r in Roots)
                    if (r.Mode == ScanMode.Vault) return r.Path;
                return null;
            }
        }

        // First-run default: Documents\Shortcuts. Kept out of the user profile
        // root so that the "projects" scanner (depth 1) cannot pick the vault
        // itself up as a project tile.
        public static string DefaultVaultPath
        {
            get
            {
                string docs = Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments);
                if (string.IsNullOrEmpty(docs))
                    docs = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
                return Path.Combine(docs, "Shortcuts");
            }
        }

        public static string SystemLanguage()
        {
            string two = CultureInfo.CurrentUICulture.TwoLetterISOLanguageName;
            return two == "zh" ? "zh" : "en";
        }

        public string ResolveLanguage()
        {
            if (Language == "zh" || Language == "en") return Language;
            return SystemLanguage();
        }

        public static Config Load(string path)
        {
            Config c = new Config();
            c.FilePath = path;
            bool exists = File.Exists(path);
            if (exists)
            {
                try
                {
                    foreach (string raw in File.ReadAllLines(path, Encoding.UTF8))
                    {
                        string line = raw.Trim();
                        if (line.Length == 0 || line.StartsWith("#")) continue;
                        int idx = line.IndexOf('=');
                        if (idx <= 0) continue;
                        string key = line.Substring(0, idx).Trim();
                        string val = line.Substring(idx + 1).Trim();
                        bool rootEnabled = true;
                        if (key.StartsWith("!"))
                        {
                            rootEnabled = false;
                            key = key.Substring(1);
                        }
                        if (key == "root" || key == "vault" || key == "programs" || key == "projects")
                        {
                            string[] parts = val.Split('|');
                            int depth = 3;
                            if (parts.Length > 1) int.TryParse(parts[1], out depth);
                            if (parts[0].Length == 0) continue;
                            ScanMode mode = ScanMode.Auto;
                            if (key == "vault") mode = ScanMode.Vault;
                            else if (key == "programs") mode = ScanMode.Programs;
                            else if (key == "projects") mode = ScanMode.Projects;
                            ScanRoot sr = new ScanRoot(parts[0], depth, mode);
                            sr.Enabled = rootEnabled;
                            c.Roots.Add(sr);
                        }
                        else if (key == "file")
                        {
                            if (val.Length > 0) c.Files.Add(val);
                        }
                        else if (key == "hidden")
                        {
                            if (val.Length > 0) c.Hidden.Add(val);
                        }
                        else if (key == "alias")
                        {
                            int sep = val.IndexOf('|');
                            if (sep > 0)
                            {
                                string ap = val.Substring(0, sep).Trim();
                                string alias = val.Substring(sep + 1).Trim();
                                if (ap.Length > 0 && alias.Length > 0) c.Aliases[ap] = alias;
                            }
                        }
                        else if (key == "display")
                        {
                            c.Display = val;
                        }
                        else if (key == "language")
                        {
                            c.Language = val;
                        }
                        else if (key == "hotkey")
                        {
                            int hk;
                            if (int.TryParse(val, out hk)) c.Hotkey = hk;
                        }
                        else if (key == "backdrop")
                        {
                            c.Backdrop = val == "desktop" ? "desktop" : "solid";
                        }
                        else if (key == "autostart")
                        {
                            c.Autostart = val == "1" || val.Equals("true", StringComparison.OrdinalIgnoreCase);
                        }
                        else if (key == "tray")
                        {
                            c.Tray = val == "1" || val.Equals("true", StringComparison.OrdinalIgnoreCase);
                        }
                        else if (key == "explorermenu")
                        {
                            c.ExplorerMenu = !(val == "0" || val.Equals("false", StringComparison.OrdinalIgnoreCase));
                        }
                    }
                }
                catch { }
            }
            if (!exists || (c.Roots.Count == 0 && c.Files.Count == 0))
            {
                c.AddDefaultRoots();
                try { c.Save(); } catch (Exception ex) { AppLog.Write("app", "config save failed: " + ex.Message); }
            }
            return c;
        }

        public void AddDefaultRoots()
        {
            // Public default: one vault, nothing else. Users add whatever they
            // want to the vault; Start Menu / extra roots are opt-in via config.
            AddRoot(DefaultVaultPath, 2, ScanMode.Vault);
        }

        public void AddStartMenuRoots()
        {
            try
            {
                string[] folders = {
                    Environment.GetFolderPath(Environment.SpecialFolder.StartMenu),
                    Environment.GetFolderPath(Environment.SpecialFolder.CommonStartMenu)
                };
                foreach (string baseDir in folders)
                {
                    if (string.IsNullOrEmpty(baseDir)) continue;
                    string programs = Path.Combine(baseDir, "Programs");
                    if (!Directory.Exists(programs)) programs = baseDir;
                    if (Directory.Exists(programs)) AddRoot(programs, 6, ScanMode.Programs);
                }
            }
            catch { }
        }

        public void AddRoot(string path, int depth, ScanMode mode)
        {
            if (string.IsNullOrEmpty(path)) return;
            foreach (ScanRoot r in Roots)
            {
                if (string.Equals(r.Path, path, StringComparison.OrdinalIgnoreCase) && r.Mode == mode) return;
            }
            Roots.Add(new ScanRoot(path, depth, mode));
        }

        public void Save()
        {
            StringBuilder sb = new StringBuilder();
            sb.AppendLine("# AppLibrary config");
            foreach (ScanRoot r in Roots)
            {
                string key = "root";
                if (r.Mode == ScanMode.Vault) key = "vault";
                else if (r.Mode == ScanMode.Programs) key = "programs";
                else if (r.Mode == ScanMode.Projects) key = "projects";
                if (!r.Enabled) key = "!" + key;
                sb.AppendLine(key + "=" + r.Path + "|" + r.MaxDepth);
            }
            foreach (string f in Files) sb.AppendLine("file=" + f);
            foreach (string h in Hidden) sb.AppendLine("hidden=" + h);
            foreach (KeyValuePair<string, string> kv in Aliases)
                if (!string.IsNullOrEmpty(kv.Value)) sb.AppendLine("alias=" + kv.Key + "|" + kv.Value);
            sb.AppendLine("display=" + (Display == null ? "fullscreen" : Display));
            sb.AppendLine("language=" + (Language == null ? "auto" : Language));
            sb.AppendLine("hotkey=" + Hotkey);
            sb.AppendLine("backdrop=" + (Backdrop == "desktop" ? "desktop" : "solid"));
            sb.AppendLine("autostart=" + (Autostart ? "1" : "0"));
            sb.AppendLine("tray=" + (Tray ? "1" : "0"));
            sb.AppendLine("explorermenu=" + (ExplorerMenu ? "1" : "0"));
            string dir = Path.GetDirectoryName(FilePath);
            if (!string.IsNullOrEmpty(dir)) Directory.CreateDirectory(dir);
            string tmp = FilePath + ".tmp";
            File.WriteAllText(tmp, sb.ToString(), new UTF8Encoding(false));
            if (File.Exists(FilePath)) File.Delete(FilePath);
            File.Move(tmp, FilePath);
        }
    }

    // First-run setup: language, vault, optional imports, startup options.
    class FirstRunForm : Form
    {
        TextBox pathBox;
        ComboBox langBox;
        Label titleLbl, descLbl, langLbl, vaultLbl, optionLbl, hotkeyLbl, backdropTipLbl;
        CheckBox chkStart, chkDesktop, chkAutostart, chkShortcut, chkExplorer, chkBackdrop;
        Button browseBtn, hotkeyBtn, okBtn;
        bool recording;
        bool loading = true;

        public string VaultPath
        {
            get
            {
                string p = pathBox.Text.Trim().Trim('"');
                return p.Length == 0 ? Config.DefaultVaultPath : p;
            }
        }
        public string LanguageChoice { get { return LangValue(langBox.SelectedIndex); } }
        public bool IncludeStartMenu { get { return chkStart.Checked; } }
        public bool IncludeDesktop { get { return chkDesktop.Checked; } }
        public bool Autostart { get { return chkAutostart.Checked; } }
        public bool CreateDesktopShortcut { get { return chkShortcut.Checked; } }
        public bool ExplorerMenu { get { return chkExplorer.Checked; } }
        public bool UseDesktopBackdrop { get { return chkBackdrop.Checked; } }
        public int HotkeyWord { get; private set; }

        static string LangValue(int idx)
        {
            if (idx == 1) return "zh";
            if (idx == 2) return "en";
            return "auto";
        }

        public FirstRunForm(string defaultPath)
        {
            Text = L.T("应用库 · 首次使用", "AppLibrary · First run");
            FormBorderStyle = FormBorderStyle.FixedDialog;
            StartPosition = FormStartPosition.CenterScreen;
            MaximizeBox = false;
            MinimizeBox = false;
            ShowInTaskbar = true;
            AutoScaleMode = AutoScaleMode.Font;
            Font = SystemFonts.MessageBoxFont;
            KeyPreview = true;
            ClientSize = new Size(620, 560);

            titleLbl = new Label();
            titleLbl.Font = new Font(Font.FontFamily, 12F, FontStyle.Bold);
            titleLbl.SetBounds(24, 16, 570, 30);
            Controls.Add(titleLbl);

            descLbl = new Label();
            descLbl.SetBounds(24, 48, 570, 36);
            Controls.Add(descLbl);

            langLbl = new Label();
            langLbl.SetBounds(24, 92, 130, 22);
            Controls.Add(langLbl);

            langBox = new ComboBox();
            langBox.DropDownStyle = ComboBoxStyle.DropDownList;
            langBox.SetBounds(160, 89, 180, 26);
            langBox.Items.Add(L.T("跟随系统", "Follow system"));
            langBox.Items.Add("简体中文");
            langBox.Items.Add("English");
            langBox.SelectedIndex = 0;
            langBox.SelectedIndexChanged += delegate
            {
                if (loading) return;
                string v = LanguageChoice;
                L.Lang = ForcedLang(v);
                ApplyLanguage();
            };
            Controls.Add(langBox);

            vaultLbl = new Label();
            vaultLbl.SetBounds(24, 128, 570, 22);
            Controls.Add(vaultLbl);

            pathBox = new TextBox();
            pathBox.Text = defaultPath;
            pathBox.SetBounds(24, 152, 450, 26);
            Controls.Add(pathBox);

            browseBtn = new Button();
            browseBtn.SetBounds(484, 150, 100, 30);
            browseBtn.Click += delegate { BrowseFolder(); };
            Controls.Add(browseBtn);

            optionLbl = new Label();
            optionLbl.SetBounds(24, 192, 560, 22);
            Controls.Add(optionLbl);

            chkStart = new CheckBox();
            chkStart.SetBounds(24, 216, 560, 24);
            Controls.Add(chkStart);

            chkDesktop = new CheckBox();
            chkDesktop.SetBounds(24, 242, 560, 24);
            Controls.Add(chkDesktop);

            chkShortcut = new CheckBox();
            chkShortcut.Checked = true;
            chkShortcut.SetBounds(24, 268, 560, 24);
            Controls.Add(chkShortcut);

            chkExplorer = new CheckBox();
            chkExplorer.Checked = true;
            chkExplorer.SetBounds(24, 294, 560, 24);
            Controls.Add(chkExplorer);

            chkAutostart = new CheckBox();
            chkAutostart.SetBounds(24, 320, 560, 24);
            Controls.Add(chkAutostart);

            chkBackdrop = new CheckBox();
            chkBackdrop.SetBounds(24, 346, 560, 24);
            Controls.Add(chkBackdrop);

            backdropTipLbl = new Label();
            backdropTipLbl.SetBounds(44, 370, 560, 18);
            backdropTipLbl.ForeColor = Color.Gray;
            Controls.Add(backdropTipLbl);

            hotkeyLbl = new Label();
            hotkeyLbl.SetBounds(24, 402, 570, 22);
            Controls.Add(hotkeyLbl);

            hotkeyBtn = new Button();
            hotkeyBtn.SetBounds(24, 426, 240, 30);
            hotkeyBtn.Click += delegate
            {
                recording = true;
                hotkeyBtn.Text = L.T("请按下组合键…（Esc 取消）", "Press a key combo… (Esc cancels)");
            };
            Controls.Add(hotkeyBtn);

            okBtn = new Button();
            okBtn.SetBounds(474, 498, 122, 34);
            okBtn.Click += delegate { Accept(); };
            Controls.Add(okBtn);

            Button defBtn = new Button();
            defBtn.SetBounds(344, 498, 120, 34);
            defBtn.Click += delegate { pathBox.Text = Config.DefaultVaultPath; };
            Controls.Add(defBtn);

            AcceptButton = okBtn;
            loading = false;
            ApplyLanguage();
        }

        static string ForcedLang(string choice)
        {
            if (choice == "zh" || choice == "en") return choice;
            return Config.SystemLanguage();
        }

        void ApplyLanguage()
        {
            bool wasLoading = loading;
            loading = true;
            Text = L.T("应用库 · 首次使用", "AppLibrary · First run");
            titleLbl.Text = L.T("欢迎使用应用库", "Welcome to AppLibrary");
            descLbl.Text = L.T("把快捷方式收进一个真实文件夹，桌面只留壁纸和启动器。\n先确认下面几项，之后都能在设置里修改。",
                               "Keep shortcuts in a real folder and leave your desktop clean.\nConfirm a few options now; you can change them later in Settings.");
            langLbl.Text = L.T("界面语言", "Language");
            langBox.Items[0] = L.T("跟随系统", "Follow system");
            vaultLbl.Text = L.T("快捷方式仓库文件夹（默认：文档\\Shortcuts）", "Shortcut vault folder (default: Documents\\Shortcuts)");
            browseBtn.Text = L.T("浏览…", "Browse…");
            optionLbl.Text = L.T("可选设置", "Optional setup");
            chkStart.Text = L.T("同时显示开始菜单里的应用（只扫描，不复制文件）", "Also show Start Menu apps (scan only, no files copied)");
            chkDesktop.Text = L.T("同时显示桌面上的快捷方式（只扫描，不移动文件）", "Also show shortcuts on the Desktop (scan only, no files moved)");
            chkShortcut.Text = L.T("在桌面创建快捷方式", "Create a desktop shortcut");
            chkExplorer.Text = L.T("在资源管理器右键菜单加入「在应用库中创建快捷方式」", "Add “Create shortcut in AppLibrary” to the Explorer right-click menu");
            chkAutostart.Text = L.T("开机自动启动（最小化到托盘，使用快捷键唤起）", "Start with Windows (minimized to tray; use the hotkey to open)");
            chkBackdrop.Text = L.T("使用模糊的桌面快照作为背景", "Use a blurred desktop snapshot as the background");
            backdropTipLbl.Text = L.T("快照仅保存在本机，不会上传；默认关闭，可在设置中更改。",
                                     "Kept on this PC only; never uploaded. Off by default; change in Settings.");
            hotkeyLbl.Text = L.T("启动快捷键（可选；应用库留在托盘时全局生效）", "Launch hotkey (optional; works anywhere while AppLibrary runs in the tray)");
            if (!recording) hotkeyBtn.Text = HotkeyUtil.Text(HotkeyWord) == L.T("未设置", "Not set")
                ? L.T("点击录制", "Click to record")
                : HotkeyUtil.Text(HotkeyWord);
            okBtn.Text = L.T("开始使用", "Get started");
            defBtn_Text(L.T("用默认位置", "Use default"));
            loading = wasLoading;
        }

        void defBtn_Text(string text)
        {
            foreach (Control c in Controls)
            {
                Button b = c as Button;
                if (b != null && b != hotkeyBtn && b != browseBtn && b != okBtn)
                    b.Text = text;
            }
        }

        protected override void OnKeyDown(KeyEventArgs e)
        {
            base.OnKeyDown(e);
            if (!recording) return;
            e.Handled = true;
            e.SuppressKeyPress = true;
            if (e.KeyCode == Keys.Escape)
            {
                recording = false;
                ApplyLanguage();
                return;
            }
            int mods = (e.Shift ? 1 : 0) | (e.Control ? 2 : 0) | (e.Alt ? 4 : 0);
            if (mods == 0 && (e.KeyCode == Keys.Delete || e.KeyCode == Keys.Back))
            {
                HotkeyWord = 0;
                recording = false;
                ApplyLanguage();
                return;
            }
            if (mods == 0)
            {
                hotkeyBtn.Text = L.T("需要 Ctrl/Alt/Shift", "Needs Ctrl/Alt/Shift");
                return;
            }
            int vk = (int)e.KeyCode;
            if (vk == 16 || vk == 17 || vk == 18 || vk == 91 || vk == 92 || vk == 93) return;
            HotkeyWord = (mods << 8) | vk;
            recording = false;
            ApplyLanguage();
        }

        void Accept()
        {
            string p;
            try { p = Path.GetFullPath(VaultPath); }
            catch (Exception ex)
            {
                MessageBox.Show(this, L.T("这个路径不可用：\n" + VaultPath + "\n\n" + ex.Message,
                                          "This path is not usable:\n" + VaultPath + "\n\n" + ex.Message),
                                L.AppName, MessageBoxButtons.OK, MessageBoxIcon.Warning);
                return;
            }
            pathBox.Text = p;
            try { Directory.CreateDirectory(p); }
            catch (Exception ex)
            {
                MessageBox.Show(this, L.T("无法创建这个文件夹：\n" + p + "\n\n" + ex.Message,
                                          "Could not create this folder:\n" + p + "\n\n" + ex.Message),
                                L.AppName, MessageBoxButtons.OK, MessageBoxIcon.Warning);
                return;
            }
            int idx = langBox.SelectedIndex;
            DialogResult = DialogResult.OK;
            // persist selection for Program (combo text might be translated)
            langBox.Tag = LangValue(idx);
        }

        public new string LanguageChoiceValue
        {
            get { return (string)(langBox.Tag ?? LangValue(langBox.SelectedIndex)); }
        }

        void BrowseFolder()
        {
            using (FolderBrowserDialog d = new FolderBrowserDialog())
            {
                d.Description = L.T("选择快捷方式仓库文件夹", "Choose the shortcut vault folder");
                d.ShowNewFolderButton = true;
                string cur = pathBox.Text.Trim();
                if (Directory.Exists(cur)) d.SelectedPath = cur;
                if (d.ShowDialog(this) == DialogResult.OK)
                    pathBox.Text = d.SelectedPath;
            }
        }
    }

    static class Naming
    {
        public static string Clean(string name)
        {
            string[] suffixes = { " - 快捷方式", " - shortcut", " - Shortcut" };
            string[] known = { ".exe", ".bat", ".cmd", ".ps1", ".html", ".htm", ".url", ".lnk" };
            bool changed = true;
            while (changed)
            {
                changed = false;
                string ext = Path.GetExtension(name);
                foreach (string k in known)
                {
                    if (string.Equals(ext, k, StringComparison.OrdinalIgnoreCase))
                    {
                        name = name.Substring(0, name.Length - ext.Length);
                        changed = true;
                        break;
                    }
                }
                foreach (string s in suffixes)
                {
                    if (name.EndsWith(s, StringComparison.OrdinalIgnoreCase))
                    {
                        name = name.Substring(0, name.Length - s.Length);
                        changed = true;
                    }
                }
            }
            return name.Trim();
        }

        public static string DisplayName(string file)
        {
            string name = Clean(Path.GetFileName(file));
            if (name.Length == 0) name = Path.GetFileName(file);
            string lower = name.ToLowerInvariant();
            string[] generic = { "index", "start", "run", "launch", "main", "app", "demo", "server", "gui" };
            bool isGeneric = Array.IndexOf(generic, lower) >= 0;
            if (isGeneric)
            {
                string parent = Path.GetFileName(Path.GetDirectoryName(file));
                if (!string.IsNullOrEmpty(parent)) name = name + " · " + parent;
            }
            return name;
        }
    }

    static class Scanner
    {
        static readonly string[] commonExts = { ".exe", ".lnk", ".url", ".html", ".htm", ".ps1", ".bat", ".cmd" };
        static readonly string[] programExts = { ".lnk" };
        static readonly string[] junkWords =
        {
            "help", "readme", "manual", "documentation", "website", "faq", "tutor",
            "introducing", "release notes", "version history", "get involved",
            "support center", "homepage", "recovery", "error reporter", "updater",
            "download assistant", "restoration", "卸载", "更新程序", "安装", "恢复工具"
        };

        static readonly HashSet<string> skipDirs = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
        {
            "node_modules", ".git", ".svn", ".hg", ".venv", "venv", "env",
            "__pycache__", "site-packages", "appdata", "$recycle.bin", ".cache",
            ".gradle", ".android", ".claude", ".vscode", ".idea",
            "obj", "bin", "target", "package cache",
            "application data", "local settings", "my documents", "nethood",
            "printhood", "recent", "sendto", "templates", "cookies", "favorites",
            "links", "saved games", "searches", "contacts", "onedrive",
            "wps cloud files", "wpsdrive", "startup", "启动", "「开始」菜单",
            "documents", "downloads", "pictures", "music", "videos", "desktop",
            "androidstudioprojects", "pycharmmiscproject", "vimfiles"
        };

        static readonly HashSet<string> skipFiles = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
        {
            "build", "build-hap", "install", "setup", "uninstall", "update",
            "disable", "enable", "cull", "block_update", "allow-llama-firewall",
            "desktop.ini"
        };

        static readonly Dictionary<string, string> linkCache =
            new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);

        public static List<Entry> Scan(List<ScanRoot> roots, HashSet<string> hidden, List<string> files,
                                       string selfExe, Dictionary<string, string> aliases = null)
        {
            List<Entry> raw = new List<Entry>();
            string selfKey = Path.GetFullPath(selfExe).Trim().ToLowerInvariant();

            foreach (ScanRoot root in roots)
            {
                try
                {
                    if (!root.Enabled) continue;
                    if (!Directory.Exists(root.Path)) continue;
                    if (root.Mode == ScanMode.Projects)
                        ScanProjects(root, hidden, raw);
                    else if (root.Mode == ScanMode.Vault)
                        Walk(root.Path, 0, root.MaxDepth, hidden, raw, commonExts, "vault", "");
                    else if (root.Mode == ScanMode.Programs)
                        Walk(root.Path, 0, root.MaxDepth, hidden, raw, programExts, "installed", "");
                    else
                        Walk(root.Path, 0, root.MaxDepth, hidden, raw, commonExts, "manual", "");
                }
                catch { }
            }

            foreach (string f in files)
            {
                try
                {
                    if (File.Exists(f) && !hidden.Contains(f))
                        TryAdd(raw, f, "manual", null, selfKey, "");
                }
                catch { }
            }

            // Collapse duplicates by resolved target. Roots earlier in config win,
            // so the curated vault beats start-menu copies of the same app.
            List<Entry> list = new List<Entry>();
            HashSet<string> seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach (Entry e in raw)
            {
                string key = KeyFor(e.Path);
                if (key == null) continue;
                if (key == selfKey) continue;
                if (e.Source == "installed")
                {
                    string target = Path.GetFileName(key).ToLowerInvariant();
                    if (target.Contains("setup") || target.Contains("install") || target.Contains("unins"))
                        continue;
                }
                if (!seen.Add(key)) continue;
                list.Add(e);
            }

            if (aliases != null)
            {
                foreach (Entry e in list)
                {
                    string a;
                    if (aliases.TryGetValue(e.Path, out a)) e.Alias = a ?? "";
                }
            }

            int id = 1;
            foreach (Entry e in list) e.Id = id++;
            list.Sort(Compare);
            return list;
        }

        static int SourceRank(string source)
        {
            if (source == "vault") return 0;
            if (source == "project") return 1;
            if (source == "manual") return 2;
            return 3;
        }

        static int Compare(Entry a, Entry b)
        {
            int ra = SourceRank(a.Source), rb = SourceRank(b.Source);
            if (ra != rb) return ra.CompareTo(rb);
            return string.Compare(a.Name, b.Name, StringComparison.CurrentCultureIgnoreCase);
        }

        static bool IsReparse(string dir)
        {
            try { return (File.GetAttributes(dir) & FileAttributes.ReparsePoint) != 0; }
            catch { return true; }
        }

        static bool Wanted(string ext, string[] allowed)
        {
            foreach (string e in allowed)
                if (string.Equals(e, ext, StringComparison.OrdinalIgnoreCase)) return true;
            return false;
        }

        static bool SkipFile(string file, string source)
        {
            string lower = Path.GetFileName(file).ToLowerInvariant();
            if (lower.StartsWith("unins") || lower.StartsWith("uninstall")) return true;
            if (lower.IndexOf("卸载") >= 0) return true;
            if (lower.StartsWith("~$") || lower == "desktop.ini") return true;
            if (skipFiles.Contains(Path.GetFileNameWithoutExtension(file))) return true;
            if (source == "installed")
            {
                foreach (string w in junkWords)
                    if (lower.IndexOf(w) >= 0) return true;
            }
            return false;
        }

        static void Walk(string dir, int depth, int maxDepth, HashSet<string> hidden,
                         List<Entry> outList, string[] exts, string source, string group)
        {
            try
            {
                foreach (string f in Directory.GetFiles(dir))
                {
                    string ext = Path.GetExtension(f);
                    if (!Wanted(ext, exts)) continue;
                    if (SkipFile(f, source)) continue;
                    if (hidden.Contains(f)) continue;
                    TryAdd(outList, f, source, null, null, group);
                }
            }
            catch { }

            if (depth >= maxDepth) return;
            try
            {
                foreach (string d in Directory.GetDirectories(dir))
                {
                    string n = Path.GetFileName(d);
                    if (n.Length == 0 || n.StartsWith(".")) continue;
                    if (skipDirs.Contains(n) && source != "vault") continue;
                    if (IsReparse(d)) continue;
                    // First-level vault subfolders become phone-style folders;
                    // anything deeper stays in that same folder.
                    string childGroup = (source == "vault" && depth == 0) ? n : group;
                    Walk(d, depth + 1, maxDepth, hidden, outList, exts, source, childGroup);
                }
            }
            catch { }
        }

        // Immediate subdirectories of the vault, including empty ones, so the
        // UI can show a freshly created folder before anything is dropped in.
        public static List<string> ListVaultFolders(string vaultRoot)
        {
            List<string> folders = new List<string>();
            if (string.IsNullOrEmpty(vaultRoot) || !Directory.Exists(vaultRoot)) return folders;
            try
            {
                foreach (string d in Directory.GetDirectories(vaultRoot))
                {
                    string n = Path.GetFileName(d);
                    if (n.Length == 0 || n.StartsWith(".")) continue;
                    if (IsReparse(d)) continue;
                    folders.Add(n);
                }
            }
            catch { }
            folders.Sort(StringComparer.CurrentCultureIgnoreCase);
            return folders;
        }

        static void ScanProjects(ScanRoot root, HashSet<string> hidden, List<Entry> outList)
        {
            string[] dirs;
            try { dirs = Directory.GetDirectories(root.Path); }
            catch { return; }

            foreach (string dir in dirs)
            {
                try
                {
                    string n = Path.GetFileName(dir);
                    if (n.Length == 0 || n.StartsWith(".")) continue;
                    if (skipDirs.Contains(n)) continue;
                    if (IsReparse(dir)) continue;

                    Entry e = ResolveProject(dir);
                    if (e == null) continue;
                    if (hidden.Contains(e.Path)) continue;
                    outList.Add(e);
                }
                catch { }
            }
        }

        // One project = one entry. Priority:
        //   .applibrary manifest > start/run script > index.html > single exe.
        // Anything else is intentionally NOT listed, which is what keeps the web
        // category free of demos, vendored libs and one-off pages.
        static Entry ResolveProject(string dir)
        {
            string manifest = Path.Combine(dir, ".applibrary");
            string name = Path.GetFileName(dir);
            string entry = null;
            string args = null;
            EntryKind? kind = null;

            if (File.Exists(manifest))
            {
                try
                {
                    foreach (string raw in File.ReadAllLines(manifest, Encoding.UTF8))
                    {
                        string line = raw.Trim();
                        if (line.Length == 0 || line.StartsWith("#")) continue;
                        int idx = line.IndexOf('=');
                        if (idx <= 0) continue;
                        string k = line.Substring(0, idx).Trim().ToLowerInvariant();
                        string v = line.Substring(idx + 1).Trim();
                        if (k == "ignore" && (v == "1" || v.Equals("true", StringComparison.OrdinalIgnoreCase))) return null;
                        if (k == "name" && v.Length > 0) name = v;
                        if (k == "entry" && v.Length > 0) entry = v;
                        if (k == "args") args = v;
                        if (k == "kind")
                        {
                            if (v == "web") kind = EntryKind.Web;
                            else if (v == "script") kind = EntryKind.Script;
                            else if (v == "app") kind = EntryKind.Program;
                        }
                    }
                }
                catch { }
            }

            if (entry != null)
            {
                if (!Path.IsPathRooted(entry)) entry = Path.Combine(dir, entry);
                if (!File.Exists(entry) && !Directory.Exists(entry)) return null;
            }
            else
            {
                string[] scripts = { "start.bat", "run.bat", "launch.bat", "start.cmd", "run.cmd",
                                     "start.ps1", "run.ps1", "launch.ps1" };
                foreach (string s in scripts)
                {
                    string p = Path.Combine(dir, s);
                    if (File.Exists(p)) { entry = p; break; }
                }
                if (entry == null)
                {
                    string[] pages = { "index.html", "app.html", "main.html" };
                    foreach (string p in pages)
                    {
                        string f = Path.Combine(dir, p);
                        if (File.Exists(f)) { entry = f; break; }
                    }
                }
                if (entry == null)
                {
                    string[] exes;
                    try { exes = Directory.GetFiles(dir, "*.exe"); }
                    catch { exes = new string[0]; }
                    List<string> good = new List<string>();
                    foreach (string x in exes)
                    {
                        string bn = Path.GetFileName(x).ToLowerInvariant();
                        if (bn.StartsWith("unins") || bn.StartsWith("uninstall")) continue;
                        good.Add(x);
                    }
                    if (good.Count == 1) entry = good[0];
                }
                if (entry == null)
                {
                    string[] links;
                    try { links = Directory.GetFiles(dir, "*.url"); }
                    catch { links = new string[0]; }
                    if (links.Length == 1) entry = links[0];
                }
            }

            if (entry == null) return null;

            Entry e = new Entry();
            e.Path = entry;
            e.Name = name;
            e.Args = args;
            e.Source = "project";
            e.Kind = kind.HasValue ? kind.Value : KindOf(entry);
            return e;
        }

        static EntryKind KindOf(string path)
        {
            string ext = Path.GetExtension(path).ToLowerInvariant();
            if (ext == ".html" || ext == ".htm" || ext == ".url") return EntryKind.Web;
            if (ext == ".ps1" || ext == ".bat" || ext == ".cmd") return EntryKind.Script;
            return EntryKind.Program;
        }

        static void TryAdd(List<Entry> list, string path, string source, string name, string selfKey, string group)
        {
            if (selfKey != null)
            {
                string k = Path.GetFullPath(path).Trim().ToLowerInvariant();
                if (k == selfKey) return;
            }
            Entry e = new Entry();
            e.Path = path;
            e.Name = name != null ? name : Naming.DisplayName(path);
            e.Source = source;
            e.Group = group ?? "";
            e.Kind = KindOf(path);
            // A .lnk to a .bat/.cmd/.ps1 is a script, not an app. Resolve the
            // target once; KeyFor caches it for the de-duplication pass.
            if (e.Kind == EntryKind.Program &&
                string.Equals(Path.GetExtension(path), ".lnk", StringComparison.OrdinalIgnoreCase))
            {
                string target = KeyFor(path);
                if (target != null) e.Kind = KindOf(target);
            }
            list.Add(e);
        }

        public static string KeyFor(string path)
        {
            string ext = Path.GetExtension(path).ToLowerInvariant();
            if (ext == ".lnk")
            {
                string cached;
                if (linkCache.TryGetValue(path, out cached)) return cached;
                bool emptyTarget = false;
                try
                {
                    Type t = Type.GetTypeFromProgID("WScript.Shell");
                    if (t != null)
                    {
                        object sh = Activator.CreateInstance(t);
                        object lnk = t.InvokeMember("CreateShortcut", BindingFlags.InvokeMethod, null, sh, new object[] { path });
                        string target = (string)t.InvokeMember("TargetPath", BindingFlags.GetProperty, null, lnk, null);
                        if (!string.IsNullOrEmpty(target))
                        {
                            if (!File.Exists(target) && !Directory.Exists(target))
                            {
                                linkCache[path] = null;
                                return null;
                            }
                            string key = Path.GetFullPath(target).Trim().ToLowerInvariant();
                            linkCache[path] = key;
                            return key;
                        }
                        emptyTarget = true;
                    }
                }
                catch { }
                // Shell namespace shortcuts (Control Panel, This PC, ...) have no
                // filesystem target. Key them by file content so a copy living in
                // the vault de-duplicates the Start Menu original.
                if (emptyTarget)
                {
                    try
                    {
                        byte[] hash = System.Security.Cryptography.SHA256.Create().ComputeHash(File.ReadAllBytes(path));
                        StringBuilder hb = new StringBuilder("lnk:");
                        foreach (byte b in hash) hb.Append(b.ToString("x2"));
                        string hk = hb.ToString();
                        linkCache[path] = hk;
                        return hk;
                    }
                    catch { linkCache[path] = null; return null; }
                }
            }
            try { return Path.GetFullPath(path).Trim().ToLowerInvariant(); }
            catch { return null; }
        }
    }

    static class IconExtractor
    {
        [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
        struct SHFILEINFO
        {
            public IntPtr hIcon;
            public int iIcon;
            public uint dwAttributes;
            [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 260)]
            public string szDisplayName;
            [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 80)]
            public string szTypeName;
        }

        [DllImport("shell32.dll", CharSet = CharSet.Unicode)]
        static extern IntPtr SHGetFileInfo(string pszPath, uint dwFileAttributes,
                                           ref SHFILEINFO psfi, uint cbFileInfo, uint uFlags);
        [DllImport("shell32.dll")]
        static extern int SHGetImageList(int iImageList, ref Guid riid, out IntPtr ppv);
        [DllImport("comctl32.dll")]
        static extern IntPtr ImageList_GetIcon(IntPtr himl, int i, int flags);
        [DllImport("user32.dll")]
        static extern bool DestroyIcon(IntPtr hIcon);

        const uint SHGFI_SYSICONINDEX = 0x4000;
        const int ILD_TRANSPARENT = 1;
        const int SHIL_JUMBO = 4;
        const int SHIL_EXTRALARGE = 2;
        const int SHIL_LARGE = 0;

        static readonly Dictionary<string, string> cache =
            new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        static readonly object gate = new object();

        public static string Get(string path, int size)
        {
            string key = path + "|" + size;
            lock (gate)
            {
                string cached;
                if (cache.TryGetValue(key, out cached)) return cached;
                string data = Extract(path, size);
                cache[key] = data;
                return data;
            }
        }

        [DllImport("shell32.dll", CharSet = CharSet.Unicode)]
        static extern int ExtractIconEx(string file, int index, IntPtr[] large, IntPtr[] small, int count);
        [DllImport("user32.dll", CharSet = CharSet.Unicode)]
        static extern int PrivateExtractIcons(string file, int index, int cx, int cy, IntPtr[] icons, uint[] ids, int n, int flags);

        static string Extract(string path, int size)
        {
            bool round = false;
            Bitmap bmp = null;
            string ext = Path.GetExtension(path).ToLowerInvariant();

            if (ext == ".lnk")
            {
                string target, args, iconLoc;
                if (TryLnk(path, out target, out args, out iconLoc))
                {
                    int app = SteamId(args);
                    if (app > 0) { bmp = SteamCover(app); round = bmp != null; }
                    if (bmp == null) bmp = FromIconLocation(iconLoc);
                    if (bmp == null && !string.IsNullOrEmpty(target) && File.Exists(target))
                    {
                        bmp = PrivateIcon(target, 0);
                        if (bmp == null) bmp = ExtractBitmap(target);
                    }
                }
            }
            else if (ext == ".url")
            {
                int app = SteamIdFromUrl(path);
                if (app > 0) { bmp = SteamCover(app); round = bmp != null; }
            }

            if (bmp == null) bmp = PrivateIcon(path, 0);
            if (bmp == null) bmp = ExtractBitmap(path);
            if (bmp == null) return null;
            try
            {
                using (bmp)
                {
                    Bitmap work = round ? bmp : Trim(bmp);
                    Bitmap dst = new Bitmap(size, size, PixelFormat.Format32bppArgb);
                    using (Graphics g = Graphics.FromImage(dst))
                    {
                        g.InterpolationMode = InterpolationMode.HighQualityBicubic;
                        g.SmoothingMode = SmoothingMode.HighQuality;
                        g.PixelOffsetMode = PixelOffsetMode.HighQuality;
                        g.Clear(Color.Transparent);
                        int max = round ? size : (int)(size * 0.94);
                        double sc = Math.Min((double)max / work.Width, (double)max / work.Height);
                        int dw = Math.Max(1, (int)(work.Width * sc));
                        int dh = Math.Max(1, (int)(work.Height * sc));
                        Rectangle targetRect = new Rectangle((size - dw) / 2, (size - dh) / 2, dw, dh);
                        if (round)
                        {
                            using (GraphicsPath p = RoundRect(new Rectangle(0, 0, size, size), (int)(size * 0.22)))
                            {
                                g.SetClip(p);
                                g.DrawImage(work, targetRect);
                            }
                        }
                        else
                        {
                            g.DrawImage(work, targetRect);
                        }
                        if (work != bmp) work.Dispose();
                    }
                    using (MemoryStream ms = new MemoryStream())
                    {
                        dst.Save(ms, ImageFormat.Png);
                        dst.Dispose();
                        return "data:image/png;base64," + Convert.ToBase64String(ms.ToArray());
                    }
                }
            }
            catch { return null; }
        }

        static GraphicsPath RoundRect(Rectangle r, int radius)
        {
            GraphicsPath p = new GraphicsPath();
            int d = radius * 2;
            p.AddArc(r.X, r.Y, d, d, 180, 90);
            p.AddArc(r.Right - d, r.Y, d, d, 270, 90);
            p.AddArc(r.Right - d, r.Bottom - d, d, d, 0, 90);
            p.AddArc(r.X, r.Bottom - d, d, d, 90, 90);
            p.CloseFigure();
            return p;
        }

        static bool TryLnk(string path, out string target, out string args, out string iconLoc)
        {
            target = args = iconLoc = null;
            try
            {
                Type t = Type.GetTypeFromProgID("WScript.Shell");
                if (t == null) return false;
                object sh = Activator.CreateInstance(t);
                object lnk = t.InvokeMember("CreateShortcut", BindingFlags.InvokeMethod, null, sh, new object[] { path });
                target = (string)t.InvokeMember("TargetPath", BindingFlags.GetProperty, null, lnk, null);
                args = (string)t.InvokeMember("Arguments", BindingFlags.GetProperty, null, lnk, null);
                iconLoc = (string)t.InvokeMember("IconLocation", BindingFlags.GetProperty, null, lnk, null);
                return true;
            }
            catch { return false; }
        }

        static Bitmap FromIconLocation(string loc)
        {
            if (string.IsNullOrEmpty(loc)) return null;
            string file = loc;
            int idx = 0;
            int c = loc.LastIndexOf(',');
            if (c > 0)
            {
                file = loc.Substring(0, c).Trim().Trim('"');
                int.TryParse(loc.Substring(c + 1).Trim(), out idx);
            }
            if (file.Length == 0 || !File.Exists(file)) return null;
            Bitmap b = PrivateIcon(file, idx);
            if (b != null) return b;
            b = IconEx(file, idx);
            if (b != null) return b;
            return ExtractBitmap(file);
        }

        static Bitmap PrivateIcon(string file, int index)
        {
            try
            {
                IntPtr[] icons = new IntPtr[1];
                uint[] ids = new uint[1];
                int n = PrivateExtractIcons(file, index, 256, 256, icons, ids, 1, 0);
                if (n <= 0 || icons[0] == IntPtr.Zero) return null;
                try
                {
                    using (Icon ico = Icon.FromHandle(icons[0]))
                    {
                        Bitmap b = new Bitmap(ico.Width, ico.Height, PixelFormat.Format32bppArgb);
                        using (Graphics g = Graphics.FromImage(b)) g.DrawIcon(ico, 0, 0);
                        return b;
                    }
                }
                finally { DestroyIcon(icons[0]); }
            }
            catch { return null; }
        }

        static Bitmap Trim(Bitmap src)
        {
            try
            {
                int w = src.Width, h = src.Height;
                BitmapData data = src.LockBits(new Rectangle(0, 0, w, h),
                    ImageLockMode.ReadOnly, PixelFormat.Format32bppArgb);
                int stride = data.Stride;
                byte[] buf = new byte[stride * h];
                Marshal.Copy(data.Scan0, buf, 0, buf.Length);
                src.UnlockBits(data);
                int minX = w, minY = h, maxX = -1, maxY = -1;
                for (int y = 0; y < h; y++)
                {
                    int row = y * stride;
                    for (int x = 0; x < w; x++)
                    {
                        if (buf[row + x * 4 + 3] > 8)
                        {
                            if (x < minX) minX = x;
                            if (x > maxX) maxX = x;
                            if (y < minY) minY = y;
                            if (y > maxY) maxY = y;
                        }
                    }
                }
                if (maxX < 0) return src;
                int cw = maxX - minX + 1, ch = maxY - minY + 1;
                if (cw == w && ch == h) return src;
                return src.Clone(new Rectangle(minX, minY, cw, ch), PixelFormat.Format32bppArgb);
            }
            catch { return src; }
        }

        static Bitmap IconEx(string file, int idx)
        {
            try
            {
                IntPtr[] large = new IntPtr[1];
                IntPtr[] small = new IntPtr[1];
                int n = ExtractIconEx(file, idx, large, small, 1);
                IntPtr h = large[0] != IntPtr.Zero ? large[0] : small[0];
                if (n <= 0 || h == IntPtr.Zero) return null;
                try
                {
                    using (Icon ico = Icon.FromHandle(h))
                    {
                        Bitmap b = new Bitmap(ico.Width, ico.Height, PixelFormat.Format32bppArgb);
                        using (Graphics g = Graphics.FromImage(b)) g.DrawIcon(ico, 0, 0);
                        return b;
                    }
                }
                finally
                {
                    if (large[0] != IntPtr.Zero) DestroyIcon(large[0]);
                    if (small[0] != IntPtr.Zero) DestroyIcon(small[0]);
                }
            }
            catch { return null; }
        }

        static int SteamId(string args)
        {
            if (string.IsNullOrEmpty(args)) return 0;
            int i = args.IndexOf("-applaunch", StringComparison.OrdinalIgnoreCase);
            if (i >= 0) i += "-applaunch".Length;
            else
            {
                i = args.IndexOf("steam://rungameid/", StringComparison.OrdinalIgnoreCase);
                if (i < 0) return 0;
                i += "steam://rungameid/".Length;
            }
            while (i < args.Length && args[i] == ' ') i++;
            int start = i;
            while (i < args.Length && char.IsDigit(args[i])) i++;
            int id;
            return int.TryParse(args.Substring(start, i - start), out id) ? id : 0;
        }

        static int SteamIdFromUrl(string path)
        {
            try
            {
                foreach (string line in File.ReadAllLines(path))
                {
                    string t = line.Trim();
                    if (t.StartsWith("URL=", StringComparison.OrdinalIgnoreCase))
                        return SteamId(t.Substring(4));
                }
            }
            catch { }
            return 0;
        }

        static string steamRoot;

        static string SteamRoot()
        {
            if (steamRoot != null) return steamRoot;
            try
            {
                object v = Microsoft.Win32.Registry.GetValue(
                    @"HKEY_CURRENT_USER\Software\Valve\Steam", "SteamPath", null);
                if (v is string) steamRoot = ((string)v).Replace('/', '\\');
            }
            catch { }
            return steamRoot;
        }

        static Bitmap SteamCover(int appId)
        {
            string root = SteamRoot();
            if (root == null) return null;
            string dir = Path.Combine(root, "appcache", "librarycache", appId.ToString());
            if (!Directory.Exists(dir)) return null;
            try
            {
                string cover = Path.Combine(dir, "library_600x900.jpg");
                if (File.Exists(cover))
                {
                    using (Image img = Image.FromFile(cover))
                    {
                        int s = Math.Min(img.Width, img.Height);
                        int x = (img.Width - s) / 2;
                        int y = (img.Height - s) / 2;
                        Bitmap b = new Bitmap(s, s, PixelFormat.Format32bppArgb);
                        using (Graphics g = Graphics.FromImage(b))
                        {
                            g.InterpolationMode = InterpolationMode.HighQualityBicubic;
                            g.DrawImage(img, new Rectangle(0, 0, s, s),
                                        new Rectangle(x, y, s, s), GraphicsUnit.Pixel);
                        }
                        return b;
                    }
                }
                string legacy = Path.Combine(root, "appcache", "librarycache", appId + "_icon.jpg");
                if (File.Exists(legacy))
                {
                    using (Image img = Image.FromFile(legacy)) return new Bitmap(img);
                }
                FileInfo best = null;
                foreach (string f in Directory.GetFiles(dir, "*.jpg"))
                {
                    FileInfo fi = new FileInfo(f);
                    if (fi.Length < 20000 && (best == null || fi.Length < best.Length)) best = fi;
                }
                if (best != null)
                {
                    using (Image img = Image.FromFile(best.FullName)) return new Bitmap(img);
                }
            }
            catch { }
            return null;
        }

        static Bitmap ExtractBitmap(string path)
        {
            try
            {
                SHFILEINFO info = new SHFILEINFO();
                IntPtr r = SHGetFileInfo(path, 0, ref info, (uint)Marshal.SizeOf(typeof(SHFILEINFO)), SHGFI_SYSICONINDEX);
                if (r != IntPtr.Zero)
                {
                    Guid iid = new Guid("46EB5926-582E-4017-9FDF-E8998DAA0950");
                    int[] sizes = { SHIL_JUMBO, SHIL_EXTRALARGE, SHIL_LARGE };
                    foreach (int s in sizes)
                    {
                        IntPtr list = IntPtr.Zero;
                        int hr = SHGetImageList(s, ref iid, out list);
                        if (hr != 0 || list == IntPtr.Zero) continue;
                        IntPtr h = ImageList_GetIcon(list, info.iIcon, ILD_TRANSPARENT);
                        if (h == IntPtr.Zero) continue;
                        try
                        {
                            using (Icon ico = Icon.FromHandle(h))
                            {
                                Bitmap b = new Bitmap(ico.Width, ico.Height, PixelFormat.Format32bppArgb);
                                using (Graphics g = Graphics.FromImage(b)) g.DrawIcon(ico, 0, 0);
                                return b;
                            }
                        }
                        finally
                        {
                            DestroyIcon(h);
                        }
                    }
                }
            }
            catch { }
            try
            {
                using (Icon ico = Icon.ExtractAssociatedIcon(path))
                {
                    if (ico != null)
                    {
                        Bitmap b = new Bitmap(ico.Width, ico.Height, PixelFormat.Format32bppArgb);
                        using (Graphics g = Graphics.FromImage(b)) g.DrawIcon(ico, 0, 0);
                        return b;
                    }
                }
            }
            catch { }
            return null;
        }
    }

    class LogoForm : Form
    {
        [StructLayout(LayoutKind.Sequential)]
        struct POINT { public int X, Y; }
        [StructLayout(LayoutKind.Sequential)]
        struct SIZE { public int CX, CY; }
        [StructLayout(LayoutKind.Sequential, Pack = 1)]
        struct BLENDFUNCTION { public byte BlendOp, BlendFlags, SourceConstantAlpha, AlphaFormat; }

        [DllImport("user32.dll")] static extern IntPtr GetDC(IntPtr hWnd);
        [DllImport("user32.dll")] static extern int ReleaseDC(IntPtr hWnd, IntPtr hDC);
        [DllImport("user32.dll")] static extern bool UpdateLayeredWindow(IntPtr hWnd, IntPtr hdcDst,
            ref POINT pptDst, ref SIZE psize, IntPtr hdcSrc, ref POINT pptSrc, int crKey,
            ref BLENDFUNCTION pblend, int dwFlags);
        [DllImport("gdi32.dll")] static extern IntPtr CreateCompatibleDC(IntPtr hdc);
        [DllImport("gdi32.dll")] static extern bool DeleteDC(IntPtr hdc);
        [DllImport("gdi32.dll")] static extern IntPtr SelectObject(IntPtr hdc, IntPtr h);
        [DllImport("gdi32.dll")] static extern bool DeleteObject(IntPtr h);
        [DllImport("user32.dll")] static extern bool SetWindowPos(IntPtr hWnd, IntPtr insertAfter,
            int x, int y, int cx, int cy, uint flags);

        const int ULW_ALPHA = 0x02;
        const byte AC_SRC_OVER = 0x00;
        const byte AC_SRC_ALPHA = 0x01;

        readonly int size = 360;
        readonly Bitmap canvas;
        readonly Bitmap logo;
        readonly System.Windows.Forms.Timer timer;
        readonly Stopwatch sw = Stopwatch.StartNew();
        bool launching;
        long launchAt;

        public LogoForm()
        {
            FormBorderStyle = FormBorderStyle.None;
            ShowInTaskbar = false;
            StartPosition = FormStartPosition.Manual;
            TopMost = true;
            BackColor = Color.Black;
            Size = new Size(size, size);
            Rectangle b = Screen.FromPoint(Cursor.Position).Bounds;
            Location = new Point(b.X + (b.Width - size) / 2, b.Y + (b.Height - size) / 2);
            canvas = new Bitmap(size, size, PixelFormat.Format32bppArgb);
            logo = null;
            string icoPath = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "app.ico");
            try { logo = LoadIcon256(icoPath); } catch { }
            if (logo == null)
            {
                try { using (Icon ic = new Icon(icoPath)) logo = ic.ToBitmap(); } catch { }
            }

            timer = new System.Windows.Forms.Timer();
            timer.Interval = 16;
            timer.Tick += delegate { Render(); };
            timer.Start();
        }

        static Bitmap LoadIcon256(string path)
        {
            byte[] data = File.ReadAllBytes(path);
            if (data.Length < 6) return null;
            int count = BitConverter.ToUInt16(data, 4);
            int bestOff = -1, bestLen = 0, bestSize = 0;
            for (int i = 0; i < count; i++)
            {
                int e = 6 + i * 16;
                if (e + 16 > data.Length) break;
                int w = data[e]; if (w == 0) w = 256;
                int len = BitConverter.ToInt32(data, e + 8);
                int off = BitConverter.ToInt32(data, e + 12);
                if (off < 0 || len <= 0 || off + len > data.Length) continue;
                if (w >= bestSize) { bestSize = w; bestOff = off; bestLen = len; }
            }
            if (bestOff < 0) return null;
            if (bestLen > 8 && data[bestOff] == 0x89 && data[bestOff + 1] == 0x50 &&
                data[bestOff + 2] == 0x4E && data[bestOff + 3] == 0x47)
            {
                using (MemoryStream ms = new MemoryStream(data, bestOff, bestLen))
                using (Image tmp = Image.FromStream(ms))
                    return new Bitmap(tmp);
            }
            try
            {
                using (Icon ic = new Icon(path, bestSize, bestSize)) return ic.ToBitmap();
            }
            catch { return null; }
        }

        public void BringAbove()
        {
            if (!IsHandleCreated) return;
            // HWND_TOPMOST, SWP_NOSIZE | SWP_NOMOVE | SWP_NOACTIVATE
            SetWindowPos(Handle, new IntPtr(-1), 0, 0, 0, 0, 0x0001 | 0x0002 | 0x0010);
        }

        public void BeginLaunch()
        {
            if (launching) return;
            launching = true;
            launchAt = sw.ElapsedMilliseconds;
        }

        protected override CreateParams CreateParams
        {
            get
            {
                CreateParams cp = base.CreateParams;
                cp.ExStyle |= 0x00080000; // WS_EX_LAYERED
                cp.ExStyle |= 0x00000080; // WS_EX_TOOLWINDOW
                cp.ExStyle |= 0x00000020; // WS_EX_TRANSPARENT
                cp.ExStyle |= 0x08000000; // WS_EX_NOACTIVATE
                return cp;
            }
        }

        void Render()
        {
            if (!IsHandleCreated || IsDisposed) return;
            double now = sw.ElapsedMilliseconds;
            float scale, alpha;
            if (launching)
            {
                float p = (float)Math.Min(1.0, (now - launchAt) / 320.0);
                float e = 1f - (float)Math.Pow(1 - p, 3);
                scale = 1f + 0.55f * e;
                alpha = 1f - p;
                if (p >= 1f) { timer.Stop(); Close(); return; }
            }
            else
            {
                scale = 1f + 0.03f * (float)Math.Sin(now / 1600.0 * Math.PI * 2);
                alpha = 1f;
            }

            using (Graphics g = Graphics.FromImage(canvas))
            {
                g.Clear(Color.Transparent);
                g.SmoothingMode = SmoothingMode.AntiAlias;
                g.InterpolationMode = InterpolationMode.HighQualityBicubic;
                g.PixelOffsetMode = PixelOffsetMode.HighQuality;
                float cx = size / 2f, cy = size / 2f;

                float glowR = 158f * scale;
                using (GraphicsPath p = new GraphicsPath())
                {
                    p.AddEllipse(cx - glowR, cy - glowR, glowR * 2, glowR * 2);
                    using (PathGradientBrush pg = new PathGradientBrush(p))
                    {
                        double pulse = launching ? 1.0 : (0.85 + 0.15 * Math.Sin(now / 1200.0 * Math.PI * 2));
                        int a = Math.Max(0, (int)(44 * alpha * pulse));
                        pg.CenterColor = Color.FromArgb(a, 80, 120, 255);
                        pg.SurroundColors = new Color[] { Color.FromArgb(0, 80, 120, 255) };
                        g.FillPath(pg, p);
                    }
                }

                if (logo != null)
                {
                    float s = 144f * scale;
                    Rectangle dst = new Rectangle((int)(cx - s / 2), (int)(cy - s / 2), (int)s, (int)s);
                    if (alpha >= 0.999f)
                    {
                        g.DrawImage(logo, dst);
                    }
                    else
                    {
                        ColorMatrix cm = new ColorMatrix();
                        cm.Matrix33 = Math.Max(0f, alpha);
                        using (ImageAttributes ia = new ImageAttributes())
                        {
                            ia.SetColorMatrix(cm, ColorMatrixFlag.Default, ColorAdjustType.Bitmap);
                            g.DrawImage(logo, dst, 0, 0, logo.Width, logo.Height, GraphicsUnit.Pixel, ia);
                        }
                    }
                }
            }
            ApplyLayered();
        }

        void ApplyLayered()
        {
            IntPtr screenDc = GetDC(IntPtr.Zero);
            IntPtr memDc = CreateCompatibleDC(screenDc);
            IntPtr hBmp = IntPtr.Zero;
            IntPtr old = IntPtr.Zero;
            try
            {
                hBmp = canvas.GetHbitmap(Color.FromArgb(0));
                old = SelectObject(memDc, hBmp);
                SIZE sz = new SIZE(); sz.CX = size; sz.CY = size;
                POINT src = new POINT(); src.X = 0; src.Y = 0;
                POINT dst = new POINT(); dst.X = Left; dst.Y = Top;
                BLENDFUNCTION bf = new BLENDFUNCTION();
                bf.BlendOp = AC_SRC_OVER;
                bf.SourceConstantAlpha = 255;
                bf.AlphaFormat = AC_SRC_ALPHA;
                UpdateLayeredWindow(Handle, screenDc, ref dst, ref sz, memDc, ref src, 0, ref bf, ULW_ALPHA);
            }
            finally
            {
                if (old != IntPtr.Zero) SelectObject(memDc, old);
                if (hBmp != IntPtr.Zero) DeleteObject(hBmp);
                DeleteDC(memDc);
                ReleaseDC(IntPtr.Zero, screenDc);
            }
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing)
            {
                try { timer.Stop(); timer.Dispose(); } catch { }
                if (canvas != null) canvas.Dispose();
                if (logo != null) logo.Dispose();
            }
            base.Dispose(disposing);
        }
    }

    [StructLayout(LayoutKind.Sequential)]
    struct POINTL { public int x; public int y; }

    [ComImport, Guid("00000122-0000-0000-C000-000000000046"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    interface IOleDropTarget
    {
        [PreserveSig] int DragEnter(
            [MarshalAs(UnmanagedType.Interface)] System.Runtime.InteropServices.ComTypes.IDataObject pDataObj,
            uint grfKeyState, POINTL pt, ref uint pdwEffect);
        [PreserveSig] int DragOver(uint grfKeyState, POINTL pt, ref uint pdwEffect);
        [PreserveSig] int DragLeave();
        [PreserveSig] int Drop(
            [MarshalAs(UnmanagedType.Interface)] System.Runtime.InteropServices.ComTypes.IDataObject pDataObj,
            uint grfKeyState, POINTL pt, ref uint pdwEffect);
    }

    [ComVisible(true)]
    class NativeDropTarget : IOleDropTarget
    {
        readonly LauncherForm form;
        readonly Dictionary<IntPtr, bool> registered = new Dictionary<IntPtr, bool>();
        const uint DROPEFFECT_COPY = 1;
        const uint DROPEFFECT_NONE = 0;
        int lastOverTick;

        [DllImport("ole32.dll")] static extern int RegisterDragDrop(IntPtr hwnd, IOleDropTarget pDropTarget);
        [DllImport("ole32.dll")] static extern int RevokeDragDrop(IntPtr hwnd);
        [DllImport("ole32.dll")] static extern void ReleaseStgMedium(ref System.Runtime.InteropServices.ComTypes.STGMEDIUM pmedium);
        [DllImport("shell32.dll", CharSet = CharSet.Unicode, EntryPoint = "DragQueryFileW")]
        static extern uint DragQueryFileLen(IntPtr hDrop, uint iFile, IntPtr lpszFile, uint cch);
        [DllImport("shell32.dll", CharSet = CharSet.Unicode, EntryPoint = "DragQueryFileW")]
        static extern uint DragQueryFile(IntPtr hDrop, uint iFile, StringBuilder lpszFile, uint cch);
        [DllImport("user32.dll")]
        static extern bool EnumChildWindows(IntPtr hWndParent, EnumChildProc lpEnumFunc, IntPtr lParam);
        [DllImport("user32.dll")]
        static extern bool GetCursorPos(out POINTL lpPoint);
        delegate bool EnumChildProc(IntPtr hwnd, IntPtr lParam);

        public NativeDropTarget(LauncherForm owner)
        {
            form = owner;
        }

        public void Register(IntPtr root)
        {
            if (root == IntPtr.Zero) return;
            RegisterOne(root);
            try
            {
                EnumChildWindows(root, delegate(IntPtr hwnd, IntPtr lParam)
                {
                    RegisterOne(hwnd);
                    return true;
                }, IntPtr.Zero);
            }
            catch { }
        }

        void RegisterOne(IntPtr hwnd)
        {
            if (hwnd == IntPtr.Zero || registered.ContainsKey(hwnd)) return;
            try
            {
                int hr = RegisterDragDrop(hwnd, this);
                if (hr != 0)
                {
                    // WebView2 may already own the drop target on its child
                    // HWNDs. We disabled its internal external-drop handling,
                    // so replace that target with ours.
                    try { RevokeDragDrop(hwnd); } catch { }
                    hr = RegisterDragDrop(hwnd, this);
                }
                if (hr == 0) registered[hwnd] = true;
                else AppLog.Write("app", "RegisterDragDrop failed hwnd=" + hwnd + " hr=0x" + hr.ToString("X8"));
            }
            catch { }
        }

        public void UnregisterAll()
        {
            foreach (IntPtr hwnd in new List<IntPtr>(registered.Keys))
            {
                try { RevokeDragDrop(hwnd); } catch { }
            }
            registered.Clear();
        }

        static bool HasFiles(object dataObj)
        {
            try
            {
                System.Runtime.InteropServices.ComTypes.IDataObject data =
                    dataObj as System.Runtime.InteropServices.ComTypes.IDataObject;
                if (data == null) return false;
                System.Runtime.InteropServices.ComTypes.FORMATETC fmt =
                    new System.Runtime.InteropServices.ComTypes.FORMATETC();
                fmt.cfFormat = 15; // CF_HDROP
                fmt.dwAspect = System.Runtime.InteropServices.ComTypes.DVASPECT.DVASPECT_CONTENT;
                fmt.lindex = -1;
                fmt.tymed = System.Runtime.InteropServices.ComTypes.TYMED.TYMED_HGLOBAL;
                return data.QueryGetData(ref fmt) == 0;
            }
            catch { return false; }
        }

        static string[] ParseFiles(object dataObj)
        {
            List<string> paths = new List<string>();
            System.Runtime.InteropServices.ComTypes.STGMEDIUM stg =
                new System.Runtime.InteropServices.ComTypes.STGMEDIUM();
            bool fetched = false;
            try
            {
                System.Runtime.InteropServices.ComTypes.IDataObject data =
                    dataObj as System.Runtime.InteropServices.ComTypes.IDataObject;
                if (data == null) return new string[0];
                System.Runtime.InteropServices.ComTypes.FORMATETC fmt =
                    new System.Runtime.InteropServices.ComTypes.FORMATETC();
                fmt.cfFormat = 15;
                fmt.dwAspect = System.Runtime.InteropServices.ComTypes.DVASPECT.DVASPECT_CONTENT;
                fmt.lindex = -1;
                fmt.tymed = System.Runtime.InteropServices.ComTypes.TYMED.TYMED_HGLOBAL;
                data.GetData(ref fmt, out stg);
                fetched = true;
                IntPtr hDrop = stg.unionmember;
                if (hDrop == IntPtr.Zero) return new string[0];
                uint count = DragQueryFileLen(hDrop, 0xFFFFFFFF, IntPtr.Zero, 0);
                for (uint i = 0; i < count; i++)
                {
                    uint len = DragQueryFileLen(hDrop, i, IntPtr.Zero, 0);
                    StringBuilder sb = new StringBuilder((int)len + 2);
                    DragQueryFile(hDrop, i, sb, (uint)sb.Capacity);
                    if (sb.Length > 0) paths.Add(sb.ToString());
                }
            }
            catch { }
            finally
            {
                if (fetched)
                {
                    try { ReleaseStgMedium(ref stg); } catch { }
                }
            }
            return paths.ToArray();
        }

        void SendOver(string phase, POINTL pt)
        {
            try
            {
                Point p = form.PointToClient(new Point(pt.x, pt.y));
                form.OnExternalDrag(phase, null, p.X, p.Y);
            }
            catch { }
        }

        public int DragEnter(System.Runtime.InteropServices.ComTypes.IDataObject pDataObj, uint grfKeyState, POINTL pt, ref uint pdwEffect)
        {
            if (!HasFiles(pDataObj)) { pdwEffect = DROPEFFECT_NONE; return 0; }
            pdwEffect = DROPEFFECT_COPY;
            lastOverTick = Environment.TickCount;
            SendOver("enter", pt);
            return 0;
        }

        public int DragOver(uint grfKeyState, POINTL pt, ref uint pdwEffect)
        {
            pdwEffect = DROPEFFECT_COPY;
            int now = Environment.TickCount;
            if (now - lastOverTick >= 35)
            {
                lastOverTick = now;
                SendOver("over", pt);
            }
            return 0;
        }

        public int DragLeave()
        {
            form.OnExternalDrag("leave", null, 0, 0);
            return 0;
        }

        public int Drop(System.Runtime.InteropServices.ComTypes.IDataObject pDataObj, uint grfKeyState, POINTL pt, ref uint pdwEffect)
        {
            pdwEffect = DROPEFFECT_COPY;
            string[] paths = ParseFiles(pDataObj);
            POINTL cur;
            if (GetCursorPos(out cur)) pt = cur;
            try
            {
                Point p = form.PointToClient(new Point(pt.x, pt.y));
                form.OnExternalDrag(paths.Length > 0 ? "drop" : "leave", paths, p.X, p.Y);
            }
            catch { form.OnExternalDrag("leave", null, 0, 0); }
            return 0;
        }
    }

    class UndoRecord
    {
        public List<MovePair> Moves = new List<MovePair>();
        public List<MovePair> Dirs = new List<MovePair>();
        public List<string> DeleteFiles = new List<string>();
        public List<string> RemoveDirsIfEmpty = new List<string>();
    }

    class MovePair
    {
        public string From;
        public string To;
        public MovePair(string from, string to) { From = from; To = to; }
    }

    class LauncherForm : Form
    {
        Config cfg;
        WebView2 web;
        LogoForm logo;
        System.Windows.Forms.Timer revealFallback;
        IVirtualDesktopManager vdm;
        System.Windows.Forms.Timer vdmTimer;
        bool lastOnCurrent = true;
        bool isFullscreen;
        Rectangle fullBounds;
        bool revealed;
        bool firstRender;
        bool iconsReady;
        bool scanning;
        volatile int scanGen;
        readonly Stopwatch boot = Stopwatch.StartNew();
        readonly Dictionary<string, string> iconByPath = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        string lastSignature = "";
        string cachePath;
        string layoutPath;
        readonly Dictionary<string, List<string>> layout = new Dictionary<string, List<string>>(StringComparer.OrdinalIgnoreCase);
        bool cacheSent;
        bool startHidden;
        bool webReady;
        bool exiting;
        bool testMode;
        bool closing;
        NotifyIcon trayIcon;
        ContextMenuStrip trayMenu;
        Icon trayIconImage;
        bool trayHintShown;
        NativeDropTarget dropTarget;
        System.Windows.Forms.Timer dropTimer;
        const int HotkeyId = 0x4C42;
        bool hotkeyRegistered;
        string hotkeyError;
        int undoSeq;
        readonly Dictionary<int, UndoRecord> undos = new Dictionary<int, UndoRecord>();

        void LogBoot(string msg)
        {
            AppLog.Write("scan", DateTime.Now.ToString("HH:mm:ss.fff") + " boot " + boot.ElapsedMilliseconds + "ms " + msg);
        }

        public LauncherForm(LogoForm logoForm, bool startHiddenFlag)
        {
            logo = logoForm;
            startHidden = startHiddenFlag;
            Text = L.AppName;
            AutoScaleMode = AutoScaleMode.None;
            FormBorderStyle = FormBorderStyle.None;
            StartPosition = FormStartPosition.Manual;
            BackColor = Color.FromArgb(13, 14, 18);
            ShowInTaskbar = false;
            DoubleBuffered = true;
            testMode = Array.IndexOf(Environment.GetCommandLineArgs(), "--test") >= 0;
            if (startHidden) cfg = new Config();
            try
            {
                cfg = Config.Load(AppPaths.ConfigPath);
            }
            catch
            {
                cfg = new Config();
                cfg.FilePath = AppPaths.ConfigPath;
            }

            Screen scr = Screen.FromPoint(Cursor.Position);
            Rectangle screen = scr.Bounds;
            Rectangle work = scr.WorkingArea;
            bool windowed = !testMode && cfg.Display == "window";
            FormBorderStyle = FormBorderStyle.None;
            ShowInTaskbar = false;
            if (testMode)
            {
                fullBounds = new Rectangle(120, 120, 1200, 760);
            }
            else if (windowed)
            {
                MaximizeBox = false;
                int w = Math.Min(1280, work.Width - 120);
                int h = Math.Min(800, work.Height - 120);
                fullBounds = new Rectangle(work.X + (work.Width - w) / 2, work.Y + (work.Height - h) / 2, w, h);
            }
            else
            {
                // "Maximized": fill the work area but leave the taskbar visible.
                fullBounds = work;
            }
            Bounds = fullBounds;
            isFullscreen = !testMode && !windowed;
            // Load WebView2 off-screen behind the floating logo, then move in.
            Location = new Point(-fullBounds.Width - 200, fullBounds.Y);
            TopMost = false;

            cachePath = AppPaths.CachePath;
            AppPaths.EnsureDir(Path.GetDirectoryName(cachePath));
            AppPaths.EnsureDir(AppPaths.LogsDir);
            layoutPath = AppPaths.LayoutPath;
            LoadLayout();

            foreach (ScanRoot r in cfg.Roots)
            {
                if (r.Mode == ScanMode.Vault)
                {
                    try { if (!Directory.Exists(r.Path)) Directory.CreateDirectory(r.Path); }
                    catch { }
                }
            }

            if (!testMode)
            {
                // Keep registry state in sync with config on normal launches.
                try { ShellIntegration.SetEnabled(cfg.ExplorerMenu); } catch { }
                try { StartupHelper.SetAutostart(cfg.Autostart); } catch { }
            }
            Load += delegate
            {
                LogBoot("form load");
                try { Application.OleRequired(); } catch { }
                dropTarget = new NativeDropTarget(this);
                dropTarget.Register(Handle);
                // WebView2 creates its child HWNDs asynchronously; keep
                // registering newly appeared children for native file drops.
                dropTimer = new System.Windows.Forms.Timer();
                dropTimer.Interval = 1500;
                dropTimer.Tick += delegate
                {
                    try { if (dropTarget != null) dropTarget.Register(Handle); } catch { }
                };
                dropTimer.Start();
                UpdateTray();
                if (cfg.Tray || startHidden)
                {
                    // Start hidden in tray for startup/hotkey-only mode.
                }
                if (cfg.Hotkey != 0) RegisterSavedHotkey();
                StartShowEventThread();
                InitWebView();
            };
            KeyDown += OnKeyDown;
        }

        bool SaveCfg()
        {
            try { cfg.Save(); return true; }
            catch (Exception ex)
            {
                AppLog.Write("app", "config save failed: " + ex.Message);
                Toast(L.T("保存配置失败：" + ex.Message, "Could not save settings: " + ex.Message));
                return false;
            }
        }

        // Wait for both the first rendered frame and every icon extraction to
        // finish before covering the desktop.
        void MaybeReveal()
        {
            if (!(firstRender && iconsReady)) return;
            webReady = true;
            if (startHidden && !revealed)
            {
                if (revealFallback != null) revealFallback.Stop();
                if (logo != null && !logo.IsDisposed)
                {
                    try { logo.Close(); } catch { }
                }
                return;
            }
            RevealLauncher();
        }

        void SetDisplayMode(bool fullscreen, bool save)
        {
            isFullscreen = fullscreen;
            TopMost = false;
            Rectangle s = Screen.FromHandle(Handle).WorkingArea;
            if (fullscreen)
            {
                ShowInTaskbar = true;
                Bounds = s;
                fullBounds = s;
            }
            else
            {
                ShowInTaskbar = true;
                int w = Math.Min(1280, s.Width - 120);
                int h = Math.Min(800, s.Height - 120);
                Bounds = new Rectangle(s.X + (s.Width - w) / 2, s.Y + (s.Height - h) / 2, w, h);
            }
            if (save)
            {
                cfg.Display = fullscreen ? "fullscreen" : "window";
                SaveCfg();
            }
            Send("{\"type\":\"display\",\"display\":" + Json(cfg.Display) +
                 ",\"fullscreen\":" + (fullscreen ? "true" : "false") + "}");
            try { Activate(); } catch { }
        }

        void RevealLauncher()
        {
            if (revealed)
            {
                if (!Visible) ShowLauncher();
                return;
            }
            revealed = true;
            if (revealFallback != null) revealFallback.Stop();
            if (logo != null && !logo.IsDisposed)
            {
                try { logo.BeginLaunch(); } catch { }
            }
            TopMost = false;
            ShowInTaskbar = true;
            Bounds = fullBounds;
            Show();
            try { ForceForeground(); } catch { }
            // Both windows are topmost now; re-assert the logo so the zoom
            // stays above the fullscreen page during the transition.
            if (logo != null && !logo.IsDisposed)
            {
                try { logo.BringAbove(); } catch { }
            }
            Send("{\"type\":\"reveal\"}");
            StartFocusWatch();
        }

        void ShowLauncher()
        {
            if (IsDisposed) return;
            if (!revealed)
            {
                RevealLauncher();
                return;
            }
            TopMost = false;
            ShowInTaskbar = true;
            if (!Visible) Show();
            if (WindowState == FormWindowState.Minimized) WindowState = FormWindowState.Normal;
            Bounds = fullBounds;
            ForceForeground();
            Send("{\"type\":\"shown\"}");
            if (!scanning) Rescan(true);
        }

        void HideToTray()
        {
            if (IsDisposed) return;
            Hide();
            ShowInTaskbar = false;
            if (trayIcon != null && !trayHintShown)
            {
                trayHintShown = true;
                try
                {
                    trayIcon.ShowBalloonTip(2500, L.AppName,
                        L.T("应用库仍在托盘运行，点击托盘图标或按快捷键可重新打开。",
                            "AppLibrary is still running in the tray. Click the tray icon or press the hotkey to reopen."),
                        ToolTipIcon.Info);
                }
                catch { }
            }
        }

        void ToggleLauncher()
        {
            if (Visible && GetForegroundWindow() == Handle && IsWindowVisible(Handle)) HideToTray();
            else ShowLauncher();
        }

        [DllImport("user32.dll")] static extern bool IsWindowVisible(IntPtr hWnd);

        void StartShowEventThread()
        {
            if (Program.ShowEvent == null) return;
            Thread th = new Thread(delegate()
            {
                while (!closing)
                {
                    try
                    {
                        if (Program.ShowEvent.WaitOne(500))
                        {
                            try { BeginInvoke((MethodInvoker)ShowLauncher); }
                            catch { return; }
                        }
                    }
                    catch { return; }
                }
            });
            th.IsBackground = true;
            th.Start();
        }

        void UpdateTray()
        {
            bool want = cfg.Tray || cfg.Autostart || startHidden;
            if (want && trayIcon == null)
            {
                try
                {
                    if (trayIconImage == null)
                    {
                        try { trayIconImage = Icon.ExtractAssociatedIcon(Application.ExecutablePath); } catch { }
                        if (trayIconImage == null) trayIconImage = SystemIcons.Application;
                    }
                    trayMenu = new ContextMenuStrip();
                    ToolStripMenuItem openItem = new ToolStripMenuItem(L.T("打开应用库", "Open AppLibrary"));
                    openItem.Click += delegate { ShowLauncher(); };
                    ToolStripMenuItem settingsItem = new ToolStripMenuItem(L.T("设置…", "Settings…"));
                    settingsItem.Click += delegate
                    {
                        ShowLauncher();
                        Send("{\"type\":\"opensettings\"}");
                    };
                    ToolStripMenuItem exitItem = new ToolStripMenuItem(L.T("退出", "Exit"));
                    exitItem.Click += delegate { ExitApp(); };
                    trayMenu.Items.Add(openItem);
                    trayMenu.Items.Add(settingsItem);
                    trayMenu.Items.Add(new ToolStripSeparator());
                    trayMenu.Items.Add(exitItem);
                    trayIcon = new NotifyIcon();
                    trayIcon.Icon = trayIconImage;
                    trayIcon.Text = L.AppName;
                    trayIcon.ContextMenuStrip = trayMenu;
                    trayIcon.DoubleClick += delegate { ShowLauncher(); };
                    trayIcon.Visible = true;
                }
                catch (Exception ex) { AppLog.Write("app", "tray failed: " + ex.Message); }
            }
            else if (!want && trayIcon != null)
            {
                try { trayIcon.Visible = false; trayIcon.Dispose(); } catch { }
                trayIcon = null;
                try { if (trayMenu != null) trayMenu.Dispose(); } catch { }
                trayMenu = null;
            }
        }

        void ExitApp()
        {
            exiting = true;
            closing = true;
            if (trayIcon != null)
            {
                try { trayIcon.Visible = false; } catch { }
            }
            try { Close(); } catch { }
        }

        protected override void WndProc(ref Message m)
        {
            if (m.Msg == 0x0312 && m.WParam.ToInt32() == HotkeyId)
            {
                try { ToggleLauncher(); } catch { }
                return;
            }
            base.WndProc(ref m);
        }

        [DllImport("user32.dll")] static extern IntPtr GetForegroundWindow();
        [DllImport("user32.dll")] static extern uint GetWindowThreadProcessId(IntPtr hWnd, IntPtr processId);
        [DllImport("kernel32.dll")] static extern uint GetCurrentThreadId();
        [DllImport("user32.dll")] static extern bool AttachThreadInput(uint idAttach, uint idAttachTo, bool attach);

        void ForceForeground()
        {
            try
            {
                IntPtr fg = GetForegroundWindow();
                if (fg == Handle) return;
                uint fgThread = GetWindowThreadProcessId(fg, IntPtr.Zero);
                uint myThread = GetCurrentThreadId();
                bool attached = false;
                if (fgThread != 0 && fgThread != myThread)
                    attached = AttachThreadInput(myThread, fgThread, true);
                try
                {
                    SetForegroundWindow(Handle);
                    BringToFront();
                    Activate();
                }
                finally
                {
                    if (attached) AttachThreadInput(myThread, fgThread, false);
                }
            }
            catch { }
        }

        void StartFocusWatch()
        {
            try { vdm = (IVirtualDesktopManager)new VirtualDesktopManagerClass(); }
            catch { vdm = null; }
            if (vdm == null) return;
            lastOnCurrent = true;
            vdmTimer = new System.Windows.Forms.Timer();
            vdmTimer.Interval = 500;
            vdmTimer.Tick += delegate
            {
                try
                {
                    int on;
                    if (vdm.IsWindowOnCurrentVirtualDesktop(Handle, out on) == 0)
                    {
                        bool now = on != 0;
                        if (!lastOnCurrent && now)
                        {
                            LogBoot("back on desktop, focusing");
                            ForceForeground();
                        }
                        lastOnCurrent = now;
                    }
                }
                catch { }
            };
            vdmTimer.Start();
        }

        [DllImport("user32.dll")]
        static extern bool SetWindowPos(IntPtr hWnd, IntPtr insertAfter, int x, int y, int cx, int cy, uint flags);
        [DllImport("user32.dll")]
        static extern bool SetForegroundWindow(IntPtr hWnd);
        [DllImport("user32.dll")]
        static extern bool RegisterHotKey(IntPtr hWnd, int id, uint mods, uint vk);
        [DllImport("user32.dll")]
        static extern bool ReleaseCapture();
        [DllImport("user32.dll")]
        static extern IntPtr SendMessage(IntPtr hWnd, int msg, IntPtr wParam, IntPtr lParam);
        [DllImport("user32.dll")]
        static extern bool UnregisterHotKey(IntPtr hWnd, int id);

        protected override CreateParams CreateParams
        {
            get
            {
                return base.CreateParams;
            }
        }

        protected override void OnFormClosing(FormClosingEventArgs e)
        {
            if (!exiting && !testMode && (cfg.Tray || cfg.Autostart) && e.CloseReason == CloseReason.UserClosing)
            {
                e.Cancel = true;
                HideToTray();
                return;
            }
            base.OnFormClosing(e);
        }

        protected override void OnFormClosed(FormClosedEventArgs e)
        {
            closing = true;
            exiting = true;
            try { if (hotkeyRegistered) UnregisterHotKey(Handle, HotkeyId); } catch { }
            hotkeyRegistered = false;
            try { if (dropTimer != null) dropTimer.Stop(); } catch { }
            try { if (dropTarget != null) dropTarget.UnregisterAll(); } catch { }
            if (trayIcon != null)
            {
                try { trayIcon.Visible = false; trayIcon.Dispose(); } catch { }
                trayIcon = null;
            }
            try { if (logo != null && !logo.IsDisposed) logo.Close(); } catch { }
            base.OnFormClosed(e);
        }

        async void InitWebView()
        {
            try
            {
                LogBoot("init start");
                string dataDir = Path.Combine(AppPaths.LocalDataDir, "WebView2");
                AppPaths.EnsureDir(dataDir);

                CoreWebView2Environment env =
                    await CoreWebView2Environment.CreateAsync(null, dataDir, null);
                LogBoot("environment ready");

                web = new WebView2();
                web.Dock = DockStyle.Fill;
                Controls.Add(web);
                revealFallback = new System.Windows.Forms.Timer();
                revealFallback.Interval = 8000;
                revealFallback.Tick += delegate
                {
                    revealFallback.Stop();
                    if (startHidden && !revealed)
                    {
                        if (logo != null && !logo.IsDisposed)
                        {
                            try { logo.Close(); } catch { }
                        }
                    }
                    else RevealLauncher();
                };
                revealFallback.Start();
                try { web.DefaultBackgroundColor = Color.FromArgb(13, 14, 18); } catch { }

                await web.EnsureCoreWebView2Async(env);
                LogBoot("webview ready");

                CoreWebView2Settings st = web.CoreWebView2.Settings;
                st.AreDefaultContextMenusEnabled = false;
                st.AreDevToolsEnabled = false;
                st.IsStatusBarEnabled = false;
                st.IsZoomControlEnabled = false;
                try { st.AreBrowserAcceleratorKeysEnabled = false; } catch { }
                try { st.IsSwipeNavigationEnabled = false; } catch { }
                // We implement OLE drop ourselves so external files can be
                // routed to folder tiles by the web UI.
                try
                {
                    PropertyInfo p = st.GetType().GetProperty("AllowExternalDrop");
                    if (p != null && p.CanWrite) p.SetValue(st, false, null);
                }
                catch { }

                web.CoreWebView2.WebMessageReceived += OnWebMessage;
                web.CoreWebView2.NavigationStarting += delegate { LogBoot("navigation starting"); };
                web.CoreWebView2.DOMContentLoaded += delegate { LogBoot("dom content loaded"); };
                web.CoreWebView2.NavigationCompleted += delegate(object s2, CoreWebView2NavigationCompletedEventArgs e2)
                {
                    LogBoot("navigation completed ok=" + e2.IsSuccess);
                    try { Application.OleRequired(); } catch { }
                    if (dropTarget != null) dropTarget.Register(Handle);
                };

                // file:// is ~2s faster than a virtual-host URL here: WebView2
                // spends ~2s resolving applib.local before serving the mapping.
                string webDir = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "web");
                string indexUrl = new Uri(Path.Combine(webDir, "index.html")).AbsoluteUri;
                web.CoreWebView2.Navigate(indexUrl);
                LogBoot("navigate called " + indexUrl);
            }
            catch (Exception ex)
            {
                AppLog.Write("app", "webview init failed: " + ex);
                MessageBox.Show(L.T("界面初始化失败：\n" + ex.Message, "UI initialization failed:\n" + ex.Message), L.AppName);
                exiting = true;
                Close();
            }
        }

        internal void OnExternalDrag(string phase, string[] paths, int x, int y)
        {
            if (phase == "leave")
            {
                Send("{\"type\":\"extdrag\",\"leave\":true}");
                return;
            }
            if (phase == "drop")
            {
                StringBuilder sb = new StringBuilder();
                sb.Append("{\"type\":\"extdrop\",\"x\":").Append(x).Append(",\"y\":").Append(y).Append(",\"paths\":[");
                if (paths != null)
                {
                    for (int i = 0; i < paths.Length; i++)
                    {
                        if (i > 0) sb.Append(',');
                        sb.Append(Json(paths[i]));
                    }
                }
                sb.Append("]}");
                Send(sb.ToString());
                return;
            }
            Send("{\"type\":\"extdrag\",\"x\":" + x + ",\"y\":" + y + "}");
        }

        void RequestClose()
        {
            if (!testMode && (cfg.Tray || cfg.Autostart))
            {
                HideToTray();
                return;
            }
            ExitApp();
        }

        static bool IsOn(string s)
        {
            return s == "1" || string.Equals(s, "true", StringComparison.OrdinalIgnoreCase) || s == "on";
        }

        string BackdropUri()
        {
            if (cfg.Backdrop != "desktop") return null;
            string p = AppPaths.BackdropPath;
            if (!File.Exists(p)) return null;
            try { return new Uri(p).AbsoluteUri; }
            catch { return null; }
        }

        string RootsJson()
        {
            StringBuilder sb = new StringBuilder();
            sb.Append('[');
            for (int i = 0; i < cfg.Roots.Count; i++)
            {
                ScanRoot r = cfg.Roots[i];
                if (i > 0) sb.Append(',');
                string name = r.Path.TrimEnd('\\');
                try { name = Path.GetFileName(name); } catch { }
                if (string.IsNullOrEmpty(name)) name = r.Path;
                bool exists = false;
                try { exists = Directory.Exists(r.Path); } catch { }
                sb.Append("{\"index\":").Append(i)
                  .Append(",\"path\":").Append(Json(r.Path))
                  .Append(",\"name\":").Append(Json(name))
                  .Append(",\"depth\":").Append(r.MaxDepth)
                  .Append(",\"mode\":").Append(Json(r.Mode.ToString().ToLowerInvariant()))
                  .Append(",\"enabled\":").Append(r.Enabled ? "true" : "false")
                  .Append(",\"exists\":").Append(exists ? "true" : "false")
                  .Append('}');
            }
            sb.Append(']');
            return sb.ToString();
        }

        string SettingsJson()
        {
            string backdrop = BackdropUri();
            StringBuilder sb = new StringBuilder();
            sb.Append("{\"type\":\"settings\"");
            sb.Append(",\"display\":").Append(Json(cfg.Display));
            sb.Append(",\"fullscreen\":").Append(isFullscreen ? "true" : "false");
            sb.Append(",\"hotkey\":").Append(cfg.Hotkey);
            sb.Append(",\"hotkeyText\":").Append(Json(HotkeyText(cfg.Hotkey)));
            sb.Append(",\"hotkeyError\":").Append(Json(hotkeyError));
            sb.Append(",\"vault\":").Append(Json(cfg.PrimaryVault));
            sb.Append(",\"lang\":").Append(Json(L.Lang));
            sb.Append(",\"language\":").Append(Json(cfg.Language));
            sb.Append(",\"version\":").Append(Json(Program.AppVersion));
            sb.Append(",\"portable\":").Append(AppPaths.Portable ? "true" : "false");
            sb.Append(",\"configPath\":").Append(Json(AppPaths.ConfigPath));
            sb.Append(",\"dataDir\":").Append(Json(AppPaths.LocalDataDir));
            sb.Append(",\"logsDir\":").Append(Json(AppPaths.LogsDir));
            sb.Append(",\"autostart\":").Append(cfg.Autostart ? "true" : "false");
            sb.Append(",\"tray\":").Append(cfg.Tray ? "true" : "false");
            sb.Append(",\"explorerMenu\":").Append(cfg.ExplorerMenu ? "true" : "false");
            sb.Append(",\"backdrop\":").Append(Json(cfg.Backdrop == "desktop" ? "desktop" : "solid"));
            sb.Append(",\"backdropUri\":").Append(backdrop == null ? "null" : Json(backdrop));
            sb.Append(",\"roots\":").Append(RootsJson());
            sb.Append('}');
            return sb.ToString();
        }

        void SendSettings()
        {
            Send(SettingsJson());
        }

        void SendBackdrop()
        {
            string uri = BackdropUri();
            Send("{\"type\":\"backdrop\",\"mode\":" + Json(cfg.Backdrop == "desktop" ? "desktop" : "solid") +
                 ",\"uri\":" + (uri == null ? "null" : Json(uri)) + "}");
        }

        void SendOp(UndoRecord rec, string text)
        {
            int token = 0;
            if (rec != null)
            {
                token = ++undoSeq;
                undos[token] = rec;
                // Keep the stack small; undo tokens are only valid for the latest actions.
                if (undos.Count > 30)
                {
                    List<int> keys = new List<int>(undos.Keys);
                    keys.Sort();
                    while (keys.Count > 30) { undos.Remove(keys[0]); keys.RemoveAt(0); }
                }
            }
            Send("{\"type\":\"op\",\"token\":" + token + ",\"text\":" + Json(text) + "}");
        }

        void OpenVaultFolder()
        {
            string root = VaultRoot();
            if (root == null) { Toast(L.T("没有配置快捷方式仓库", "No shortcut vault configured")); return; }
            try
            {
                if (!Directory.Exists(root)) Directory.CreateDirectory(root);
                Process.Start("explorer.exe", "\"" + root + "\"");
            }
            catch (Exception ex) { Toast(L.T("打开文件夹失败：" + ex.Message, "Could not open folder: " + ex.Message)); }
        }

        void ChangeVault()
        {
            using (FolderBrowserDialog d = new FolderBrowserDialog())
            {
                d.Description = L.T("选择新的快捷方式仓库文件夹", "Choose the new shortcut vault folder");
                d.ShowNewFolderButton = true;
                if (d.ShowDialog(this) != DialogResult.OK) return;
                string newPath = d.SelectedPath;
                if (string.IsNullOrEmpty(newPath)) return;
                string oldPath = cfg.PrimaryVault;
                try
                {
                    Directory.CreateDirectory(newPath);
                    if (!string.IsNullOrEmpty(oldPath) &&
                        string.Equals(Path.GetFullPath(oldPath).TrimEnd('\\'), Path.GetFullPath(newPath).TrimEnd('\\'), StringComparison.OrdinalIgnoreCase))
                        return;
                    if (!string.IsNullOrEmpty(oldPath) && Directory.Exists(oldPath))
                    {
                        DialogResult r = MessageBox.Show(this,
                            L.T("是否把原仓库里的文件移动到新位置？\n\n" + oldPath + "\n→ " + newPath,
                                "Move the files from the old vault to the new location?\n\n" + oldPath + "\n→ " + newPath),
                            L.AppName, MessageBoxButtons.YesNo, MessageBoxIcon.Question);
                        if (r == DialogResult.Yes)
                        {
                            foreach (string entry in Directory.GetFileSystemEntries(oldPath))
                            {
                                try
                                {
                                    string target = Path.Combine(newPath, Path.GetFileName(entry));
                                    if (Directory.Exists(entry))
                                    {
                                        if (!Directory.Exists(target)) Directory.Move(entry, target);
                                    }
                                    else if (File.Exists(entry))
                                    {
                                        if (!File.Exists(target)) File.Move(entry, target);
                                    }
                                }
                                catch (Exception ex) { AppLog.Write("app", "vault move skipped " + entry + ": " + ex.Message); }
                            }
                        }
                    }
                    bool updated = false;
                    foreach (ScanRoot r in cfg.Roots)
                    {
                        if (r.Mode == ScanMode.Vault) { r.Path = newPath; r.Enabled = true; updated = true; break; }
                    }
                    if (!updated) cfg.AddRoot(newPath, 2, ScanMode.Vault);
                    SaveCfg();
                    SendSettings();
                    Rescan();
                    Toast(L.T("仓库已切换到 " + newPath, "Vault changed to " + newPath));
                }
                catch (Exception ex) { Toast(L.T("更改仓库失败：" + ex.Message, "Could not change vault: " + ex.Message)); }
            }
        }

        void ToggleRoot(int idx)
        {
            if (idx < 0 || idx >= cfg.Roots.Count) return;
            if (cfg.Roots[idx].Mode == ScanMode.Vault && cfg.Roots[idx].Enabled)
            {
                Toast(L.T("仓库目录不能停用，请用「更改仓库位置」", "The vault root cannot be disabled; use \"Change vault location\" instead"));
                SendSettings();
                return;
            }
            cfg.Roots[idx].Enabled = !cfg.Roots[idx].Enabled;
            SaveCfg();
            SendSettings();
            Rescan(true);
        }

        void RemoveRoot(int idx)
        {
            if (idx < 0 || idx >= cfg.Roots.Count) return;
            if (cfg.Roots[idx].Mode == ScanMode.Vault)
            {
                Toast(L.T("仓库目录不能移除，请用「更改仓库位置」", "The vault root cannot be removed; use \"Change vault location\" instead"));
                return;
            }
            cfg.Roots.RemoveAt(idx);
            SaveCfg();
            SendSettings();
            Rescan(true);
        }

        void SetLanguage(string choice)
        {
            if (choice != "auto" && choice != "zh" && choice != "en") return;
            cfg.Language = choice;
            L.Lang = cfg.ResolveLanguage();
            SaveCfg();
            // Reload the page so static labels and the DOM are rebuilt in the
            // newly selected language cleanly.
            try { if (web != null && web.CoreWebView2 != null) web.CoreWebView2.Reload(); } catch { }
        }

        void SetBackdrop(string mode)
        {
            if (mode == "desktop")
            {
                try { Program.CaptureBackdrop(); } catch (Exception ex) { AppLog.Write("app", "backdrop capture failed: " + ex.Message); }
                if (!File.Exists(AppPaths.BackdropPath))
                {
                    cfg.Backdrop = "solid";
                    Toast(L.T("截取桌面快照失败，继续使用纯色背景", "Could not capture the desktop snapshot; using the solid background"));
                }
                else cfg.Backdrop = "desktop";
            }
            else
            {
                cfg.Backdrop = "solid";
                try { if (File.Exists(AppPaths.BackdropPath)) File.Delete(AppPaths.BackdropPath); } catch { }
            }
            SaveCfg();
            SendBackdrop();
            SendSettings();
        }

        void SetAlias(string entryPath, string alias)
        {
            if (entryPath != null) entryPath = entryPath.Trim();
            if (string.IsNullOrEmpty(entryPath)) return;
            alias = (alias ?? "").Replace("\r", " ").Replace("\n", " ").Trim();
            if (alias.Length > 80) alias = alias.Substring(0, 80);
            if (alias.Length == 0) cfg.Aliases.Remove(entryPath);
            else cfg.Aliases[entryPath] = alias;
            SaveCfg();
            Rescan(true);
            Toast(alias.Length == 0 ? L.T("已清除别名", "Alias cleared") : L.T("已设置别名：「" + alias + "」", "Alias set to \"" + alias + "\""));
        }

        void OpenLogs()
        {
            try
            {
                AppPaths.EnsureDir(AppPaths.LogsDir);
                Process.Start("explorer.exe", "\"" + AppPaths.LogsDir + "\"");
            }
            catch (Exception ex) { Toast(L.T("打开日志目录失败：" + ex.Message, "Could not open logs: " + ex.Message)); }
        }

        void ImportStartMenu()
        {
            cfg.AddStartMenuRoots();
            SaveCfg();
            SendSettings();
            Rescan();
            Toast(L.T("已添加开始菜单扫描，正在导入…", "Start Menu added; importing…"));
        }

        void OnWebMessage(object sender, CoreWebView2WebMessageReceivedEventArgs e)
        {
            string msg;
            try { msg = e.TryGetWebMessageAsString(); }
            catch { return; }
            if (msg == null) return;

            string[] parts = msg.Split(new char[] { '\n' }, 3);
            string cmd = parts[0];
            string path = parts.Length > 1 ? parts[1] : "";
            string extra = parts.Length > 2 ? parts[2] : "";

            switch (cmd)
            {
                case "first-render":
                    LogBoot("first render");
                    firstRender = true;
                    MaybeReveal();
                    break;
                case "ready":
                    LogBoot("ui ready");
                    SendSettings();
                    SendBackdrop();
                    Send(LayoutJson());
                    if (!string.IsNullOrEmpty(hotkeyError))
                    {
                        string he = hotkeyError;
                        hotkeyError = null;
                        Toast(he);
                    }
                    if (TryLoadAndSendCache())
                    {
                        cacheSent = true;
                        LogBoot("cache sent");
                        Rescan(true);
                    }
                    else
                    {
                        Rescan();
                    }
                    break;
                case "rescan":
                    Rescan();
                    break;
                case "launch":
                    Launch(path, extra);
                    break;
                case "reveal":
                    Reveal(path);
                    break;
                case "hide":
                    Hide(path);
                    break;
                case "addfiles":
                    AddFiles();
                    break;
                case "addfolder":
                    AddFolder();
                    break;
                case "move":
                    MoveEntry(path, extra);
                    break;
                case "mkdir":
                    MakeFolder(path);
                    break;
                case "renamefolder":
                    RenameFolder(path, extra);
                    break;
                case "rmfolder":
                    RemoveFolder(path);
                    break;
                case "revealfolder":
                    RevealFolder(path);
                    break;
                case "toggledisplay":
                    SetDisplayMode(!isFullscreen, true);
                    break;
                case "drag":
                    if (!isFullscreen)
                    {
                        try
                        {
                            ReleaseCapture();
                            SendMessage(Handle, 0xA1, (IntPtr)0x2, IntPtr.Zero); // WM_NCLBUTTONDOWN / HTCAPTION
                        }
                        catch { }
                    }
                    break;
                case "setdisplay":
                    if (path == "fullscreen" || path == "window")
                    {
                        cfg.Display = path;
                        SaveCfg();
                    }
                    break;
                case "restart":
                    try
                    {
                        Program.ReleaseInstance();
                        Process.Start(Application.ExecutablePath);
                    }
                    catch { }
                    exiting = true;
                    Close();
                    break;
                case "hiddenlist":
                    Send(HiddenJson());
                    break;
                case "sethotkey":
                    {
                        string[] hp = path.Split('|');
                        int mods, vk;
                        if (hp.Length != 2 || !int.TryParse(hp[0], out mods) || !int.TryParse(hp[1], out vk))
                        {
                            Send("{\"type\":\"hotkey\",\"ok\":false,\"error\":" + Json(L.T("组合键无效", "Invalid key combination")) + "}");
                            break;
                        }
                        bool clearHotkey = (mods == 0 && vk == 0);
                        if (!clearHotkey && (mods < 1 || mods > 7 || vk <= 0 || vk > 255))
                        {
                            Send("{\"type\":\"hotkey\",\"ok\":false,\"error\":" + Json(L.T("组合键无效", "Invalid key combination")) + "}");
                            break;
                        }
                        if (!clearHotkey && mods == 6 && vk == 0x2E)
                        {
                            Send("{\"type\":\"hotkey\",\"ok\":false,\"error\":" + Json(L.T("Ctrl+Alt+Del 是系统保留组合", "Ctrl+Alt+Del is reserved by Windows")) + "}");
                            break;
                        }
                        string err;
                        if (ApplyHotkey(mods, vk, out err))
                        {
                            Send("{\"type\":\"hotkey\",\"ok\":true,\"text\":" + Json(HotkeyText(cfg.Hotkey)) + "}");
                            SendSettings();
                            if (cfg.Hotkey != 0)
                                Toast(L.T("全局快捷键已启用：" + HotkeyText(cfg.Hotkey) + "（应用会驻留托盘）",
                                          "Global hotkey enabled: " + HotkeyText(cfg.Hotkey) + " (app stays in tray)"));
                        }
                        else
                            Send("{\"type\":\"hotkey\",\"ok\":false,\"error\":" + Json(err) + "}");
                    }
                    break;
                case "unhide":
                    cfg.Hidden.Remove(path);
                    SaveCfg();
                    Rescan(true);
                    break;
                case "unhideall":
                    cfg.Hidden.Clear();
                    SaveCfg();
                    Rescan(true);
                    break;
                case "applygroups":
                    ApplyGroups(extra);
                    break;
                case "order":
                    {
                        List<string> tokens = new List<string>();
                        if (!string.IsNullOrEmpty(extra))
                        {
                            string[] tk = extra.Split('\t');
                            foreach (string tok in tk)
                                if (!string.IsNullOrEmpty(tok)) tokens.Add(tok);
                        }
                        layout[path] = tokens;
                        SaveLayout();
                    }
                    break;
                case "settray":
                    cfg.Tray = IsOn(path);
                    if (!cfg.Tray && cfg.Autostart)
                    {
                        cfg.Autostart = false;
                        if (!testMode) StartupHelper.SetAutostart(false);
                    }
                    SaveCfg();
                    UpdateTray();
                    SendSettings();
                    break;
                case "setautostart":
                    {
                        bool on = IsOn(path);
                        if (!on && cfg.Autostart)
                        {
                            cfg.Autostart = false;
                            if (!testMode && !StartupHelper.SetAutostart(false)) Toast(L.T("无法修改开机启动设置", "Could not update startup setting"));
                        }
                        else if (on)
                        {
                            cfg.Autostart = true;
                            cfg.Tray = true;
                            if (!testMode && !StartupHelper.SetAutostart(true)) Toast(L.T("无法修改开机启动设置", "Could not update startup setting"));
                        }
                        SaveCfg();
                        UpdateTray();
                        SendSettings();
                    }
                    break;
                case "setexplorer":
                    {
                        bool on = IsOn(path);
                        cfg.ExplorerMenu = on;
                        if (!testMode && !ShellIntegration.SetEnabled(on))
                            Toast(L.T("无法修改资源管理器右键菜单", "Could not update the Explorer context menu"));
                        SaveCfg();
                        SendSettings();
                    }
                    break;
                case "setbackdrop":
                    SetBackdrop(path);
                    break;
                case "setlanguage":
                    SetLanguage(path);
                    break;
                case "setalias":
                    SetAlias(path, extra);
                    break;
                case "openvault":
                    OpenVaultFolder();
                    break;
                case "changevault":
                    ChangeVault();
                    break;
                case "openlogs":
                    OpenLogs();
                    break;
                case "roots":
                    SendSettings();
                    break;
                case "toggleroot":
                    {
                        int idx;
                        if (int.TryParse(path, out idx)) ToggleRoot(idx);
                    }
                    break;
                case "removeroot":
                    {
                        int idx;
                        if (int.TryParse(path, out idx)) RemoveRoot(idx);
                    }
                    break;
                case "importstart":
                    ImportStartMenu();
                    break;
                case "importexternal":
                    ImportExternalPaths(extra, path);
                    break;
                case "undo":
                    {
                        int token;
                        if (int.TryParse(path, out token)) Undo(token);
                    }
                    break;
                case "close":
                    RequestClose();
                    break;
            }
        }

        void OnKeyDown(object sender, KeyEventArgs e)
        {
            if (e.KeyCode == Keys.Escape) RequestClose();
        }

        void Send(string json)
        {
            if (web == null || web.CoreWebView2 == null) return;
            try { web.CoreWebView2.PostWebMessageAsString(json); }
            catch { }
        }

        static string B64(string s)
        {
            return Convert.ToBase64String(Encoding.UTF8.GetBytes(s == null ? "" : s));
        }

        static string Unb64(string s)
        {
            return Encoding.UTF8.GetString(Convert.FromBase64String(s));
        }

        static string Signature(List<Entry> list)
        {
            List<string> keys = new List<string>();
            foreach (Entry e in list)
                keys.Add(e.Path.ToLowerInvariant() + "|" + e.Name + "|" + e.KindName + "|" + e.Source + "|" + e.Group + "|" + e.Alias);
            keys.Sort(StringComparer.Ordinal);
            uint h = 2166136261;
            foreach (string k in keys)
                foreach (char c in k) { h ^= c; h *= 16777619; }
            return h.ToString("x8") + "-" + list.Count;
        }

        static bool HasMissingIcons(List<Entry> list)
        {
            foreach (Entry e in list) if (e.Icon == null) return true;
            return false;
        }

        void LoadLayout()
        {
            try
            {
                if (string.IsNullOrEmpty(layoutPath) || !File.Exists(layoutPath)) return;
                string[] lines = File.ReadAllLines(layoutPath, Encoding.UTF8);
                if (lines.Length == 0 || lines[0] != "v1") return;
                for (int i = 1; i < lines.Length; i++)
                {
                    string[] p = lines[i].Split('\t');
                    if (p.Length < 1) continue;
                    string ctx = Unb64(p[0]);
                    List<string> list = new List<string>();
                    for (int j = 1; j < p.Length; j++)
                        if (p[j].Length > 0) list.Add(Unb64(p[j]));
                    layout[ctx] = list;
                }
            }
            catch { }
        }

        void SaveLayout()
        {
            try
            {
                if (string.IsNullOrEmpty(layoutPath)) return;
                StringBuilder sb = new StringBuilder();
                sb.AppendLine("v1");
                foreach (KeyValuePair<string, List<string>> kv in layout)
                {
                    sb.Append(B64(kv.Key));
                    foreach (string tok in kv.Value) sb.Append('\t').Append(B64(tok));
                    sb.AppendLine();
                }
                string tmp = layoutPath + ".tmp";
                File.WriteAllText(tmp, sb.ToString(), new UTF8Encoding(false));
                if (File.Exists(layoutPath)) File.Delete(layoutPath);
                File.Move(tmp, layoutPath);
            }
            catch { }
        }

        string LayoutJson()
        {
            StringBuilder sb = new StringBuilder();
            sb.Append("{\"type\":\"order\",\"map\":{");
            bool first = true;
            foreach (KeyValuePair<string, List<string>> kv in layout)
            {
                if (!first) sb.Append(',');
                first = false;
                sb.Append(Json(kv.Key)).Append(":[");
                for (int i = 0; i < kv.Value.Count; i++)
                {
                    if (i > 0) sb.Append(',');
                    sb.Append(Json(kv.Value[i]));
                }
                sb.Append(']');
            }
            sb.Append("}}");
            return sb.ToString();
        }

        bool TryLoadAndSendCache()
        {
            try
            {
                if (string.IsNullOrEmpty(cachePath) || !File.Exists(cachePath)) return false;
                string[] lines = File.ReadAllLines(cachePath, Encoding.UTF8);
                if (lines.Length < 2 || lines[0] != "v6") return false;
                List<Entry> list = new List<Entry>();
                List<string> folders = new List<string>();
                string sig = null;
                for (int i = 1; i < lines.Length; i++)
                {
                    string[] p = lines[i].Split('\t');
                    if (p.Length < 2) continue;
                    if (p[0] == "sig") sig = p[1];
                    else if (p[0] == "folder") folders.Add(Unb64(p[1]));
                    else if (p[0] == "entry" && p.Length >= 9)
                    {
                        Entry e = new Entry();
                        e.Id = int.Parse(p[1]);
                        e.Name = Unb64(p[2]);
                        e.Path = Unb64(p[3]);
                        e.Kind = p[4] == "web" ? EntryKind.Web : p[4] == "script" ? EntryKind.Script : EntryKind.Program;
                        e.Source = p[5];
                        e.Group = Unb64(p[6]);
                        e.Alias = Unb64(p[7]);
                        if (p[8] != "-")
                        {
                            e.Icon = "data:image/png;base64," + p[8];
                            iconByPath[e.Path] = e.Icon;
                        }
                        list.Add(e);
                    }
                }
                if (sig == null || list.Count == 0) return false;
                lastSignature = sig;
                Send(EntriesJson(list, folders, true, true));
                iconsReady = !HasMissingIcons(list);
                MaybeReveal();
                return true;
            }
            catch { return false; }
        }

        void SaveCache(List<Entry> list, List<string> folders, string sig)
        {
            try
            {
                if (string.IsNullOrEmpty(cachePath)) return;
                StringBuilder sb = new StringBuilder();
                sb.AppendLine("v6");
                sb.AppendLine("sig\t" + sig);
                foreach (string f in folders) sb.AppendLine("folder\t" + B64(f));
                foreach (Entry e in list)
                {
                    string icon = "-";
                    if (e.Icon != null && e.Icon.StartsWith("data:image/png;base64,", StringComparison.Ordinal))
                        icon = e.Icon.Substring("data:image/png;base64,".Length);
                    sb.Append("entry\t").Append(e.Id).Append('\t')
                      .Append(B64(e.Name)).Append('\t')
                      .Append(B64(e.Path)).Append('\t')
                      .Append(e.KindName).Append('\t')
                      .Append(e.Source).Append('\t')
                      .Append(B64(e.Group)).Append('\t')
                      .Append(B64(e.Alias ?? "")).Append('\t')
                      .Append(icon).AppendLine();
                }
                string tmp = cachePath + ".tmp";
                File.WriteAllText(tmp, sb.ToString(), new UTF8Encoding(false));
                if (File.Exists(cachePath)) File.Delete(cachePath);
                File.Move(tmp, cachePath);
            }
            catch { }
        }

        static string Json(string s)
        {
            if (s == null) return "null";
            StringBuilder sb = new StringBuilder(s.Length + 8);
            sb.Append('"');
            foreach (char c in s)
            {
                switch (c)
                {
                    case '"': sb.Append("\\\""); break;
                    case '\\': sb.Append("\\\\"); break;
                    case '\n': sb.Append("\\n"); break;
                    case '\r': sb.Append("\\r"); break;
                    case '\t': sb.Append("\\t"); break;
                    default:
                        if (c < ' ')
                            sb.Append("\\u").Append(((int)c).ToString("x4"));
                        else
                            sb.Append(c);
                        break;
                }
            }
            sb.Append('"');
            return sb.ToString();
        }

        static string EntriesJson(List<Entry> list, List<string> folders, bool quiet, bool includeIcons)
        {
            StringBuilder sb = new StringBuilder();
            sb.Append("{\"type\":\"entries\",\"quiet\":").Append(quiet ? "true" : "false");
            sb.Append(",\"cached\":").Append(includeIcons ? "true" : "false");
            sb.Append(",\"folders\":[");
            for (int i = 0; i < folders.Count; i++)
            {
                if (i > 0) sb.Append(',');
                sb.Append(Json(folders[i]));
            }
            sb.Append("],\"entries\":[");
            for (int i = 0; i < list.Count; i++)
            {
                Entry e = list[i];
                if (i > 0) sb.Append(',');
                sb.Append("{\"id\":").Append(e.Id);
                sb.Append(",\"name\":").Append(Json(e.Name));
                sb.Append(",\"path\":").Append(Json(e.Path));
                sb.Append(",\"kind\":\"").Append(e.KindName).Append('"');
                sb.Append(",\"source\":").Append(Json(e.Source));
                sb.Append(",\"group\":").Append(Json(e.Group));
                sb.Append(",\"args\":").Append(Json(e.Args));
                sb.Append(",\"alias\":").Append(Json(e.Alias ?? ""));
                if (includeIcons && e.Icon != null)
                    sb.Append(",\"icon\":").Append(Json(e.Icon));
                sb.Append('}');
            }
            sb.Append("]}");
            return sb.ToString();
        }

        void Rescan(bool quiet = false)
        {
            if (scanning) return;
            if (web == null || web.CoreWebView2 == null) return;
            scanning = true;
            int gen = ++scanGen;
            Send("{\"type\":\"scan\",\"busy\":true,\"quiet\":" + (quiet ? "true" : "false") + "}");

            List<ScanRoot> roots = new List<ScanRoot>(cfg.Roots);
            List<string> files = new List<string>(cfg.Files);
            HashSet<string> hidden = new HashSet<string>(cfg.Hidden, StringComparer.OrdinalIgnoreCase);
            Dictionary<string, string> aliases = new Dictionary<string, string>(cfg.Aliases, StringComparer.OrdinalIgnoreCase);
            string self = Application.ExecutablePath;
            string vaultPath = cfg.PrimaryVault;
            List<string> warnings = new List<string>();
            foreach (ScanRoot r in roots)
            {
                if (!r.Enabled) continue;
                try
                {
                    if (!Directory.Exists(r.Path) && r.Mode != ScanMode.Vault)
                        warnings.Add(L.T("目录不存在：" + r.Path, "Folder not found: " + r.Path));
                }
                catch { }
            }

            Thread th = new Thread(delegate()
            {
                List<Entry> list = new List<Entry>();
                Stopwatch sw = Stopwatch.StartNew();
                string scanError = null;
                try
                {
                    list = Scanner.Scan(roots, hidden, files, self, aliases);
                }
                catch (Exception ex)
                {
                    scanError = ex.Message;
                    AppLog.Write("scan", DateTime.Now.ToString("s") + " SCAN ERROR " + ex);
                }
                sw.Stop();
                // Reuse cached icons for paths that survived the rescan.
                foreach (Entry e in list)
                {
                    string cachedIcon;
                    if (iconByPath.TryGetValue(e.Path, out cachedIcon)) e.Icon = cachedIcon;
                }
                AppLog.Write("scan", DateTime.Now.ToString("HH:mm:ss") + " scan " + list.Count + " entries in " + sw.ElapsedMilliseconds + " ms");

                List<string> folders = Scanner.ListVaultFolders(vaultPath);
                string sig = Signature(list);
                bool changed = !string.Equals(sig, lastSignature, StringComparison.Ordinal);
                bool sendEntries = !quiet || !cacheSent || changed;
                string entriesJson = sendEntries ? EntriesJson(list, folders, quiet, false) : null;
                bool needSave = changed || HasMissingIcons(list);
                StringBuilder result = new StringBuilder();
                result.Append("{\"type\":\"scan\",\"busy\":false,\"count\":").Append(list.Count)
                      .Append(",\"ms\":").Append(sw.ElapsedMilliseconds)
                      .Append(",\"error\":").Append(scanError == null ? "null" : Json(scanError))
                      .Append(",\"warnings\":[");
                for (int i = 0; i < warnings.Count; i++)
                {
                    if (i > 0) result.Append(',');
                    result.Append(Json(warnings[i]));
                }
                result.Append("]}");
                string resultJson = result.ToString();
                try
                {
                    BeginInvoke((MethodInvoker)delegate
                    {
                        if (entriesJson != null) Send(entriesJson);
                        Send(resultJson);
                        scanning = false;
                        StartIcons(list, gen, folders, sig, needSave);
                    });
                }
                catch { scanning = false; }
            });
            th.IsBackground = true;
            th.Start();
        }

        void StartIcons(List<Entry> list, int gen, List<string> folders, string sig, bool needSave)
        {
            List<Entry> copy = new List<Entry>(list);
            Thread th = new Thread(delegate()
            {
                int i = 0;
                while (i < copy.Count)
                {
                    if (gen != scanGen) return;
                    StringBuilder sb = new StringBuilder();
                    sb.Append("{\"type\":\"icons\",\"items\":[");
                    int n = 0;
                    while (i < copy.Count && n < 24)
                    {
                        Entry e = copy[i];
                        if (e.Icon == null)
                        {
                            string icon = null;
                            try { icon = IconExtractor.Get(e.Path, 96); }
                            catch { }
                            e.Icon = icon;
                            if (icon != null)
                            {
                                iconByPath[e.Path] = icon;
                                if (n > 0) sb.Append(',');
                                sb.Append("{\"id\":").Append(e.Id).Append(",\"icon\":").Append(Json(icon)).Append('}');
                                n++;
                            }
                        }
                        i++;
                    }
                    sb.Append("]}");
                    if (n > 0)
                    {
                        string payload = sb.ToString();
                        try { BeginInvoke((MethodInvoker)delegate { Send(payload); }); }
                        catch { return; }
                    }
                }
                if (gen == scanGen)
                {
                    if (needSave)
                    {
                        SaveCache(copy, folders, sig);
                        lastSignature = sig;
                    }
                    try
                    {
                        BeginInvoke((MethodInvoker)delegate
                        {
                            iconsReady = true;
                            MaybeReveal();
                        });
                    }
                    catch { }
                }
            });
            th.IsBackground = true;
            th.Start();
        }

        void Launch(string path, string args)
        {
            try
            {
                string dir = Path.GetDirectoryName(path);
                string ext = Path.GetExtension(path).ToLowerInvariant();
                ProcessStartInfo psi;
                if (ext == ".ps1")
                {
                    string a = "-NoProfile -ExecutionPolicy Bypass -File \"" + path + "\"";
                    if (!string.IsNullOrEmpty(args)) a += " " + args;
                    psi = new ProcessStartInfo("powershell.exe", a);
                }
                else if (ext == ".bat" || ext == ".cmd")
                {
                    string a = "/c \"\"" + path + "\"";
                    if (!string.IsNullOrEmpty(args)) a += " " + args;
                    a += "\"";
                    psi = new ProcessStartInfo("cmd.exe", a);
                }
                else
                {
                    psi = new ProcessStartInfo(path, args ?? "");
                }
                psi.UseShellExecute = true;
                // .lnk carries its own "start in"; overriding it from the vault
                // folder would break portable apps that read relative paths.
                bool isLink = ext == ".lnk" || ext == ".url";
                if (!isLink && !string.IsNullOrEmpty(dir)) psi.WorkingDirectory = dir;
                Process.Start(psi);
                if (!testMode && (cfg.Tray || cfg.Autostart)) HideToTray();
                else
                {
                    exiting = true;
                    Close();
                }
            }
            catch (Exception ex)
            {
                Send("{\"type\":\"toast\",\"text\":" + Json(L.T("启动失败：" + ex.Message, "Launch failed: " + ex.Message)) + "}");
                MessageBox.Show(this, L.T("启动失败：\n" + path + "\n\n" + ex.Message,
                                          "Could not launch:\n" + path + "\n\n" + ex.Message), L.AppName);
            }
        }

        string DesktopShortcut()
        {
            string dir = Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory);
            string preferred = Path.Combine(dir, L.AppName + ".lnk");
            string legacy = Path.Combine(dir, "应用库.lnk");
            string lnk;
            if (File.Exists(preferred)) lnk = preferred;
            else if (File.Exists(legacy)) lnk = legacy;
            else lnk = preferred;
            if (!File.Exists(lnk))
            {
                try
                {
                    Type t = Type.GetTypeFromProgID("WScript.Shell");
                    object sh = Activator.CreateInstance(t);
                    object l = t.InvokeMember("CreateShortcut", BindingFlags.InvokeMethod, null, sh, new object[] { lnk });
                    t.InvokeMember("TargetPath", BindingFlags.SetProperty, null, l, new object[] { Application.ExecutablePath });
                    t.InvokeMember("WorkingDirectory", BindingFlags.SetProperty, null, l, new object[] { AppDomain.CurrentDomain.BaseDirectory });
                    t.InvokeMember("IconLocation", BindingFlags.SetProperty, null, l, new object[] { Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "app.ico") });
                    t.InvokeMember("Save", BindingFlags.InvokeMethod, null, l, null);
                }
                catch { }
            }
            return lnk;
        }

        static int GetShortcutHotkey(string lnk)
        {
            try
            {
                dynamic sh = Activator.CreateInstance(Type.GetTypeFromProgID("Shell.Application"));
                dynamic folder = sh.Namespace(Path.GetDirectoryName(lnk));
                dynamic item = folder.ParseName(Path.GetFileName(lnk));
                dynamic link = item.GetLink;
                return (int)link.Hotkey;
            }
            catch { return 0; }
        }

        static bool SetShortcutHotkey(string lnk, int hotkey)
        {
            try
            {
                dynamic sh = Activator.CreateInstance(Type.GetTypeFromProgID("Shell.Application"));
                dynamic folder = sh.Namespace(Path.GetDirectoryName(lnk));
                dynamic item = folder.ParseName(Path.GetFileName(lnk));
                dynamic link = item.GetLink;
                link.Hotkey = hotkey;
                link.Save();
                return true;
            }
            catch { return false; }
        }

        static string KeyName(int vk)
        {
            if (vk >= 65 && vk <= 90) return ((char)vk).ToString();
            if (vk >= 48 && vk <= 57) return ((char)vk).ToString();
            if (vk >= 112 && vk <= 123) return "F" + (vk - 111);
            switch (vk)
            {
                case 32: return "Space";
                case 13: return "Enter";
                case 9: return "Tab";
                case 8: return "Backspace";
                case 46: return "Delete";
                case 45: return "Insert";
                case 36: return "Home";
                case 35: return "End";
                case 33: return "PageUp";
                case 34: return "PageDown";
                case 37: return "Left";
                case 38: return "Up";
                case 39: return "Right";
                case 40: return "Down";
                case 192: return "`";
                case 189: return "-";
                case 187: return "=";
                case 219: return "[";
                case 221: return "]";
                case 220: return "\\";
                case 186: return ";";
                case 222: return "'";
                case 188: return ",";
                case 190: return ".";
                case 191: return "/";
            }
            return "VK" + vk;
        }

        static string HotkeyText(int word)
        {
            if (word == 0) return L.T("未设置", "Not set");
            int mods = (word >> 8) & 0xFF;
            int vk = word & 0xFF;
            string text = "";
            if ((mods & 2) != 0) text += "Ctrl+";
            if ((mods & 4) != 0) text += "Alt+";
            if ((mods & 1) != 0) text += "Shift+";
            return text + KeyName(vk);
        }

        bool RegisterHotkeyWord(int word)
        {
            int mods = (word >> 8) & 0xFF;
            int vk = word & 0xFF;
            uint rmods = 0;
            if ((mods & 1) != 0) rmods |= 4; // MOD_SHIFT
            if ((mods & 2) != 0) rmods |= 2; // MOD_CONTROL
            if ((mods & 4) != 0) rmods |= 1; // MOD_ALT
            try { return RegisterHotKey(Handle, HotkeyId, rmods, (uint)vk); }
            catch { return false; }
        }

        void UnregisterHotkey()
        {
            if (!hotkeyRegistered) return;
            try { UnregisterHotKey(Handle, HotkeyId); } catch { }
            hotkeyRegistered = false;
        }

        void RegisterSavedHotkey()
        {
            if (cfg.Hotkey == 0) return;
            if (RegisterHotkeyWord(cfg.Hotkey))
            {
                hotkeyRegistered = true;
                AppLog.Write("app", "global hotkey registered: " + HotkeyText(cfg.Hotkey));
            }
            else
            {
                hotkeyError = L.T("启动时注册全局快捷键失败（可能被其他程序占用）：" + HotkeyText(cfg.Hotkey),
                                  "Could not register the global hotkey at startup (it may be in use): " + HotkeyText(cfg.Hotkey));
                AppLog.Write("app", "global hotkey failed: " + HotkeyText(cfg.Hotkey));
            }
        }

        bool ApplyHotkey(int mods, int vk, out string error)
        {
            error = null;
            int oldWord = cfg.Hotkey;
            bool wasRegistered = hotkeyRegistered;
            UnregisterHotkey();
            int word = (mods == 0 && vk == 0) ? 0 : ((mods << 8) | vk);
            if (word != 0)
            {
                if (!RegisterHotkeyWord(word))
                {
                    if (wasRegistered && oldWord != 0)
                    {
                        if (RegisterHotkeyWord(oldWord)) hotkeyRegistered = true;
                    }
                    error = L.T("这个组合已被其他软件占用，请换一个", "This combination is already used by another app; try another");
                    return false;
                }
                hotkeyRegistered = true;
                cfg.Hotkey = word;
                cfg.Tray = true;
                UpdateTray();
            }
            else
            {
                cfg.Hotkey = 0;
            }
            hotkeyError = null;
            SaveCfg();
            return true;
        }

        void Reveal(string path)
        {
            string target = path;
            string ext = Path.GetExtension(path).ToLowerInvariant();
            try
            {
                if (ext == ".lnk")
                {
                    string tp = null, args = null;
                    try
                    {
                        Type t = Type.GetTypeFromProgID("WScript.Shell");
                        if (t != null)
                        {
                            object sh = Activator.CreateInstance(t);
                            object lnk = t.InvokeMember("CreateShortcut", BindingFlags.InvokeMethod, null, sh, new object[] { path });
                            tp = (string)t.InvokeMember("TargetPath", BindingFlags.GetProperty, null, lnk, null);
                            args = (string)t.InvokeMember("Arguments", BindingFlags.GetProperty, null, lnk, null);
                        }
                    }
                    catch { }
                    int app = SteamAppId(args);
                    if (app > 0)
                    {
                        string gameDir = SteamGameDir(app);
                        if (gameDir != null)
                        {
                            Process.Start("explorer.exe", "\"" + gameDir + "\"");
                            return;
                        }
                    }
                    if (!string.IsNullOrEmpty(tp) && (File.Exists(tp) || Directory.Exists(tp)))
                        target = tp;
                }
                else if (ext == ".url")
                {
                    int app = SteamAppId(SteamUrl(path));
                    if (app > 0)
                    {
                        string gameDir = SteamGameDir(app);
                        if (gameDir != null)
                        {
                            Process.Start("explorer.exe", "\"" + gameDir + "\"");
                            return;
                        }
                    }
                }
            }
            catch { }

            try
            {
                if (File.Exists(target))
                    Process.Start("explorer.exe", "/select,\"" + target + "\"");
                else if (Directory.Exists(target))
                    Process.Start("explorer.exe", "\"" + target + "\"");
                else
                    Process.Start("explorer.exe", "/select,\"" + path + "\"");
            }
            catch { }
        }

        static string SteamUrl(string path)
        {
            try
            {
                foreach (string line in File.ReadAllLines(path))
                {
                    string t = line.Trim();
                    if (t.StartsWith("URL=", StringComparison.OrdinalIgnoreCase)) return t.Substring(4);
                }
            }
            catch { }
            return null;
        }

        static int SteamAppId(string text)
        {
            if (string.IsNullOrEmpty(text)) return 0;
            int i = text.IndexOf("steam://rungameid/", StringComparison.OrdinalIgnoreCase);
            if (i >= 0) i += "steam://rungameid/".Length;
            else
            {
                i = text.IndexOf("-applaunch", StringComparison.OrdinalIgnoreCase);
                if (i < 0) return 0;
                i += "-applaunch".Length;
            }
            while (i < text.Length && text[i] == ' ') i++;
            int start = i;
            while (i < text.Length && char.IsDigit(text[i])) i++;
            int id;
            return int.TryParse(text.Substring(start, i - start), out id) ? id : 0;
        }

        static string SteamGameDir(int appId)
        {
            try
            {
                object v = Microsoft.Win32.Registry.GetValue(
                    @"HKEY_CURRENT_USER\Software\Valve\Steam", "SteamPath", null);
                string root = v as string;
                if (string.IsNullOrEmpty(root)) return null;
                root = root.Replace('/', '\\');
                List<string> libs = new List<string>();
                libs.Add(root);
                string vdf = Path.Combine(root, "steamapps", "libraryfolders.vdf");
                if (File.Exists(vdf))
                {
                    foreach (Match m in Regex.Matches(File.ReadAllText(vdf), "\"path\"\\s*\"([^\"]+)\""))
                    {
                        string p = m.Groups[1].Value.Replace("\\\\", "\\");
                        if (Directory.Exists(p) && !libs.Contains(p)) libs.Add(p);
                    }
                }
                foreach (string lib in libs)
                {
                    string acf = Path.Combine(lib, "steamapps", "appmanifest_" + appId + ".acf");
                    if (!File.Exists(acf)) continue;
                    Match m = Regex.Match(File.ReadAllText(acf), "\"installdir\"\\s*\"([^\"]+)\"");
                    if (!m.Success) continue;
                    string dir = Path.Combine(lib, "steamapps", "common", m.Groups[1].Value);
                    if (Directory.Exists(dir)) return dir;
                }
            }
            catch { }
            return null;
        }

        string VaultRoot()
        {
            string r = cfg.PrimaryVault;
            return string.IsNullOrEmpty(r) ? null : Path.GetFullPath(r).TrimEnd('\\');
        }

        void Toast(string text)
        {
            Send("{\"type\":\"toast\",\"text\":" + Json(text) + "}");
        }

        static string SafeName(string s)
        {
            if (s == null) return null;
            s = s.Trim();
            if (s.Length == 0 || s.StartsWith(".")) return null;
            foreach (char c in Path.GetInvalidFileNameChars())
                if (s.IndexOf(c) >= 0) return null;
            return s;
        }

        string UniqueDestPath(string destDir, string fileName)
        {
            string dest = Path.Combine(destDir, fileName);
            if (!File.Exists(dest)) return dest;
            string b = Path.GetFileNameWithoutExtension(fileName);
            string x = Path.GetExtension(fileName);
            int n = 2;
            do { dest = Path.Combine(destDir, b + " (" + n + ")" + x); n++; }
            while (File.Exists(dest) && n < 1000);
            return dest;
        }

        bool FolderHasSameTarget(string destDir, string fullSrc)
        {
            try
            {
                string key = Scanner.KeyFor(fullSrc);
                if (key == null) return false;
                foreach (string f in Directory.GetFiles(destDir))
                {
                    string k = Scanner.KeyFor(f);
                    if (k != null && string.Equals(k, key, StringComparison.OrdinalIgnoreCase)) return true;
                }
            }
            catch { }
            return false;
        }

        bool ImportExternal(string fullSrc, string destDir, out string created)
        {
            created = null;
            string ext = Path.GetExtension(fullSrc).ToLowerInvariant();
            if (ext == ".lnk" || ext == ".url")
            {
                string dest = UniqueDestPath(destDir, Path.GetFileName(fullSrc));
                File.Copy(fullSrc, dest, false);
                created = dest;
                return true;
            }
            string baseName = Naming.DisplayName(fullSrc);
            if (string.IsNullOrEmpty(baseName)) baseName = Path.GetFileNameWithoutExtension(fullSrc);
            if (string.IsNullOrEmpty(baseName)) baseName = Path.GetFileName(fullSrc);
            string lnk = Program.UniquePath(destDir, baseName, ".lnk");
            string work = Path.GetDirectoryName(fullSrc);
            if (Directory.Exists(fullSrc)) work = Path.GetDirectoryName(fullSrc.TrimEnd('\\'));
            bool ok = Program.MakeShortcut(lnk, fullSrc, work);
            if (ok) created = lnk;
            return ok;
        }

        void ImportExternalPaths(string payload, string group)
        {
            string root = VaultRoot();
            if (root == null) { Toast(L.T("没有配置快捷方式仓库", "No shortcut vault configured")); return; }
            try
            {
                if (!Directory.Exists(root)) Directory.CreateDirectory(root);
                string destDir = root;
                if (!string.IsNullOrEmpty(group))
                {
                    string safeGroup = SafeName(group);
                    if (safeGroup == null) { Toast(L.T("文件夹名不合法", "Invalid folder name")); return; }
                    destDir = Path.Combine(root, safeGroup);
                    if (!Directory.Exists(destDir)) destDir = root;
                }
                string[] lines = (payload ?? "").Split((char)10);
                int imported = 0, failed = 0;
                UndoRecord rec = new UndoRecord();
                foreach (string raw in lines)
                {
                    string p = raw.Trim();
                    if (p.Length == 0) continue;
                    try
                    {
                        if (!File.Exists(p) && !Directory.Exists(p)) { failed++; continue; }
                        string fullSrc = Path.GetFullPath(p);
                        if (string.Equals(Path.GetDirectoryName(fullSrc), destDir, StringComparison.OrdinalIgnoreCase))
                        {
                            failed++;
                            continue;
                        }
                        if (FolderHasSameTarget(destDir, fullSrc) && File.Exists(fullSrc))
                        {
                            failed++;
                            continue;
                        }
                        string created;
                        if (ImportExternal(fullSrc, destDir, out created))
                        {
                            imported++;
                            if (!string.IsNullOrEmpty(created)) rec.DeleteFiles.Add(created);
                        }
                        else failed++;
                    }
                    catch (Exception ex)
                    {
                        AppLog.Write("add", "import failed " + p + ": " + ex.Message);
                        failed++;
                    }
                }
                if (imported > 0)
                {
                    string text = string.IsNullOrEmpty(group)
                        ? L.T("已导入 " + imported + " 项到仓库", "Imported " + imported + " item(s) into the vault")
                        : L.T("已导入 " + imported + " 项到「" + group + "」", "Imported " + imported + " item(s) into \"" + group + "\"");
                    if (failed > 0) text += L.T("（" + failed + " 项跳过或失败）", " (" + failed + " skipped or failed)");
                    SendOp(rec, text);
                    Rescan(true);
                }
                else
                {
                    Toast(L.T("没有可导入的项目（可能已存在或无法读取）", "Nothing was imported (items may already exist or be unreadable)"));
                }
            }
            catch (Exception ex) { Toast(L.T("导入失败：" + ex.Message, "Import failed: " + ex.Message)); }
        }

        void Undo(int token)
        {
            UndoRecord rec;
            if (!undos.TryGetValue(token, out rec)) { Toast(L.T("没有可撤销的操作", "Nothing to undo")); return; }
            undos.Remove(token);
            try
            {
                foreach (MovePair d in rec.Dirs)
                {
                    try
                    {
                        if (Directory.Exists(d.To) && !Directory.Exists(d.From))
                            Directory.Move(d.To, d.From);
                    }
                    catch (Exception ex) { AppLog.Write("app", "undo dir failed: " + ex.Message); }
                }
                for (int i = rec.Moves.Count - 1; i >= 0; i--)
                {
                    MovePair m = rec.Moves[i];
                    try
                    {
                        if (!File.Exists(m.To)) continue;
                        string dir = Path.GetDirectoryName(m.From);
                        if (!string.IsNullOrEmpty(dir) && !Directory.Exists(dir)) Directory.CreateDirectory(dir);
                        if (!File.Exists(m.From)) File.Move(m.To, m.From);
                    }
                    catch (Exception ex) { AppLog.Write("app", "undo move failed: " + ex.Message); }
                }
                foreach (string f in rec.DeleteFiles)
                {
                    try { if (File.Exists(f)) File.Delete(f); } catch (Exception ex) { AppLog.Write("app", "undo delete failed: " + ex.Message); }
                }
                foreach (string dir in rec.RemoveDirsIfEmpty)
                {
                    try
                    {
                        if (Directory.Exists(dir) && Directory.GetFileSystemEntries(dir).Length == 0)
                            Directory.Delete(dir);
                    }
                    catch { }
                }
                Rescan(true);
                Toast(L.T("已撤销上一步操作", "Undone"));
            }
            catch (Exception ex) { Toast(L.T("撤销失败：" + ex.Message, "Undo failed: " + ex.Message)); }
        }

        void MoveEntry(string src, string group)
        {
            string root = VaultRoot();
            if (root == null) { Toast(L.T("没有配置快捷方式仓库", "No shortcut vault configured")); return; }
            try
            {
                string fullSrc = Path.GetFullPath(src);
                if (!File.Exists(fullSrc)) { Toast(L.T("源文件已不存在", "The source file no longer exists")); return; }
                bool inVault = fullSrc.StartsWith(root + "\\", StringComparison.OrdinalIgnoreCase);

                string destDir = root;
                if (!string.IsNullOrEmpty(group))
                {
                    string safe = SafeName(group);
                    if (safe == null) return;
                    destDir = Path.Combine(root, safe);
                }
                if (!Directory.Exists(destDir)) { Toast(L.T("目标文件夹不存在", "The target folder does not exist")); return; }
                if (inVault && string.Equals(Path.GetDirectoryName(fullSrc), destDir, StringComparison.OrdinalIgnoreCase)) return;

                UndoRecord rec = new UndoRecord();
                if (inVault)
                {
                    // Vault files are moved. External entries (Start Menu, local
                    // projects, manual files) are copied into the vault as
                    // shortcuts so the original stays untouched.
                    string dest = UniqueDestPath(destDir, Path.GetFileName(fullSrc));
                    File.Move(fullSrc, dest);
                    rec.Moves.Add(new MovePair(fullSrc, dest));
                }
                else
                {
                    if (FolderHasSameTarget(destDir, fullSrc))
                    {
                        Toast(L.T("这个应用已经在目标文件夹里了", "That app is already in the target folder"));
                        return;
                    }
                    string created;
                    if (!ImportExternal(fullSrc, destDir, out created)) { Toast(L.T("无法创建快捷方式", "Could not create shortcut")); return; }
                    if (!string.IsNullOrEmpty(created)) rec.DeleteFiles.Add(created);
                }
                string name = Naming.DisplayName(fullSrc);
                string text = string.IsNullOrEmpty(group)
                    ? L.T("已移出文件夹", "Moved out of folder")
                    : L.T("已移入「" + group + "」", "Moved to \"" + group + "\"");
                if (!string.IsNullOrEmpty(name)) text = (string.IsNullOrEmpty(group) ? L.T("已移出文件夹：", "Moved out: ") : L.T("已移入「" + group + "」：", "Moved to \"" + group + "\": ")) + name;
                SendOp(rec, text);
                Rescan(true);
            }
            catch (Exception ex) { Toast(L.T("移动失败：" + ex.Message, "Move failed: " + ex.Message)); }
        }

        void ApplyGroups(string payload)
        {
            string root = VaultRoot();
            if (root == null) return;
            int moved = 0;
            int foldersTouched = 0;
            UndoRecord rec = new UndoRecord();
            foreach (string line in (payload ?? "").Split((char)10))
            {
                if (line.Length == 0) continue;
                string[] parts = line.Split((char)9);
                if (parts.Length < 2) continue;
                string name = SafeName(parts[0]);
                if (name == null) continue;
                string dir = Path.Combine(root, name);
                try
                {
                    if (!Directory.Exists(dir))
                    {
                        Directory.CreateDirectory(dir);
                        rec.RemoveDirsIfEmpty.Add(dir);
                    }
                }
                catch { continue; }
                bool touched = false;
                for (int i = 1; i < parts.Length; i++)
                {
                    try
                    {
                        string src = parts[i];
                        if (!File.Exists(src)) continue;
                        string fullSrc = Path.GetFullPath(src);
                        if (!fullSrc.StartsWith(root + "\\", StringComparison.OrdinalIgnoreCase)) continue;
                        if (string.Equals(Path.GetDirectoryName(fullSrc), dir, StringComparison.OrdinalIgnoreCase)) continue;
                        string dest = Path.Combine(dir, Path.GetFileName(fullSrc));
                        if (File.Exists(dest))
                        {
                            string b = Path.GetFileNameWithoutExtension(fullSrc);
                            string x = Path.GetExtension(fullSrc);
                            int n = 2;
                            do { dest = Path.Combine(dir, b + " (" + n + ")" + x); n++; }
                            while (File.Exists(dest) && n < 1000);
                        }
                        File.Move(fullSrc, dest);
                        rec.Moves.Add(new MovePair(fullSrc, dest));
                        moved++;
                        touched = true;
                    }
                    catch (Exception ex) { AppLog.Write("app", "group move failed: " + ex.Message); }
                }
                if (touched) foldersTouched++;
            }
            if (moved > 0)
                SendOp(rec, L.T("已按建议归入 " + moved + " 个快捷方式到 " + foldersTouched + " 个文件夹", "Grouped " + moved + " shortcut(s) into " + foldersTouched + " folder(s)"));
            else
                Toast(L.T("没有可归类的快捷方式", "No shortcuts to group"));
            Rescan(true);
        }

        void MakeFolder(string name)
        {
            string root = VaultRoot();
            if (root == null) { Toast(L.T("没有配置快捷方式仓库", "No shortcut vault configured")); return; }
            string safe = SafeName(name);
            if (safe == null) { Toast(L.T("文件夹名不能为空，也不能包含 \\ / : * ? \" < > |", "Folder name cannot be empty or contain \\ / : * ? \" < > |")); return; }
            try
            {
                string dir = Path.Combine(root, safe);
                if (Directory.Exists(dir)) { Toast(L.T("同名文件夹已存在", "A folder with that name already exists")); return; }
                Directory.CreateDirectory(dir);
                Rescan(true);
                Toast(L.T("已创建文件夹「" + safe + "」：把图标拖到文件夹中间即可归类",
                          "Folder \"" + safe + "\" created: drag tiles onto the middle of a folder to file them"));
            }
            catch (Exception ex) { Toast(L.T("创建失败：" + ex.Message, "Create failed: " + ex.Message)); }
        }

        void RenameFolder(string oldName, string newName)
        {
            string root = VaultRoot();
            if (root == null) return;
            string a = SafeName(oldName), b = SafeName(newName);
            if (a == null || b == null) { Toast(L.T("文件夹名不合法", "Invalid folder name")); return; }
            string src = Path.Combine(root, a), dst = Path.Combine(root, b);
            if (!Directory.Exists(src)) return;
            if (string.Equals(src, dst, StringComparison.OrdinalIgnoreCase)) return;
            if (Directory.Exists(dst)) { Toast(L.T("同名文件夹已存在", "A folder with that name already exists")); return; }
            try
            {
                Directory.Move(src, dst);
                UndoRecord rec = new UndoRecord();
                rec.Dirs.Add(new MovePair(src, dst));
                SendOp(rec, L.T("文件夹已重命名为「" + b + "」", "Folder renamed to \"" + b + "\""));
                Rescan(true);
            }
            catch (Exception ex) { Toast(L.T("重命名失败：" + ex.Message, "Rename failed: " + ex.Message)); }
        }

        void RemoveFolder(string name)
        {
            string root = VaultRoot();
            if (root == null) return;
            string safe = SafeName(name);
            if (safe == null) return;
            string dir = Path.Combine(root, safe);
            if (!Directory.Exists(dir)) return;
            try
            {
                if (Directory.GetFileSystemEntries(dir).Length > 0)
                {
                    Toast(L.T("文件夹里还有项目，先把它们移出来", "The folder still has items; move them out first"));
                    return;
                }
                Directory.Delete(dir);
                Rescan(true);
            }
            catch (Exception ex) { Toast(L.T("删除失败：" + ex.Message, "Delete failed: " + ex.Message)); }
        }

        void RevealFolder(string name)
        {
            string root = VaultRoot();
            if (root == null) return;
            string safe = SafeName(name);
            if (safe == null) return;
            string dir = Path.Combine(root, safe);
            try { if (Directory.Exists(dir)) Process.Start("explorer.exe", "\"" + dir + "\""); }
            catch { }
        }

        void Hide(string path)
        {
            // Library-only hide: never touch the shortcut file on disk.
            cfg.Hidden.Add(path);
            SaveCfg();
            Rescan(true);
        }

        string HiddenJson()
        {
            List<string> paths = new List<string>(cfg.Hidden);
            paths.Sort(StringComparer.CurrentCultureIgnoreCase);
            StringBuilder sb = new StringBuilder();
            sb.Append("{\"type\":\"hidden\",\"items\":[");
            for (int i = 0; i < paths.Count; i++)
            {
                if (i > 0) sb.Append(',');
                sb.Append("{\"path\":").Append(Json(paths[i]));
                sb.Append(",\"name\":").Append(Json(Naming.DisplayName(paths[i]))).Append('}');
            }
            sb.Append("]}");
            return sb.ToString();
        }

        void AddFiles()
        {
            string root = VaultRoot();
            if (root == null) { Toast(L.T("没有配置快捷方式仓库", "No shortcut vault configured")); return; }
            using (OpenFileDialog d = new OpenFileDialog())
            {
                d.Multiselect = true;
                d.Title = L.T("导入到应用库（复制到仓库）", "Import to AppLibrary (copy into vault)");
                d.Filter = L.T("所有文件 (*.*)|*.*", "All files (*.*)|*.*");
                if (d.ShowDialog(this) != DialogResult.OK) return;
                try
                {
                    if (!Directory.Exists(root)) Directory.CreateDirectory(root);
                    int imported = 0, failed = 0;
                    UndoRecord rec = new UndoRecord();
                    foreach (string f in d.FileNames)
                    {
                        try
                        {
                            string fullSrc = Path.GetFullPath(f);
                            string created;
                            if (ImportExternal(fullSrc, root, out created))
                            {
                                imported++;
                                if (!string.IsNullOrEmpty(created)) rec.DeleteFiles.Add(created);
                            }
                            else failed++;
                        }
                        catch (Exception ex)
                        {
                            AppLog.Write("add", "add file failed " + f + ": " + ex.Message);
                            failed++;
                        }
                    }
                    if (imported > 0)
                    {
                        string text = L.T("已导入 " + imported + " 个文件到仓库", "Imported " + imported + " file(s) into the vault");
                        if (failed > 0) text += L.T("（" + failed + " 个失败）", " (" + failed + " failed)");
                        SendOp(rec, text);
                        Rescan(true);
                    }
                    else
                    {
                        Toast(L.T("没有导入任何文件", "No files were imported"));
                    }
                }
                catch (Exception ex) { Toast(L.T("导入失败：" + ex.Message, "Import failed: " + ex.Message)); }
            }
        }

        void AddFolder()
        {
            using (FolderBrowserDialog d = new FolderBrowserDialog())
            {
                d.Description = L.T("选择要扫描的文件夹（深度 3，自动跳过卸载程序与依赖目录）",
                                    "Choose a folder to scan (depth 3; uninstallers and dependency folders are skipped)");
                d.ShowNewFolderButton = false;
                if (d.ShowDialog(this) != DialogResult.OK) return;
                cfg.AddRoot(d.SelectedPath, 3, ScanMode.Auto);
                if (SaveCfg())
                {
                    SendSettings();
                    Rescan();
                    Toast(L.T("已添加扫描目录：" + d.SelectedPath, "Scan folder added: " + d.SelectedPath));
                }
            }
        }
    }
}
