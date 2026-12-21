// Window, input, animation clock and actions. Drawing of pages lives in Pages.cs.
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Threading;
using System.Windows.Forms;

namespace ClashPoint
{
    public partial class MainForm : Form
    {
        class Hit { public Rectangle R; public string Id; }
        class ModalInfo { public string Title, Text, Ok; public bool Danger; public Action OnOk; }

        [DllImport("dwmapi.dll")] static extern int DwmSetWindowAttribute(IntPtr hwnd, int attr, ref int val, int size);

        readonly Library lib = new Library();
        readonly List<Hit> hits = new List<Hit>();
        Rectangle hitClip; bool useClip;
        string hoverId, pressId;
        readonly Dictionary<string, float> val = new Dictionary<string, float>();
        readonly Dictionary<string, float> tgt = new Dictionary<string, float>();
        readonly System.Windows.Forms.Timer clock = new System.Windows.Forms.Timer();
        readonly System.Windows.Forms.Timer recheck = new System.Windows.Forms.Timer();

        string page = "library", backPage = "library", filter = "all", detailId;
        float scroll, scrollTarget, maxScroll, pageT = 1f, spin;
        ModalInfo modal;
        string toastText; bool toastErr; DateTime toastUntil = DateTime.MinValue;
        Job launcherJob;
        DateTime lastCheck = DateTime.MinValue;
        bool loading = true;

        readonly Dictionary<string, Image> imgs = new Dictionary<string, Image>();
        readonly HashSet<string> imgReq = new HashSet<string>();

        static readonly System.Reflection.PropertyInfo dpiProp = typeof(Control).GetProperty("DeviceDpi");
        public float S
        {
            get
            {
                try
                {
                    if (dpiProp != null) return Math.Max(1f, Convert.ToInt32(dpiProp.GetValue(this, null)) / 96f);
                    using (Graphics g = CreateGraphics()) return Math.Max(1f, g.DpiX / 96f);
                }
                catch { return 1f; }
            }
        }

        public MainForm()
        {
            SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.UserPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true);
            DoubleBuffered = true;
            FormBorderStyle = FormBorderStyle.None;
            StartPosition = FormStartPosition.CenterScreen;
            BackColor = Theme.Bg;
            Text = "ClashPoint Games";
            ClientSize = new Size(1120, 720);
            MinimumSize = new Size(900, 600);
            try { Icon = Icon.ExtractAssociatedIcon(Application.ExecutablePath); } catch { }

            clock.Interval = 15;
            clock.Tick += delegate { Tick(); };
            recheck.Interval = 60000;
            recheck.Tick += delegate
            {
                if ((DateTime.Now - lastCheck).TotalMinutes >= lib.S.CheckMinutes && !loading) RefreshAll(false);
            };
            recheck.Start();
            lib.Changed += OnLibChanged;
        }

        protected override CreateParams CreateParams
        {
            get
            {
                CreateParams cp = base.CreateParams;
                cp.Style |= 0x20000 | 0x10000; // minimise / maximise box (taskbar animations)
                cp.ClassStyle |= 0x20000;      // drop shadow
                return cp;
            }
        }

        protected override void OnHandleCreated(EventArgs e)
        {
            base.OnHandleCreated(e);
            try { int pref = 2; DwmSetWindowAttribute(Handle, 33, ref pref, 4); } catch { } // rounded corners on Windows 11
        }

        protected override void OnLoad(EventArgs e)
        {
            base.OnLoad(e);
            float s = S;
            if (s > 1.01f)
            {
                ClientSize = new Size((int)(1120 * s), (int)(720 * s));
                MinimumSize = new Size((int)(900 * s), (int)(600 * s));
                Rectangle wa = Screen.FromControl(this).WorkingArea;
                if (Width > wa.Width || Height > wa.Height) Size = new Size(Math.Min(Width, wa.Width), Math.Min(Height, wa.Height));
                CenterToScreen();
            }
        }

        protected override void OnShown(EventArgs e)
        {
            base.OnShown(e);
            new Thread(delegate ()
            {
                try { lib.LoadCatalog(); } catch (Exception ex) { Log.Write("catalog: " + ex); }
                try { Installer.CleanupAll(lib.St); } catch { }
                loading = false;
                RefreshAll(false);
            }) { IsBackground = true }.Start();
            Kick();
            string script = Util.Env("CPG_UI_SCRIPT"); // test hook: comma separated actions, e.g. card:demo,act:demo
            if (script != null)
                new Thread(delegate ()
                {
                    while (loading) Thread.Sleep(100);
                    Thread.Sleep(2500);
                    foreach (string a in script.Split(','))
                    {
                        string act = a.Trim();
                        if (act.StartsWith("wait")) { Thread.Sleep(int.Parse(act.Substring(4))); continue; }
                        OnUi(delegate () { Act(act); });
                        Thread.Sleep(900);
                    }
                }) { IsBackground = true }.Start();
        }

        void OnLibChanged()
        {
            if (!IsHandleCreated || IsDisposed) return;
            try { BeginInvoke(new Action(delegate { Kick(); Invalidate(); })); } catch { }
        }

        // ---------------------------------------------------------------- window chrome
        protected override void WndProc(ref Message m)
        {
            if (m.Msg == 0x84) // WM_NCHITTEST
            {
                long lp = m.LParam.ToInt64();
                Point pt = PointToClient(new Point((short)(lp & 0xFFFF), (short)((lp >> 16) & 0xFFFF)));
                float s = S;
                int edge = (int)(6 * s), w = ClientSize.Width, h = ClientSize.Height;
                if (WindowState != FormWindowState.Maximized)
                {
                    bool l = pt.X < edge, r = pt.X >= w - edge, t = pt.Y < edge, b = pt.Y >= h - edge;
                    if (t && l) { m.Result = (IntPtr)13; return; }
                    if (t && r) { m.Result = (IntPtr)14; return; }
                    if (b && l) { m.Result = (IntPtr)16; return; }
                    if (b && r) { m.Result = (IntPtr)17; return; }
                    if (l) { m.Result = (IntPtr)10; return; }
                    if (r) { m.Result = (IntPtr)11; return; }
                    if (t) { m.Result = (IntPtr)12; return; }
                    if (b) { m.Result = (IntPtr)15; return; }
                }
                if (pt.Y < TitleH(s) && pt.X < w - (int)(3 * 46 * s)) { m.Result = (IntPtr)2; return; }
            }
            base.WndProc(ref m);
        }

        int TitleH(float s) { return (int)(38 * s); }

        void ToggleMax()
        {
            if (WindowState == FormWindowState.Maximized) WindowState = FormWindowState.Normal;
            else { MaximizedBounds = Screen.FromControl(this).WorkingArea; WindowState = FormWindowState.Maximized; }
            Invalidate();
        }

        // ---------------------------------------------------------------- animation clock
        void Kick() { if (!clock.Enabled) clock.Start(); }

        float Anim(string key, float target)
        {
            float v;
            if (!val.TryGetValue(key, out v)) { v = target; val[key] = v; }
            tgt[key] = target;
            return v;
        }

        float Hov(string id) { return Anim("h:" + id, hoverId == id ? 1f : 0f); }

        bool AnyBusy()
        {
            if (loading) return true;
            if (launcherJob != null && !launcherJob.Finished) return true;
            foreach (Entry e in lib.Entries) if (e.Busy || e.Checking) return true;
            return false;
        }

        void Tick()
        {
            bool dirty = false;
            foreach (string k in tgt.Keys.ToList())
            {
                float v = val[k], t = tgt[k], nv = v + (t - v) * 0.24f;
                if (Math.Abs(t - nv) < 0.012f) nv = t;
                if (nv != v) { val[k] = nv; dirty = true; }
            }
            float d = scrollTarget - scroll;
            if (Math.Abs(d) > 0.4f) { scroll += d * 0.22f; dirty = true; }
            else if (scroll != scrollTarget) { scroll = scrollTarget; dirty = true; }
            if (pageT < 1f) { pageT = Math.Min(1f, pageT + 0.075f); dirty = true; }
            if (DateTime.Now < toastUntil.AddMilliseconds(400)) dirty = true;
            if (AnyBusy()) { spin += 0.09f; dirty = true; }
            if (dirty) Invalidate(); else clock.Stop();
        }

        // ---------------------------------------------------------------- hit testing
        void AddHit(Rectangle r, string id)
        {
            if (useClip) { r.Intersect(hitClip); if (r.Width <= 0 || r.Height <= 0) return; }
            hits.Add(new Hit { R = r, Id = id });
        }

        string HitAt(Point p)
        {
            for (int i = hits.Count - 1; i >= 0; i--) if (hits[i].R.Contains(p)) return hits[i].Id;
            return null;
        }

        protected override void OnMouseMove(MouseEventArgs e)
        {
            base.OnMouseMove(e);
            string h = HitAt(e.Location);
            if (h != hoverId)
            {
                hoverId = h;
                Cursor = h != null && h != "noop" ? Cursors.Hand : Cursors.Default;
                Kick(); Invalidate();
            }
        }

        protected override void OnMouseLeave(EventArgs e)
        {
            base.OnMouseLeave(e);
            if (hoverId != null) { hoverId = null; Kick(); Invalidate(); }
        }

        protected override void OnMouseDown(MouseEventArgs e)
        {
            base.OnMouseDown(e);
            if (e.Button == MouseButtons.Left) pressId = HitAt(e.Location);
        }

        protected override void OnMouseUp(MouseEventArgs e)
        {
            base.OnMouseUp(e);
            string id = HitAt(e.Location);
            if (e.Button == MouseButtons.Left && id != null && id == pressId) Act(id);
            pressId = null;
        }

        protected override void OnMouseDoubleClick(MouseEventArgs e)
        {
            base.OnMouseDoubleClick(e);
        }

        protected override void OnMouseWheel(MouseEventArgs e)
        {
            base.OnMouseWheel(e);
            if (modal != null) return;
            scrollTarget = Math.Max(0, Math.Min(maxScroll, scrollTarget - e.Delta * 0.75f * S));
            Kick();
        }

        protected override void OnKeyDown(KeyEventArgs e)
        {
            base.OnKeyDown(e);
            if (e.KeyCode == Keys.Escape)
            {
                if (modal != null) { modal = null; Invalidate(); }
                else if (page == "detail") Go(backPage);
            }
            else if (e.KeyCode == Keys.F5 || (e.Control && e.KeyCode == Keys.R)) RefreshAll(true);
            else if (e.KeyCode == Keys.PageDown) { scrollTarget = Math.Min(maxScroll, scrollTarget + ClientSize.Height * 0.8f); Kick(); }
            else if (e.KeyCode == Keys.PageUp) { scrollTarget = Math.Max(0, scrollTarget - ClientSize.Height * 0.8f); Kick(); }
        }

        // ---------------------------------------------------------------- navigation + toasts
        void Go(string p)
        {
            if (p == page) return;
            page = p;
            scroll = scrollTarget = 0;
            pageT = 0f;
            Kick(); Invalidate();
        }

        void OpenDetail(string id)
        {
            backPage = page == "detail" ? backPage : page;
            detailId = id;
            page = "detail";
            scroll = scrollTarget = 0;
            pageT = 0f;
            Kick(); Invalidate();
        }

        void Toast(string text, bool err)
        {
            toastText = text; toastErr = err; toastUntil = DateTime.Now.AddSeconds(err ? 6 : 3.5);
            Kick(); Invalidate();
        }

        void OnUi(Action a)
        {
            if (!IsHandleCreated || IsDisposed) return;
            try { BeginInvoke(a); } catch { }
        }

        // ---------------------------------------------------------------- actions
        void Act(string id)
        {
            int c = id.IndexOf(':');
            string k = c < 0 ? id : id.Substring(0, c), v = c < 0 ? "" : id.Substring(c + 1);
            Entry e = (k == "act" || k == "card" || k == "cancel" || k == "retry" || k == "open" || k == "repair" || k == "uninstall" || k == "web" || k == "steam") ? lib.Find(v) : null;
            switch (k)
            {
                case "w":
                    if (v == "min") WindowState = FormWindowState.Minimized;
                    else if (v == "max") ToggleMax();
                    else Close();
                    break;
                case "modal":
                    {
                        ModalInfo m = modal; modal = null;
                        if (v == "ok" && m != null && m.OnOk != null) m.OnOk();
                        Invalidate();
                        break;
                    }
                case "nav": Go(v); break;
                case "f": filter = v; scroll = scrollTarget = 0; Invalidate(); break;
                case "card": if (e != null) OpenDetail(e.P.Id); break;
                case "back": Go(backPage); break;
                case "act": if (e != null) Primary(e); break;
                case "cancel": if (e != null && e.Job != null) { e.Job.Cancelled = true; Toast("Cancelled", false); } break;
                case "retry":
                    if (e != null) new Thread(delegate () { lib.CheckOne(e); }) { IsBackground = true }.Start();
                    break;
                case "open":
                    if (e != null && e.Inst != null) Shell(e.Inst.Dir);
                    break;
                case "repair":
                    if (e != null && e.Latest != null) { lib.Install(e); Toast("Reinstalling " + e.P.Name, false); }
                    break;
                case "uninstall":
                    if (e != null) AskUninstall(e);
                    break;
                case "web": if (e != null && e.P.Website != null) Shell(e.P.Website); break;
                case "steam": if (e != null && e.P.Steam != null) Shell(e.P.Steam); break;
                case "set": Setting(v); break;
                case "launcher": UpdateLauncher(); break;
                case "refresh": RefreshAll(true); break;
                case "size": { string[] wh = v.Split('x'); ClientSize = new Size(int.Parse(wh[0]), int.Parse(wh[1])); break; } // test hook
            }
            Kick(); Invalidate();
        }

        void Shell(string target)
        {
            try { Process.Start(new ProcessStartInfo(target) { UseShellExecute = true }); }
            catch (Exception ex) { Toast("Couldn't open that: " + ex.Message, true); }
        }

        void Primary(Entry e)
        {
            if (e.Busy || e.Running) return;
            if (e.Inst != null && !e.UpdateAvailable)
            {
                try
                {
                    Runner.Launch(e.Inst, e.P.Args);
                    Toast("Starting " + e.P.Name, false);
                    if (!lib.S.KeepOpen)
                    {
                        System.Windows.Forms.Timer t = new System.Windows.Forms.Timer { Interval = 900 };
                        t.Tick += delegate { t.Stop(); Close(); };
                        t.Start();
                    }
                }
                catch (Exception ex) { e.LastError = ex.Message; Toast(ex.Message, true); }
                return;
            }
            if (e.Latest != null) lib.Install(e);
        }

        void AskUninstall(Entry e)
        {
            modal = new ModalInfo
            {
                Title = "Uninstall " + e.P.Name + "?",
                Text = "This removes the program files from this PC. Saves and settings the program keeps elsewhere (like Documents or AppData) aren't touched.",
                Ok = "Uninstall", Danger = true,
                OnOk = delegate ()
                {
                    try { lib.Uninstall(e); Toast(e.P.Name + " was uninstalled", false); if (e.P.Orphan && page == "detail") Go(backPage); }
                    catch (Exception ex) { Toast(ex.Message, true); }
                }
            };
        }

        void Setting(string v)
        {
            Settings s = lib.S;
            switch (v)
            {
                case "keepopen": s.KeepOpen = !s.KeepOpen; s.Save(); break;
                case "pre":
                    s.Prerelease = !s.Prerelease; s.Save();
                    RefreshAll(true);
                    break;
                case "folder":
                    using (FolderBrowserDialog d = new FolderBrowserDialog())
                    {
                        d.Description = "Choose where new installs go. Programs that are already installed stay where they are.";
                        d.SelectedPath = s.InstallRoot;
                        if (d.ShowDialog(this) == DialogResult.OK)
                        {
                            s.InstallRoot = d.SelectedPath; s.Save();
                            Toast("New installs will go to " + d.SelectedPath, false);
                        }
                    }
                    break;
                case "token":
                    using (TokenDialog d = new TokenDialog(s.Token))
                    {
                        if (d.ShowDialog(this) == DialogResult.OK)
                        {
                            s.Token = d.Value; s.Save();
                            Toast(string.IsNullOrEmpty(d.Value) ? "GitHub token removed" : "GitHub token saved", false);
                            RefreshAll(true);
                        }
                    }
                    break;
                case "data": Directory.CreateDirectory(Paths.Data); Shell(Paths.Data); break;
                case "log":
                    {
                        string f = Path.Combine(Paths.Data, "log.txt");
                        if (File.Exists(f)) Shell(f); else Toast("No log yet. Nothing has gone wrong.", false);
                        break;
                    }
            }
        }

        void RefreshAll(bool manual)
        {
            lastCheck = DateTime.Now;
            new Thread(delegate ()
            {
                try
                {
                    if (manual) lib.LoadCatalog();
                    lib.CheckAll();
                    if (manual)
                    {
                        int n = lib.Entries.Count(x => x.UpdateAvailable);
                        bool fail = lib.CatalogError != null || lib.Entries.Any(x => x.CheckError != null && x.Latest == null);
                        OnUi(delegate ()
                        {
                            if (fail) Toast("Some information couldn't be refreshed. " + (lib.CatalogError ?? lib.Entries.First(x => x.CheckError != null && x.Latest == null).CheckError), true);
                            else Toast(n > 0 ? n + (n == 1 ? " update available" : " updates available") : "Everything is up to date", false);
                        });
                    }
                }
                catch (Exception ex) { Log.Write("refresh: " + ex); }
                OnUi(delegate () { Kick(); Invalidate(); });
            }) { IsBackground = true }.Start();
            Kick();
        }

        void UpdateLauncher()
        {
            if (launcherJob != null && !launcherJob.Finished) return;
            Release r = lib.LauncherLatest;
            if (r == null || !SelfUpdate.IsNewer(r)) { Toast("The launcher is up to date", false); return; }
            Job job = launcherJob = new Job();
            new Thread(delegate ()
            {
                try
                {
                    SelfUpdate.Apply(r, lib.S, job);
                    job.Finished = true;
                    OnUi(delegate () { Application.Exit(); });
                }
                catch (Exception ex)
                {
                    Log.Write("self-update: " + ex);
                    job.Error = ex.Message; job.Finished = true;
                    OnUi(delegate () { Toast(ex.Message, true); });
                }
            }) { IsBackground = true }.Start();
            Kick();
        }

        // ---------------------------------------------------------------- remote images (banners / icons from the catalog)
        Image GetImage(string url)
        {
            if (string.IsNullOrEmpty(url)) return null;
            lock (imgs)
            {
                Image img;
                if (imgs.TryGetValue(url, out img)) return img;
                if (imgReq.Contains(url)) return null;
                imgReq.Add(url);
            }
            new Thread(delegate ()
            {
                Image loaded = null;
                try
                {
                    Directory.CreateDirectory(Paths.Art);
                    string f = Path.Combine(Paths.Art, Math.Abs(url.GetHashCode()).ToString() + ".img");
                    if (!File.Exists(f) || new FileInfo(f).Length == 0)
                    {
                        Job j = new Job();
                        Net.Download(url, "image/*", null, f + ".part", j);
                        if (File.Exists(f)) File.Delete(f);
                        File.Move(f + ".part", f);
                    }
                    if (new FileInfo(f).Length < 6 * 1024 * 1024)
                        using (Image raw = Image.FromFile(f)) loaded = new Bitmap(raw);
                }
                catch (Exception ex) { Log.Write("image " + url + ": " + ex.Message); }
                lock (imgs) imgs[url] = loaded;
                OnUi(delegate () { Kick(); Invalidate(); });
            }) { IsBackground = true }.Start();
            return null;
        }
    }

    // Small dark dialog for the optional GitHub token.
    class TokenDialog : Form
    {
        readonly TextBox box = new TextBox();
        public string Value { get { return box.Text.Trim(); } }

        public TokenDialog(string current)
        {
            Text = "GitHub token";
            FormBorderStyle = FormBorderStyle.FixedDialog;
            MaximizeBox = false; MinimizeBox = false; ShowInTaskbar = false;
            StartPosition = FormStartPosition.CenterParent;
            BackColor = Theme.Card; ForeColor = Theme.Text;
            ClientSize = new Size(460, 190);
            Font = new Font("Segoe UI", 9f);
            Label l = new Label
            {
                Left = 18, Top = 16, Width = 424, Height = 60, ForeColor = Theme.Muted,
                Text = "Optional. A personal access token raises GitHub's hourly request limit and lets the launcher install from private repositories. It is stored encrypted for your Windows account and only ever sent to GitHub."
            };
            box.Left = 18; box.Top = 86; box.Width = 424; box.UseSystemPasswordChar = true; box.Text = current ?? "";
            box.BackColor = Theme.CardHi; box.ForeColor = Theme.Text; box.BorderStyle = BorderStyle.FixedSingle;
            Button ok = new Button { Text = "Save", Left = 262, Top = 134, Width = 84, Height = 32, DialogResult = DialogResult.OK, FlatStyle = FlatStyle.Flat, BackColor = Theme.Accent, ForeColor = Color.White };
            Button cancel = new Button { Text = "Cancel", Left = 358, Top = 134, Width = 84, Height = 32, DialogResult = DialogResult.Cancel, FlatStyle = FlatStyle.Flat, BackColor = Theme.CardHi, ForeColor = Theme.Text };
            ok.FlatAppearance.BorderSize = 0; cancel.FlatAppearance.BorderSize = 0;
            Controls.AddRange(new Control[] { l, box, ok, cancel });
            AcceptButton = ok; CancelButton = cancel;
        }
    }
}
