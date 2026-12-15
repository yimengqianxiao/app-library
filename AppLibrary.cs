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

    static class Program
    {
        static Mutex InstanceMutex;
        public static string ForcedLanguage;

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
            for (int i = 0; i < args.Length - 1; i++)
            {
                if (args[i] == "--lang")
                {
                    string v = args[i + 1].ToLowerInvariant();
                    if (v == "zh" || v == "en") ForcedLanguage = v;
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
                string baseDir = AppDomain.CurrentDomain.BaseDirectory;
                Config c = Config.Load(Path.Combine(baseDir, "library.cfg"));
                List<Entry> list = Scanner.Scan(c.Roots, c.Hidden, c.Files, Application.ExecutablePath);
                StringBuilder sb = new StringBuilder();
                foreach (Entry e in list)
                    sb.AppendLine(e.Source + "|" + e.KindName + "|" + e.Name + "|" + e.Path);
                File.WriteAllText(Path.Combine(baseDir, "scan_dump.txt"), sb.ToString(), new UTF8Encoding(false));
                return;
            }
            bool createdNew;
            InstanceMutex = new Mutex(true, "AppLibrary.SingleInstance", out createdNew);
            if (!createdNew) return;
            CaptureBackdrop();
            Application.EnableVisualStyles();
            Application.SetCompatibleTextRenderingDefault(false);
            string cfgPath = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "library.cfg");
            if (File.Exists(cfgPath))
            {
                Config boot = Config.Load(cfgPath);
                L.Lang = ForcedLanguage ?? boot.ResolveLanguage();
            }
            else
            {
                L.Lang = ForcedLanguage ?? Config.SystemLanguage();
            }
            EnsureFirstRunConfig();
            LogoForm logo = new LogoForm();
            LauncherForm launcher = new LauncherForm(logo);
            logo.Show();
            Application.Run(launcher);
        }

        static void CaptureBackdrop()
        {
            try
            {
                Screen scr = Screen.FromPoint(Cursor.Position);
                Rectangle r = scr.WorkingArea;
                using (Bitmap bmp = new Bitmap(r.Width, r.Height))
                {
                    using (Graphics g = Graphics.FromImage(bmp))
                        g.CopyFromScreen(r.Location, Point.Empty, r.Size);
                    bmp.Save(Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "web", "backdrop.jpg"),
                             ImageFormat.Jpeg);
                }
            }
            catch { }
        }

        // Shows the one-question setup dialog the first time the app runs and
        // writes a minimal config: one vault, nothing else.
        static void EnsureFirstRunConfig()
        {
            try
            {
                string cfgPath = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "library.cfg");
                if (File.Exists(cfgPath)) return;

                string vault = Config.DefaultVaultPath;
                using (FirstRunForm f = new FirstRunForm(vault))
                {
                    if (f.ShowDialog() == DialogResult.OK)
                        vault = f.VaultPath;
                }
                try { Directory.CreateDirectory(vault); }
                catch
                {
                    vault = Config.DefaultVaultPath;
                    try { Directory.CreateDirectory(vault); } catch { }
                }

                Config c = new Config();
                c.FilePath = cfgPath;
                c.Language = L.Lang;
                c.AddRoot(vault, 2, ScanMode.Vault);
                c.Save();
            }
            catch { }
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
            string logPath = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "add.log");
            try
            {
                src = (src ?? "").Trim().Trim('"');
                Config c = Config.Load(Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "library.cfg"));
                string vault = c.PrimaryVault;
                if (string.IsNullOrEmpty(vault)) vault = Config.DefaultVaultPath;
                Directory.CreateDirectory(vault);

                bool isDir = Directory.Exists(src);
                if (!isDir && !File.Exists(src))
                {
                    File.AppendAllText(logPath, DateTime.Now.ToString("s") + " missing " + src + "\n");
                    return;
                }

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
                    if (!MakeShortcut(dest, src, work))
                    {
                        File.AppendAllText(logPath, DateTime.Now.ToString("s") + " shortcut failed " + src + "\n");
                        return;
                    }
                }
                File.AppendAllText(logPath, DateTime.Now.ToString("s") + " added " + dest + " -> " + src + "\n");
            }
            catch (Exception ex)
            {
                try { File.AppendAllText(logPath, DateTime.Now.ToString("s") + " ERROR " + ex.Message + "\n"); }
                catch { }
            }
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
                            c.Roots.Add(new ScanRoot(parts[0], depth, mode));
                        }
                        else if (key == "file")
                        {
                            if (val.Length > 0) c.Files.Add(val);
                        }
                        else if (key == "hidden")
                        {
                            if (val.Length > 0) c.Hidden.Add(val);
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
                    }
                }
                catch { }
            }
            if (!exists || (c.Roots.Count == 0 && c.Files.Count == 0))
            {
                c.AddDefaultRoots();
                try { c.Save(); } catch { }
            }
            return c;
        }

        public void AddDefaultRoots()
        {
            // Public default: one vault, nothing else. Users add whatever they
            // want to the vault; Start Menu / extra roots are opt-in via config.
            AddRoot(DefaultVaultPath, 2, ScanMode.Vault);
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
                sb.AppendLine(key + "=" + r.Path + "|" + r.MaxDepth);
            }
            foreach (string f in Files) sb.AppendLine("file=" + f);
            foreach (string h in Hidden) sb.AppendLine("hidden=" + h);
            sb.AppendLine("display=" + (Display == null ? "fullscreen" : Display));
            sb.AppendLine("language=" + (Language == null ? "auto" : Language));
            sb.AppendLine("hotkey=" + Hotkey);
            File.WriteAllText(FilePath, sb.ToString(), new UTF8Encoding(false));
        }
    }

    // One-question first-run dialog: where should the shortcut vault live?
    class FirstRunForm : Form
    {
        TextBox pathBox;

        public string VaultPath
        {
            get
            {
                string p = pathBox.Text.Trim().Trim('"');
                return p.Length == 0 ? Config.DefaultVaultPath : p;
            }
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
            ClientSize = new Size(520, 196);

            Label title = new Label();
            title.Text = L.T("把快捷方式仓库放在哪里？", "Where should the shortcut vault live?");
            title.Font = new Font(Font.FontFamily, 12F, FontStyle.Bold);
            title.SetBounds(24, 18, 470, 30);
            Controls.Add(title);

            Label desc = new Label();
            desc.Text = L.T("以后把 .lnk / .url 丢进这个文件夹，就会出现在应用库里。\n路径随时可以改。",
                            "Drop .lnk / .url files here. They show up in AppLibrary.\nYou can change the path later.");
            desc.SetBounds(24, 54, 470, 42);
            Controls.Add(desc);

            pathBox = new TextBox();
            pathBox.Text = defaultPath;
            pathBox.SetBounds(24, 100, 360, 26);
            Controls.Add(pathBox);

            Button browse = new Button();
            browse.Text = L.T("浏览…", "Browse…");
            browse.SetBounds(394, 98, 90, 30);
            browse.Click += delegate { BrowseFolder(); };
            Controls.Add(browse);

            Button def = new Button();
            def.Text = L.T("用默认位置", "Use default");
            def.SetBounds(248, 146, 112, 32);
            def.Click += delegate
            {
                pathBox.Text = Config.DefaultVaultPath;
                Accept();
            };
            Controls.Add(def);

            Button ok = new Button();
            ok.Text = L.T("使用此位置", "Use folder");
            ok.SetBounds(372, 146, 112, 32);
            ok.Click += delegate { Accept(); };
            Controls.Add(ok);

            AcceptButton = ok;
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
            DialogResult = DialogResult.OK;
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
                                       string selfExe)
        {
            List<Entry> raw = new List<Entry>();
            string selfKey = Path.GetFullPath(selfExe).Trim().ToLowerInvariant();

            foreach (ScanRoot root in roots)
            {
                try
                {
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

        void LogBoot(string msg)
        {
            try
            {
                File.AppendAllText(Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "scan.log"),
                    DateTime.Now.ToString("HH:mm:ss.fff") + " boot " + boot.ElapsedMilliseconds + "ms " + msg + "\n");
            }
            catch { }
        }

        public LauncherForm(LogoForm logoForm)
        {
            logo = logoForm;
            Text = L.AppName;
            AutoScaleMode = AutoScaleMode.None;
            FormBorderStyle = FormBorderStyle.None;
            StartPosition = FormStartPosition.Manual;
            BackColor = Color.FromArgb(13, 14, 18);
            ShowInTaskbar = false;
            DoubleBuffered = true;

            try
            {
                cfg = Config.Load(Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "library.cfg"));
            }
            catch { cfg = new Config(); cfg.FilePath = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "library.cfg"); }

            Screen scr = Screen.FromPoint(Cursor.Position);
            Rectangle screen = scr.Bounds;
            Rectangle work = scr.WorkingArea;
            bool test = Array.IndexOf(Environment.GetCommandLineArgs(), "--test") >= 0;
            bool windowed = !test && cfg.Display == "window";
            FormBorderStyle = FormBorderStyle.None;
            ShowInTaskbar = false;
            if (test)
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
            isFullscreen = !test && !windowed;
            // Load WebView2 off-screen behind the floating logo, then move in.
            Location = new Point(-fullBounds.Width - 200, fullBounds.Y);
            TopMost = false;

            cachePath = Path.Combine(
                Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
                "AppLibrary", "library.cache.txt");
            try { Directory.CreateDirectory(Path.GetDirectoryName(cachePath)); } catch { }
            layoutPath = Path.Combine(Path.GetDirectoryName(cachePath), "layout.txt");
            LoadLayout();

            foreach (ScanRoot r in cfg.Roots)
            {
                if (r.Mode == ScanMode.Vault)
                {
                    try { if (!Directory.Exists(r.Path)) Directory.CreateDirectory(r.Path); }
                    catch { }
                }
            }

            EnsureSavedHotkey();
            Load += delegate { LogBoot("form load"); InitWebView(); };
            KeyDown += OnKeyDown;
        }

        // Wait for both the first rendered frame and every icon extraction to
        // finish before covering the desktop.
        void MaybeReveal()
        {
            if (firstRender && iconsReady) RevealLauncher();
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
                try { cfg.Save(); } catch { }
            }
            Send("{\"type\":\"display\",\"display\":" + Json(cfg.Display) +
                 ",\"fullscreen\":" + (fullscreen ? "true" : "false") + "}");
            try { Activate(); } catch { }
        }

        void RevealLauncher()
        {
            if (revealed) return;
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

        protected override void OnFormClosed(FormClosedEventArgs e)
        {
            try { if (logo != null && !logo.IsDisposed) logo.Close(); } catch { }
            base.OnFormClosed(e);
        }

        async void InitWebView()
        {
            try
            {
                LogBoot("init start");
                string dataDir = Path.Combine(
                    Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
                    "AppLibrary", "WebView2");
                Directory.CreateDirectory(dataDir);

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
                    RevealLauncher();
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

                web.CoreWebView2.WebMessageReceived += OnWebMessage;
                web.CoreWebView2.NavigationStarting += delegate { LogBoot("navigation starting"); };
                web.CoreWebView2.DOMContentLoaded += delegate { LogBoot("dom content loaded"); };
                web.CoreWebView2.NavigationCompleted += delegate(object s2, CoreWebView2NavigationCompletedEventArgs e2)
                {
                    LogBoot("navigation completed ok=" + e2.IsSuccess);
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
                MessageBox.Show(L.T("界面初始化失败：\n" + ex.Message, "UI initialization failed:\n" + ex.Message), L.AppName);
                Close();
            }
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
                    Send("{\"type\":\"settings\",\"display\":" + Json(cfg.Display) +
                         ",\"hotkey\":" + cfg.Hotkey + ",\"hotkeyText\":" + Json(HotkeyText(cfg.Hotkey)) +
                         ",\"vault\":" + Json(cfg.PrimaryVault) +
                         ",\"lang\":" + Json(L.Lang) + "}");
                    Send(LayoutJson());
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
                        try { cfg.Save(); } catch { }
                    }
                    break;
                case "restart":
                    try
                    {
                        Program.ReleaseInstance();
                        Process.Start(Application.ExecutablePath);
                    }
                    catch { }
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
                            Send("{\"type\":\"hotkey\",\"ok\":true,\"text\":" + Json(HotkeyText(cfg.Hotkey)) + "}");
                        else
                            Send("{\"type\":\"hotkey\",\"ok\":false,\"error\":" + Json(err) + "}");
                    }
                    break;
                case "unhide":
                    cfg.Hidden.Remove(path);
                    try { cfg.Save(); } catch { }
                    Rescan(true);
                    break;
                case "unhideall":
                    cfg.Hidden.Clear();
                    try { cfg.Save(); } catch { }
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
                case "close":
                    Close();
                    break;
            }
        }

        void OnKeyDown(object sender, KeyEventArgs e)
        {
            if (e.KeyCode == Keys.Escape) Close();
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
                keys.Add(e.Path.ToLowerInvariant() + "|" + e.Name + "|" + e.KindName + "|" + e.Source + "|" + e.Group);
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
                if (lines.Length < 2 || lines[0] != "v5") return false;
                List<Entry> list = new List<Entry>();
                List<string> folders = new List<string>();
                string sig = null;
                for (int i = 1; i < lines.Length; i++)
                {
                    string[] p = lines[i].Split('\t');
                    if (p.Length < 2) continue;
                    if (p[0] == "sig") sig = p[1];
                    else if (p[0] == "folder") folders.Add(Unb64(p[1]));
                    else if (p[0] == "entry" && p.Length >= 8)
                    {
                        Entry e = new Entry();
                        e.Id = int.Parse(p[1]);
                        e.Name = Unb64(p[2]);
                        e.Path = Unb64(p[3]);
                        e.Kind = p[4] == "web" ? EntryKind.Web : p[4] == "script" ? EntryKind.Script : EntryKind.Program;
                        e.Source = p[5];
                        e.Group = Unb64(p[6]);
                        if (p[7] != "-")
                        {
                            e.Icon = "data:image/png;base64," + p[7];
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
                sb.AppendLine("v5");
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
            if (!quiet) Send("{\"type\":\"scan\"}");

            List<ScanRoot> roots = new List<ScanRoot>(cfg.Roots);
            List<string> files = new List<string>(cfg.Files);
            HashSet<string> hidden = new HashSet<string>(cfg.Hidden, StringComparer.OrdinalIgnoreCase);
            string self = Application.ExecutablePath;
            string logPath = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "scan.log");

            Thread th = new Thread(delegate()
            {
                List<Entry> list = new List<Entry>();
                Stopwatch sw = Stopwatch.StartNew();
                try
                {
                    list = Scanner.Scan(roots, hidden, files, self);
                }
                catch (Exception ex)
                {
                    try { File.AppendAllText(logPath, DateTime.Now.ToString("s") + " SCAN ERROR " + ex + "\n"); }
                    catch { }
                }
                sw.Stop();
                // Reuse cached icons for paths that survived the rescan.
                foreach (Entry e in list)
                {
                    string cachedIcon;
                    if (iconByPath.TryGetValue(e.Path, out cachedIcon)) e.Icon = cachedIcon;
                }
                try
                {
                    File.AppendAllText(logPath,
                        DateTime.Now.ToString("HH:mm:ss") + " scan " + list.Count + " entries in " + sw.ElapsedMilliseconds + " ms\n");
                }
                catch { }

                List<string> folders = Scanner.ListVaultFolders(cfg.PrimaryVault);
                string sig = Signature(list);
                bool changed = !string.Equals(sig, lastSignature, StringComparison.Ordinal);
                bool sendEntries = !quiet || !cacheSent || changed;
                string entriesJson = sendEntries ? EntriesJson(list, folders, quiet, false) : null;
                bool needSave = changed || HasMissingIcons(list);
                try
                {
                    BeginInvoke((MethodInvoker)delegate
                    {
                        if (entriesJson != null) Send(entriesJson);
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
                Close();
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

        bool ApplyHotkey(int mods, int vk, out string error)
        {
            error = null;
            string lnk = DesktopShortcut();
            if (string.IsNullOrEmpty(lnk) || !File.Exists(lnk)) { error = L.T("找不到桌面快捷方式", "Desktop shortcut not found"); return false; }
            int word = (mods << 8) | vk;
            int oldWord = GetShortcutHotkey(lnk);

            // Release our own hotkey first; otherwise Explorer's registration
            // makes RegisterHotKey report a conflict with ourselves.
            SetShortcutHotkey(lnk, 0);

            if (word != 0)
            {
                uint rmods = 0;
                if ((mods & 1) != 0) rmods |= 4; // MOD_SHIFT
                if ((mods & 2) != 0) rmods |= 2; // MOD_CONTROL
                if ((mods & 4) != 0) rmods |= 1; // MOD_ALT
                bool free;
                try { free = RegisterHotKey(Handle, 0x4C42, rmods, (uint)vk); }
                catch { free = false; }
                if (free)
                {
                    try { UnregisterHotKey(Handle, 0x4C42); } catch { }
                }
                if (!free)
                {
                    SetShortcutHotkey(lnk, oldWord);
                    error = L.T("这个组合已被其他软件或快捷方式占用", "This combination is already used by another app or shortcut");
                    return false;
                }
            }

            if (!SetShortcutHotkey(lnk, word))
            {
                SetShortcutHotkey(lnk, oldWord);
                error = L.T("写入快捷方式失败", "Could not write the shortcut");
                return false;
            }
            cfg.Hotkey = word;
            try { cfg.Save(); } catch { }
            return true;
        }

        void EnsureSavedHotkey()
        {
            if (cfg.Hotkey == 0) return;
            try
            {
                string lnk = DesktopShortcut();
                if (GetShortcutHotkey(lnk) != cfg.Hotkey)
                    SetShortcutHotkey(lnk, cfg.Hotkey);
            }
            catch { }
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

        bool ImportExternal(string fullSrc, string destDir)
        {
            string ext = Path.GetExtension(fullSrc).ToLowerInvariant();
            if (ext == ".lnk" || ext == ".url")
            {
                string dest = UniqueDestPath(destDir, Path.GetFileName(fullSrc));
                File.Copy(fullSrc, dest, false);
                return true;
            }
            string baseName = Naming.DisplayName(fullSrc);
            if (string.IsNullOrEmpty(baseName)) baseName = Path.GetFileNameWithoutExtension(fullSrc);
            string lnk = Program.UniquePath(destDir, baseName, ".lnk");
            string work = Path.GetDirectoryName(fullSrc);
            return Program.MakeShortcut(lnk, fullSrc, work);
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

                if (inVault)
                {
                    // Vault files are moved. External entries (Start Menu, local
                    // projects, manual files) are copied into the vault as
                    // shortcuts so the original stays untouched.
                    string dest = UniqueDestPath(destDir, Path.GetFileName(fullSrc));
                    File.Move(fullSrc, dest);
                }
                else
                {
                    if (FolderHasSameTarget(destDir, fullSrc)) return;
                    if (!ImportExternal(fullSrc, destDir)) { Toast(L.T("无法创建快捷方式", "Could not create shortcut")); return; }
                }
                Rescan(true);
            }
            catch (Exception ex) { Toast(L.T("移动失败：" + ex.Message, "Move failed: " + ex.Message)); }
        }

        void ApplyGroups(string payload)
        {
            string root = VaultRoot();
            if (root == null) return;
            int moved = 0;
            foreach (string line in (payload ?? "").Split((char)10))
            {
                if (line.Length == 0) continue;
                string[] parts = line.Split((char)9);
                if (parts.Length < 2) continue;
                string name = SafeName(parts[0]);
                if (name == null) continue;
                string dir = Path.Combine(root, name);
                try { Directory.CreateDirectory(dir); } catch { continue; }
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
                        moved++;
                    }
                    catch { }
                }
            }
            Rescan(true);
            Toast(L.T("已按建议归入 " + moved + " 个快捷方式", "Grouped " + moved + " shortcuts"));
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
            try { cfg.Save(); } catch { }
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
            using (OpenFileDialog d = new OpenFileDialog())
            {
                d.Multiselect = true;
                d.Title = L.T("添加到应用库", "Add to AppLibrary");
                d.Filter = L.T("可执行与链接 (*.exe;*.lnk;*.url;*.html;*.htm;*.ps1;*.bat;*.cmd)|*.exe;*.lnk;*.url;*.html;*.htm;*.ps1;*.bat;*.cmd|所有文件 (*.*)|*.*",
                               "Executables and links (*.exe;*.lnk;*.url;*.html;*.htm;*.ps1;*.bat;*.cmd)|*.exe;*.lnk;*.url;*.html;*.htm;*.ps1;*.bat;*.cmd|All files (*.*)|*.*");
                if (d.ShowDialog(this) != DialogResult.OK) return;
                foreach (string f in d.FileNames)
                {
                    if (!cfg.Files.Exists(delegate(string x) { return string.Equals(x, f, StringComparison.OrdinalIgnoreCase); }))
                        cfg.Files.Add(f);
                    cfg.Hidden.Remove(f);
                }
                try { cfg.Save(); } catch { }
                Rescan();
            }
        }

        void AddFolder()
        {
            using (FolderBrowserDialog d = new FolderBrowserDialog())
            {
                d.Description = L.T("选择要扫描的文件夹（深度 3，自动跳过卸载程序与依赖目录）",
                                    "Choose a folder to scan (depth 3; uninstallers and dependency folders are skipped)");
                if (d.ShowDialog(this) != DialogResult.OK) return;
                cfg.AddRoot(d.SelectedPath, 3, ScanMode.Auto);
                try { cfg.Save(); } catch { }
                Rescan();
            }
        }
    }
}
