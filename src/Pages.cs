// Painting: sidebar, title bar, library grid, project page, settings, toast and modal.
using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Text;
using System.Globalization;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;
using System.Windows.Forms;

namespace ClashPoint
{
    public partial class MainForm
    {
        enum Bs { Accent, Light, Ghost, Danger, Off }

        static Font Fn(float px, int weight, float s) { return Gfx.Font(px * s, weight); }
        static float Ease(float t) { t = Math.Max(0, Math.Min(1, t)); return 1 - (1 - t) * (1 - t) * (1 - t); }
        static RectangleF RF(float x, float y, float w, float h) { return new RectangleF(x, y, w, h); }

        protected override void OnPaint(PaintEventArgs pe)
        {
            Graphics g = pe.Graphics;
            g.SmoothingMode = SmoothingMode.AntiAlias;
            g.InterpolationMode = InterpolationMode.HighQualityBicubic;
            g.PixelOffsetMode = PixelOffsetMode.HighQuality;
            g.TextRenderingHint = TextRenderingHint.ClearTypeGridFit;

            float s = S;
            int W = ClientSize.Width, H = ClientSize.Height;
            hits.Clear(); useClip = false;
            g.Clear(Theme.Bg);

            int sideW = (int)(240 * s), titleH = TitleH(s);
            Rectangle content = new Rectangle(sideW, titleH, W - sideW, H - titleH);

            Entry de = page == "detail" ? lib.Find(detailId) : null;
            Color amb = de != null ? Theme.Hex(de.P.Accent) : Theme.Accent;
            DrawAmbient(g, content, amb);

            g.SetClip(content);
            useClip = true; hitClip = content;
            float contentH = 0;
            if (page == "library") contentH = PageLibrary(g, content, s, false);
            else if (page == "installed") contentH = PageLibrary(g, content, s, true);
            else if (page == "detail") contentH = PageDetail(g, content, s);
            else contentH = PageSettings(g, content, s);
            useClip = false;
            if (pageT < 1f) using (SolidBrush fade = new SolidBrush(Color.FromArgb((int)((1 - Ease(pageT)) * 235), Theme.Bg))) g.FillRectangle(fade, content);
            g.ResetClip();

            maxScroll = Math.Max(0, contentH - content.Height);
            if (scrollTarget > maxScroll) scrollTarget = maxScroll;
            if (scroll > maxScroll) scroll = maxScroll;
            if (maxScroll > 0)
            {
                float th = Math.Max(40 * s, content.Height * content.Height / contentH);
                float ty = content.Y + (content.Height - th) * (scroll / maxScroll);
                Gfx.Fill(g, Theme.White(36), RF(W - 8 * s, ty, 4 * s, th), 2 * s);
            }

            DrawSidebar(g, s, sideW, H);
            DrawTitle(g, s, sideW, W, titleH);
            DrawToast(g, s, content);
            if (modal != null) DrawModal(g, s, W, H);
            if (WindowState != FormWindowState.Maximized)
                using (Pen p = new Pen(Theme.White(22), 1f)) g.DrawRectangle(p, 0, 0, W - 1, H - 1);
        }

        void DrawAmbient(Graphics g, Rectangle c, Color accent)
        {
            float rad = Math.Max(c.Width, c.Height) * 0.75f;
            float cx = c.Right - c.Width * 0.12f, cy = c.Y - c.Height * 0.12f;
            GraphicsState st = g.Save();
            g.SetClip(c);
            using (GraphicsPath gp = new GraphicsPath())
            {
                gp.AddEllipse(cx - rad, cy - rad, rad * 2, rad * 2);
                using (PathGradientBrush pb = new PathGradientBrush(gp))
                {
                    pb.CenterColor = Theme.A(accent, 46);
                    pb.SurroundColors = new Color[] { Theme.A(accent, 0) };
                    g.FillPath(pb, gp);
                }
            }
            g.Restore(st);
        }

        // ================================================================= buttons / bits
        void Btn(Graphics g, RectangleF r, string label, string id, Bs st, Color acc, string icon, float s)
        {
            bool on = st != Bs.Off;
            float h = on ? Hov(id) : 0f;
            RectangleF q = new RectangleF(r.X, r.Y - h * 1.5f * s, r.Width, r.Height);
            Color fill, fg, line = Color.Transparent;
            switch (st)
            {
                case Bs.Accent: fill = Theme.Mix(acc, Color.White, h * 0.16f); fg = Color.White; break;
                case Bs.Light: fill = Theme.Mix(Color.FromArgb(236, 239, 245), Color.White, h); fg = Color.FromArgb(255, 14, 16, 22); break;
                case Bs.Danger: fill = Theme.A(Theme.Red, (int)(20 + h * 26)); fg = Theme.Red; line = Theme.A(Theme.Red, 50); break;
                case Bs.Ghost: fill = Theme.White((int)(14 + h * 16)); fg = Theme.Text; line = Theme.White(28); break;
                default: fill = Theme.White(9); fg = Theme.Faint; break;
            }
            if (st == Bs.Accent && h > 0.01f) Gfx.Shadow(g, q, q.Height / 2, 10 * s, (int)(70 * h));
            Gfx.Fill(g, fill, q, q.Height / 2);
            if (line != Color.Transparent) Gfx.Stroke(g, line, 1f, q, q.Height / 2);
            Font f = Fn(13, 1, s);
            float tw = Gfx.TextW(g, label, f), iw = icon != null ? 16 * s + 8 * s : 0;
            float x = q.X + (q.Width - tw - iw) / 2;
            if (icon != null) { Gfx.Icon(g, icon, RF(x, q.Y + (q.Height - 15 * s) / 2, 15 * s, 15 * s), fg, 1.8f * s); x += iw; }
            Gfx.Text(g, label, f, fg, RF(x, q.Y, tw + 8 * s, q.Height), Ha.Left, true, true);
            if (on) AddHit(Rectangle.Round(r), id);
        }

        void Toggle(Graphics g, RectangleF r, bool on, string id, float s)
        {
            float t = Anim("tg:" + id, on ? 1f : 0f), h = Hov(id);
            Color track = Theme.Mix(Theme.White(40 + (int)(h * 20)), Theme.Accent, t);
            Gfx.Fill(g, Theme.Mix(Color.FromArgb(255, 52, 56, 68), Theme.Accent, t), r, r.Height / 2);
            float k = r.Height - 6 * s;
            float kx = r.X + 3 * s + (r.Width - k - 6 * s) * t;
            using (SolidBrush b = new SolidBrush(Color.White)) g.FillEllipse(b, kx, r.Y + 3 * s, k, k);
            AddHit(Rectangle.Round(RF(r.X - 6 * s, r.Y - 6 * s, r.Width + 12 * s, r.Height + 12 * s)), id);
        }

        void Chip(Graphics g, RectangleF r, string text, Color fill, Color fg, float s)
        {
            Gfx.Fill(g, fill, r, r.Height / 2);
            Gfx.Text(g, text, Fn(11, 2, s), fg, r, Ha.Center, true, true);
        }

        float ChipW(Graphics g, string t, float s) { return Gfx.TextW(g, t, Fn(11, 2, s)) + 20 * s; }

        void Spinner(Graphics g, RectangleF r, Color c, float s)
        {
            using (Pen p = new Pen(c, 2.2f * s))
            {
                p.StartCap = p.EndCap = LineCap.Round;
                g.DrawArc(p, r, spin * 57.3f * 2f, 100);
            }
        }

        // ================================================================= status helpers
        void PrimaryState(Entry e, out string label, out Bs st, out string id)
        {
            id = "act:" + e.P.Id;
            if (e.Running) { label = "Running"; st = Bs.Off; }
            else if (e.P.ComingSoon && e.Inst == null) { label = "Coming soon"; st = Bs.Off; }
            else if (e.Inst != null) { if (e.UpdateAvailable) { label = "Update"; st = Bs.Accent; } else { label = "Play"; st = Bs.Light; } }
            else if (e.Latest != null) { label = "Install"; st = Bs.Accent; }
            else if (e.Checking || loading) { label = "Checking"; st = Bs.Off; }
            else if (!e.P.HasSource) { label = "Soon"; st = Bs.Off; }
            else { label = "Retry"; st = Bs.Ghost; id = "retry:" + e.P.Id; }
        }

        void StatusOf(Entry e, out string text, out Color dot)
        {
            if (e.LastError != null) { text = "Failed: " + e.LastError; dot = Theme.Red; return; }
            if (e.Running) { text = "Running"; dot = Theme.Green; return; }
            if (e.P.ComingSoon && e.Inst == null) { text = "Coming soon"; dot = Theme.Faint; return; }
            if (e.Inst != null)
            {
                bool offline = e.CheckError != null && e.Latest == null;
                if (e.UpdateAvailable) { text = "Update to " + e.Latest.Tag; dot = Theme.Amber; }
                else { text = "Installed  " + e.Inst.Version + (offline ? "  (offline)" : ""); dot = Theme.Green; }
                return;
            }
            if (e.Checking || loading) { text = "Checking..."; dot = Theme.Faint; return; }
            if (e.Latest != null) { text = e.Latest.Tag + (e.Latest.Size > 0 ? "  " + Util.Bytes(e.Latest.Size) : ""); dot = Theme.Faint; return; }
            if (e.CheckError != null) { text = "Can't check: " + e.CheckError; dot = Theme.Amber; return; }
            text = "Not available yet"; dot = Theme.Faint;
        }

        void DrawProgress(Graphics g, RectangleF r, Entry e, Color acc, float s, string key)
        {
            Job j = e.Job;
            if (j == null) return;
            string phase = j.Phase ?? "";
            long done = j.Done, total = j.Total;
            string txt = phase;
            if ((phase == "Downloading" || phase == "Installing") && total > 0)
                txt = phase + "   " + (int)(100.0 * done / total) + "%   " + Util.Bytes(done) + " / " + Util.Bytes(total);
            else if (phase == "Downloading") txt = phase + "   " + Util.Bytes(done);
            bool cancel = phase == "Downloading";
            Gfx.Text(g, txt, Fn(12, 0, s), Theme.Muted, RF(r.X, r.Y, r.Width - (cancel ? 78 * s : 0), 18 * s), Ha.Left, false, true);
            if (cancel) Btn(g, RF(r.Right - 70 * s, r.Y - 5 * s, 70 * s, 26 * s), "Cancel", "cancel:" + e.P.Id, Bs.Ghost, acc, null, s);
            RectangleF track = RF(r.X, r.Y + 25 * s, r.Width, 6 * s);
            Gfx.Fill(g, Theme.White(22), track, 3 * s);
            bool known = total > 0 && (phase == "Downloading" || phase == "Installing");
            if (known)
            {
                float f = Anim("pr:" + key, (float)Math.Min(1.0, (double)done / total));
                if (f > 0.004f) Gfx.Fill(g, acc, RF(track.X, track.Y, Math.Max(track.Height, track.Width * f), track.Height), 3 * s);
            }
            else
            {
                float seg = track.Width * 0.3f, pos = (float)((Math.Sin(spin * 1.3) + 1) / 2) * (track.Width - seg);
                Gfx.Fill(g, acc, RF(track.X + pos, track.Y, seg, track.Height), 3 * s);
            }
        }

        // ================================================================= library grid
        float PageLibrary(Graphics g, Rectangle c, float s, bool installedOnly)
        {
            float pad = 36 * s, x0 = c.X + pad, w = c.Width - 2 * pad;
            float top = c.Y - scroll, y = top + 30 * s;
            Gfx.Text(g, installedOnly ? "Installed" : "Library", Fn(30, 2, s), Theme.Text, RF(x0, y, w * 0.6f, 40 * s), Ha.Left, false, true);

            List<Entry> all = lib.Entries.Where(e => !installedOnly || e.Inst != null).ToList();
            List<Entry> list = all.Where(e => filter == "all" || (filter == "game" ? e.P.Kind == "game" : e.P.Kind != "game")).ToList();
            int updates = lib.Entries.Count(e => e.UpdateAvailable);
            string sub;
            if (loading && lib.Entries.Count == 0) sub = "Loading projects...";
            else
            {
                sub = all.Count + (all.Count == 1 ? " project" : " projects");
                if (!installedOnly) sub += "  -  " + lib.Entries.Count(e => e.Inst != null) + " installed";
                if (lib.CatalogSourceIsOffline) sub += "  -  offline, showing the saved list";
            }
            Gfx.Text(g, sub, Fn(13, 0, s), Theme.Muted, RF(x0, y + 44 * s, w * 0.7f, 20 * s), Ha.Left, false, true);
            if (updates > 0)
            {
                float sw = Gfx.TextW(g, sub, Fn(13, 0, s));
                Gfx.Text(g, "  -  " + updates + (updates == 1 ? " update available" : " updates available"), Fn(13, 1, s), Theme.Amber, RF(x0 + sw + 4 * s, y + 44 * s, 300 * s, 20 * s), Ha.Left, false, true);
            }

            // filter chips
            string[] fid = { "all", "game", "app" }, flab = { "All", "Games", "Apps" };
            float cx = x0 + w;
            for (int i = 2; i >= 0; i--)
            {
                float cw = Gfx.TextW(g, flab[i], Fn(13, 1, s)) + 32 * s;
                RectangleF cr = RF(cx - cw, y + 6 * s, cw, 34 * s);
                bool act = filter == fid[i];
                float h = Hov("f:" + fid[i]);
                Gfx.Fill(g, act ? Theme.White(30) : Theme.White((int)(h * 14)), cr, 17 * s);
                Gfx.Text(g, flab[i], Fn(13, 1, s), act ? Theme.Text : Theme.Muted, cr, Ha.Center, true, true);
                AddHit(Rectangle.Round(cr), "f:" + fid[i]);
                cx -= cw + 6 * s;
            }
            y += 96 * s;

            if (list.Count == 0)
            {
                string msg = loading ? "Loading..." : installedOnly ? "Nothing installed yet" : "Nothing here yet";
                string hint = loading ? "" : installedOnly ? "Install something from the library and it will show up here." : "Projects appear here as they are added to the catalog.";
                RectangleF box = RF(x0, y, w, 190 * s);
                Gfx.Fill(g, Theme.White(8), box, 18 * s);
                Gfx.Stroke(g, Theme.White(16), 1f, box, 18 * s);
                if (loading) Spinner(g, RF(box.X + box.Width / 2 - 14 * s, box.Y + 40 * s, 28 * s, 28 * s), Theme.Accent, s);
                Gfx.Text(g, msg, Fn(18, 1, s), Theme.Text, RF(box.X, box.Y + 78 * s, box.Width, 28 * s), Ha.Center, false, true);
                Gfx.Text(g, hint, Fn(13, 0, s), Theme.Muted, RF(box.X, box.Y + 110 * s, box.Width, 22 * s), Ha.Center, false, true);
                if (installedOnly && !loading) Btn(g, RF(box.X + box.Width / 2 - 70 * s, box.Y + 138 * s, 140 * s, 36 * s), "Browse library", "nav:library", Bs.Ghost, Theme.Accent, null, s);
                return y + 190 * s + pad - top;
            }

            float gap = 20 * s, minW = 280 * s;
            int cols = Math.Max(1, (int)((w + gap) / (minW + gap)));
            float cwid = (w - (cols - 1) * gap) / cols, chei = 284 * s;
            for (int i = 0; i < list.Count; i++)
            {
                int col = i % cols, row = i / cols;
                DrawCard(g, RF(x0 + col * (cwid + gap), y + row * (chei + gap), cwid, chei), list[i], s);
            }
            int rows = (list.Count + cols - 1) / cols;
            return y + rows * (chei + gap) - gap + pad + 10 * s - top;
        }

        void DrawCard(Graphics g, RectangleF r, Entry e, float s)
        {
            Project p = e.P;
            string cid = "card:" + p.Id;
            float h = Hov(cid);
            Color acc = Theme.Hex(p.Accent);
            RectangleF rr = RF(r.X, r.Y - h * 3 * s, r.Width, r.Height);
            Color body = Theme.Mix(Theme.Card, Theme.CardHi, h);
            Gfx.Shadow(g, rr, 18 * s, 18 * s, 70 + (int)(h * 70));
            Gfx.Fill(g, body, rr, 18 * s);

            RectangleF art = RF(rr.X, rr.Y, rr.Width, 128 * s);
            GraphicsState st = g.Save();
            using (GraphicsPath cp = Gfx.RR(rr, 18 * s))
            {
                g.SetClip(cp, CombineMode.Intersect);
                Image banner = GetImage(p.Banner);
                if (banner != null) Gfx.DrawCover(g, banner, art, 1f + h * 0.05f);
                else Gfx.Art(g, art, acc, p.Id, Gfx.Mono(p.Name), 1f + h * 0.05f);
                Gfx.FadeDown(g, RF(art.X, art.Bottom - 56 * s, art.Width, 58 * s), body, 255);
            }
            g.Restore(st);
            Gfx.Stroke(g, Theme.White((int)(14 + h * 20)), 1f, rr, 18 * s);

            // chips on the banner
            string kind = p.Kind == "game" ? "GAME" : p.Kind == "tool" ? "TOOL" : "APP";
            float kw = ChipW(g, kind, s);
            Chip(g, RF(rr.X + 14 * s, rr.Y + 14 * s, kw, 22 * s), kind, Theme.A(Color.Black, 110), Theme.White(230), s);
            if (e.UpdateAvailable) { float uw = ChipW(g, "UPDATE", s); Chip(g, RF(rr.Right - uw - 14 * s, rr.Y + 14 * s, uw, 22 * s), "UPDATE", Theme.Amber, Color.FromArgb(255, 30, 20, 0), s); }
            else if (!string.IsNullOrEmpty(p.Badge)) { string b = p.Badge.ToUpperInvariant(); float bw = ChipW(g, b, s); Chip(g, RF(rr.Right - bw - 14 * s, rr.Y + 14 * s, bw, 22 * s), b, Theme.A(Color.Black, 110), Theme.White(230), s); }

            RectangleF icon = RF(rr.X + 16 * s, art.Bottom - 24 * s, 48 * s, 48 * s);
            Gfx.IconTile(g, icon, acc, p.Name, GetImage(p.Icon));
            float tx = icon.Right + 12 * s;
            Gfx.Text(g, p.Name, Fn(16, 2, s), Theme.Text, RF(tx, art.Bottom + 4 * s, rr.Right - tx - 14 * s, 24 * s), Ha.Left, false, true);
            string sub = p.Kind == "game" ? "Game" : p.Kind == "tool" ? "Tool" : "App";
            Gfx.Text(g, sub, Fn(12, 0, s), Theme.Faint, RF(tx, art.Bottom + 25 * s, rr.Right - tx - 14 * s, 18 * s), Ha.Left, false, true);
            Gfx.Text(g, p.Tagline, Fn(13, 0, s), Theme.Muted, RF(rr.X + 16 * s, art.Bottom + 52 * s, rr.Width - 32 * s, 38 * s), Ha.Left, false, false);
            AddHit(Rectangle.Round(rr), cid);

            float by = rr.Bottom - 16 * s - 36 * s;
            if (e.Busy)
            {
                DrawProgress(g, RF(rr.X + 16 * s, by + 2 * s, rr.Width - 32 * s, 34 * s), e, acc, s, "c" + p.Id);
                return;
            }
            string label, id; Bs bst;
            PrimaryState(e, out label, out bst, out id);
            float bw2 = Math.Max(86 * s, Gfx.TextW(g, label, Fn(13, 1, s)) + 36 * s);
            RectangleF btn = RF(rr.Right - 16 * s - bw2, by, bw2, 36 * s);
            Btn(g, btn, label, id, bst, acc, null, s);
            string stText; Color dot;
            StatusOf(e, out stText, out dot);
            using (SolidBrush b = new SolidBrush(dot)) g.FillEllipse(b, rr.X + 16 * s, by + 14 * s, 8 * s, 8 * s);
            Gfx.Text(g, stText, Fn(12, 0, s), Theme.Muted, RF(rr.X + 30 * s, by, btn.X - rr.X - 40 * s, 36 * s), Ha.Left, true, true);
        }

        // ================================================================= project page
        float PageDetail(Graphics g, Rectangle c, float s)
        {
            Entry e = lib.Find(detailId);
            if (e == null) { page = backPage; return 0; }
            Project p = e.P;
            Color acc = Theme.Hex(p.Accent);
            float pad = 36 * s, x0 = c.X + pad, w = c.Width - 2 * pad;
            float top = c.Y - scroll, y = top + 22 * s;

            Btn(g, RF(x0, y, 118 * s, 34 * s), backPage == "installed" ? "Installed" : "Library", "back", Bs.Ghost, acc, "back", s);
            y += 50 * s;

            RectangleF hero = RF(x0, y, w, 232 * s);
            Gfx.Shadow(g, hero, 22 * s, 20 * s, 80);
            GraphicsState st = g.Save();
            using (GraphicsPath cp = Gfx.RR(hero, 22 * s))
            {
                g.SetClip(cp, CombineMode.Intersect);
                Image banner = GetImage(p.Banner);
                if (banner != null) Gfx.DrawCover(g, banner, hero, 1f);
                else Gfx.Art(g, hero, acc, p.Id, Gfx.Mono(p.Name), 1f);
                Gfx.FadeDown(g, RF(hero.X, hero.Y + hero.Height * 0.3f, hero.Width, hero.Height * 0.71f), Color.Black, 205);
            }
            g.Restore(st);
            Gfx.Stroke(g, Theme.White(24), 1f, hero, 22 * s);

            string kind = p.Kind == "game" ? "GAME" : p.Kind == "tool" ? "TOOL" : "APP";
            Chip(g, RF(hero.X + 20 * s, hero.Y + 18 * s, ChipW(g, kind, s), 24 * s), kind, Theme.A(Color.Black, 120), Theme.White(235), s);
            if (!string.IsNullOrEmpty(p.Badge)) { string b = p.Badge.ToUpperInvariant(); float bw = ChipW(g, b, s); Chip(g, RF(hero.Right - bw - 20 * s, hero.Y + 18 * s, bw, 24 * s), b, Theme.A(Color.Black, 120), Theme.White(235), s); }

            RectangleF icon = RF(hero.X + 28 * s, hero.Bottom - 28 * s - 84 * s, 84 * s, 84 * s);
            Gfx.IconTile(g, icon, acc, p.Name, GetImage(p.Icon));
            float tx = icon.Right + 22 * s;
            Gfx.Text(g, p.Name, Fn(32, 2, s), Color.White, RF(tx, icon.Y + 4 * s, hero.Right - tx - 24 * s, 42 * s), Ha.Left, false, true);
            Gfx.Text(g, p.Tagline, Fn(15, 0, s), Theme.White(205), RF(tx, icon.Y + 48 * s, hero.Right - tx - 24 * s, 36 * s), Ha.Left, false, false);
            y = hero.Bottom + 26 * s;

            bool stack = w < 740 * s;
            float rw = stack ? w : 340 * s, lw = stack ? w : w - rw - 26 * s;
            float panelX = stack ? x0 : x0 + lw + 26 * s;
            float ph = DrawPanel(g, e, RF(panelX, y, rw, 0), s, true);
            float leftY = stack ? y + ph + 22 * s : y;
            DrawPanel(g, e, RF(panelX, y, rw, ph), s, false);
            float leftBottom = DrawAbout(g, e, x0, leftY, lw, s);
            float bottom = Math.Max(leftBottom, y + ph);
            return bottom + pad - top;
        }

        float DrawAbout(Graphics g, Entry e, float x, float y, float w, float s)
        {
            Project p = e.P;
            Gfx.Text(g, "About", Fn(18, 2, s), Theme.Text, RF(x, y, w, 26 * s), Ha.Left, false, true);
            y += 34 * s;
            string desc = string.IsNullOrWhiteSpace(p.Description) ? (string.IsNullOrWhiteSpace(p.Tagline) ? "No description yet." : p.Tagline) : p.Description;
            Font df = Fn(14, 0, s);
            float dh = Gfx.TextH(g, desc, df, w);
            Gfx.Text(g, desc, df, Theme.White(205), RF(x, y, w, dh + 6 * s), Ha.Left, false, false);
            y += dh + 28 * s;
            if (e.Latest != null)
            {
                string head = "What's new  " + e.Latest.Tag;
                string date = FmtDate(e.Latest.Published);
                Gfx.Text(g, head, Fn(18, 2, s), Theme.Text, RF(x, y, w, 26 * s), Ha.Left, false, true);
                if (date != "")
                {
                    float hw = Gfx.TextW(g, head, Fn(18, 2, s));
                    Gfx.Text(g, "  " + date, Fn(13, 0, s), Theme.Faint, RF(x + hw + 4 * s, y + 4 * s, 200 * s, 20 * s), Ha.Left, false, true);
                }
                y += 34 * s;
                string notes = CleanNotes(e.Latest.Notes);
                if (notes == "") notes = "No release notes were published for this version.";
                Font nf = Fn(13.5f, 0, s);
                float nh = Gfx.TextH(g, notes, nf, w - 36 * s);
                RectangleF box = RF(x, y, w, nh + 32 * s);
                Gfx.Fill(g, Theme.White(8), box, 14 * s);
                Gfx.Stroke(g, Theme.White(16), 1f, box, 14 * s);
                Gfx.Text(g, notes, nf, Theme.Muted, RF(x + 18 * s, y + 16 * s, w - 36 * s, nh + 6 * s), Ha.Left, false, false);
                y += nh + 32 * s;
            }
            return y;
        }

        // dry = measure only; returns the panel height
        float DrawPanel(Graphics g, Entry e, RectangleF r, float s, bool dry)
        {
            Project p = e.P;
            Color acc = Theme.Hex(p.Accent);
            float padX = 22 * s, y = 22 * s;
            float x = r.X + padX, w = r.Width - 2 * padX;
            float oy = r.Y;
            if (!dry)
            {
                Gfx.Shadow(g, r, 20 * s, 16 * s, 60);
                Gfx.Fill(g, Theme.Card, r, 20 * s);
                Gfx.Stroke(g, Theme.White(18), 1f, r, 20 * s);
            }
            // primary action / progress
            if (e.Busy)
            {
                if (!dry) DrawProgress(g, RF(x, oy + y + 4 * s, w, 34 * s), e, acc, s, "d" + p.Id);
                y += 52 * s;
            }
            else
            {
                string label, id; Bs st;
                PrimaryState(e, out label, out st, out id);
                if (!dry) Btn(g, RF(x, oy + y, w, 50 * s), label, id, st, acc, null, s);
                y += 50 * s;
                string stText; Color dot;
                StatusOf(e, out stText, out dot);
                if (e.LastError != null)
                {
                    float eh = Gfx.TextH(g, stText, Fn(12, 0, s), w);
                    if (!dry) Gfx.Text(g, stText, Fn(12, 0, s), Theme.Red, RF(x, oy + y + 10 * s, w, eh + 4 * s), Ha.Left, false, false);
                    y += eh + 14 * s;
                }
                else if (e.CheckError != null && e.Latest == null && e.P.HasSource)
                {
                    float eh = Gfx.TextH(g, e.CheckError, Fn(12, 0, s), w);
                    if (!dry) Gfx.Text(g, e.CheckError, Fn(12, 0, s), Theme.Amber, RF(x, oy + y + 10 * s, w, eh + 4 * s), Ha.Left, false, false);
                    y += eh + 14 * s;
                }
            }
            y += 20 * s;

            // info rows
            List<string[]> rows = new List<string[]>();
            rows.Add(new[] { "Installed", e.Inst != null ? e.Inst.Version : "Not installed" });
            rows.Add(new[] { "Latest", e.Latest != null ? e.Latest.Tag + (e.Latest.Prerelease ? "  (pre-release)" : "") : (e.P.ComingSoon ? "Coming soon" : "Unknown") });
            if (e.Inst != null) rows.Add(new[] { "On disk", Util.Bytes(e.Inst.Size) });
            else if (e.Latest != null && e.Latest.Size > 0) rows.Add(new[] { "Download", Util.Bytes(e.Latest.Size) });
            if (e.Latest != null && FmtDate(e.Latest.Published) != "") rows.Add(new[] { "Released", FmtDate(e.Latest.Published) });
            if (e.Inst != null) rows.Add(new[] { "Checksum", e.Inst.Verified ? "SHA-256 verified" : "None published" });
            foreach (string[] row in rows)
            {
                if (!dry)
                {
                    Gfx.Text(g, row[0], Fn(13, 0, s), Theme.Faint, RF(x, oy + y, 90 * s, 24 * s), Ha.Left, true, true);
                    Color vc = row[1] == "SHA-256 verified" ? Theme.Green : Theme.Text;
                    Gfx.Text(g, row[1], Fn(13, 1, s), vc, RF(x + 90 * s, oy + y, w - 90 * s, 24 * s), Ha.Right, true, true);
                }
                y += 30 * s;
            }
            if (e.Inst != null)
            {
                if (!dry)
                {
                    Gfx.Text(g, "Location", Fn(13, 0, s), Theme.Faint, RF(x, oy + y, 90 * s, 24 * s), Ha.Left, true, true);
                    Gfx.Text(g, e.Inst.Dir, Fn(12, 0, s), Theme.Muted, RF(x + 80 * s, oy + y, w - 80 * s, 24 * s), Ha.Right, true, true);
                }
                y += 30 * s;
            }
            y += 10 * s;

            // secondary buttons
            if (e.Inst != null)
            {
                float hw = (w - 10 * s) / 2;
                if (!dry)
                {
                    Btn(g, RF(x, oy + y, hw, 38 * s), "Open folder", "open:" + p.Id, Bs.Ghost, acc, "folder", s);
                    Btn(g, RF(x + hw + 10 * s, oy + y, hw, 38 * s), "Repair", "repair:" + p.Id, e.Latest != null && !e.Busy ? Bs.Ghost : Bs.Off, acc, "refresh", s);
                }
                y += 48 * s;
                if (!dry) Btn(g, RF(x, oy + y, w, 38 * s), "Uninstall", "uninstall:" + p.Id, e.Busy || e.Running ? Bs.Off : Bs.Danger, acc, null, s);
                y += 48 * s;
            }
            if (p.Website != null || p.Steam != null)
            {
                int n = (p.Website != null ? 1 : 0) + (p.Steam != null ? 1 : 0);
                float bw = (w - (n - 1) * 10 * s) / n, bx = x;
                if (p.Website != null) { if (!dry) Btn(g, RF(bx, oy + y, bw, 38 * s), "Website", "web:" + p.Id, Bs.Ghost, acc, "link", s); bx += bw + 10 * s; }
                if (p.Steam != null) { if (!dry) Btn(g, RF(bx, oy + y, bw, 38 * s), "Steam", "steam:" + p.Id, Bs.Ghost, acc, "link", s); }
                y += 48 * s;
            }
            return y + 14 * s - 10 * s;
        }

        static string FmtDate(string iso)
        {
            DateTime d;
            if (!string.IsNullOrEmpty(iso) && DateTime.TryParse(iso, CultureInfo.InvariantCulture, DateTimeStyles.AdjustToUniversal | DateTimeStyles.AssumeUniversal, out d))
                return d.ToLocalTime().ToString("d MMM yyyy", CultureInfo.InvariantCulture);
            return "";
        }

        static string CleanNotes(string md)
        {
            if (string.IsNullOrWhiteSpace(md)) return "";
            md = Regex.Replace(md.Replace("\r", ""), "<!--.*?-->", "", RegexOptions.Singleline);
            StringBuilder sb = new StringBuilder();
            bool blank = false;
            foreach (string raw in md.Split('\n'))
            {
                string line = raw.TrimEnd();
                line = Regex.Replace(line, @"^\s*#{1,6}\s*", "");
                line = line.Replace("**", "").Replace("__", "").Replace("`", "");
                line = Regex.Replace(line, @"^\s*[-*]\s+", "\u2022 ");
                line = Regex.Replace(line, @"\[([^\]]+)\]\([^)]+\)", "$1");
                if (line.Trim() == "") { if (!blank && sb.Length > 0) sb.Append('\n'); blank = true; continue; }
                blank = false;
                sb.Append(line).Append('\n');
            }
            string t = sb.ToString().Trim();
            return t.Length > 2500 ? t.Substring(0, 2500).TrimEnd() + "..." : t;
        }

        // ================================================================= settings
        float PageSettings(Graphics g, Rectangle c, float s)
        {
            Settings st = lib.S;
            float pad = 36 * s, x0 = c.X + pad, w = Math.Min(c.Width - 2 * pad, 820 * s);
            float top = c.Y - scroll, y = top + 30 * s;
            Gfx.Text(g, "Settings", Fn(30, 2, s), Theme.Text, RF(x0, y, w, 40 * s), Ha.Left, false, true);
            y += 66 * s;

            y = SettingRow(g, x0, y, w, s, "Install location", st.InstallRoot, delegate (RectangleF cr) { Btn(g, RF(cr.Right - 96 * s, cr.Y + (cr.Height - 36 * s) / 2, 96 * s, 36 * s), "Change", "set:folder", Bs.Ghost, Theme.Accent, null, s); });
            y = SettingRow(g, x0, y, w, s, "Keep the launcher open", "Leave the launcher running after you start a program.", delegate (RectangleF cr) { Toggle(g, RF(cr.Right - 46 * s, cr.Y + (cr.Height - 26 * s) / 2, 46 * s, 26 * s), st.KeepOpen, "set:keepopen", s); });
            y = SettingRow(g, x0, y, w, s, "Include pre-releases", "Offer beta builds when a project publishes them.", delegate (RectangleF cr) { Toggle(g, RF(cr.Right - 46 * s, cr.Y + (cr.Height - 26 * s) / 2, 46 * s, 26 * s), st.Prerelease, "set:pre", s); });
                        y = SettingRow(g, x0, y, w, s, "GitHub token", "Optional. Raises GitHub's hourly request limit and allows private repositories.", delegate (RectangleF cr) { Btn(g, RF(cr.Right - 96 * s, cr.Y + (cr.Height - 36 * s) / 2, 96 * s, 36 * s), string.IsNullOrEmpty(st.Token) ? "Set" : "Change", "set:token", Bs.Ghost, Theme.Accent, null, s); });
            string src = lib.CatalogSource == "online" ? "Loaded from the internet" : lib.CatalogSource == "saved" ? "Offline, using the last saved copy" : "Offline, using the copy built into the launcher";
            y = SettingRow(g, x0, y, w, s, "Project list", src + "  -  " + st.EffectiveCatalogUrl, delegate (RectangleF cr) { Btn(g, RF(cr.Right - 96 * s, cr.Y + (cr.Height - 36 * s) / 2, 96 * s, 36 * s), "Refresh", "refresh", Bs.Ghost, Theme.Accent, "refresh", s); });

            y += 18 * s;
            RectangleF ab = RF(x0, y, w, 156 * s);
            Gfx.Fill(g, Theme.Card, ab, 18 * s);
            Gfx.Stroke(g, Theme.White(18), 1f, ab, 18 * s);
            Gfx.Logo(g, RF(ab.X + 24 * s, ab.Y + 24 * s, 56 * s, 56 * s));
            Gfx.Text(g, "ClashPoint Games Launcher", Fn(17, 2, s), Theme.Text, RF(ab.X + 96 * s, ab.Y + 24 * s, ab.Width - 120 * s, 26 * s), Ha.Left, false, true);
            string upd = SelfUpdate.IsNewer(lib.LauncherLatest) ? "Version " + Const.Version + "  -  " + lib.LauncherLatest.Tag + " is available" : "Version " + Const.Version + "  -  up to date";
            Gfx.Text(g, upd, Fn(13, 0, s), Theme.Muted, RF(ab.X + 96 * s, ab.Y + 52 * s, ab.Width - 120 * s, 20 * s), Ha.Left, false, true);
            float bx = ab.X + 24 * s, by = ab.Bottom - 22 * s - 34 * s;
            if (SelfUpdate.IsNewer(lib.LauncherLatest)) { Btn(g, RF(bx, by, 150 * s, 34 * s), "Update launcher", "launcher:go", Bs.Accent, Theme.Accent, null, s); bx += 160 * s; }
            Btn(g, RF(bx, by, 156 * s, 34 * s), "Open data folder", "set:data", Bs.Ghost, Theme.Accent, "folder", s); bx += 166 * s;
            Btn(g, RF(bx, by, 100 * s, 34 * s), "View log", "set:log", Bs.Ghost, Theme.Accent, null, s);
            y += 156 * s;
            return y + pad - top;
        }

        float SettingRow(Graphics g, float x, float y, float w, float s, string title, string desc, Action<RectangleF> control)
        {
            float rowH = 76 * s;
            RectangleF r = RF(x, y, w, rowH);
            Gfx.Fill(g, Theme.Card, r, 16 * s);
            Gfx.Stroke(g, Theme.White(16), 1f, r, 16 * s);
            Gfx.Text(g, title, Fn(15, 1, s), Theme.Text, RF(x + 22 * s, y + 14 * s, w - 190 * s, 22 * s), Ha.Left, false, true);
            Gfx.Text(g, desc, Fn(12.5f, 0, s), Theme.Muted, RF(x + 22 * s, y + 38 * s, w - 190 * s, 32 * s), Ha.Left, false, false);
            control(RF(x, y, w - 22 * s, rowH));
            return y + rowH + 10 * s;
        }

        // ================================================================= sidebar + title bar
        void DrawSidebar(Graphics g, float s, int sideW, int H)
        {
            using (SolidBrush b = new SolidBrush(Theme.Side)) g.FillRectangle(b, 0, 0, sideW, H);
            using (Pen p = new Pen(Theme.White(14), 1f)) g.DrawLine(p, sideW - 1, 0, sideW - 1, H);
            Gfx.Logo(g, RF(22 * s, 16 * s, 36 * s, 36 * s));
            Gfx.Text(g, "ClashPoint", Fn(16, 2, s), Theme.Text, RF(68 * s, 15 * s, 160 * s, 22 * s), Ha.Left, false, true);
            Gfx.Text(g, "GAMES LAUNCHER", Fn(10, 1, s), Theme.Faint, RF(68 * s, 35 * s, 160 * s, 16 * s), Ha.Left, false, true);

            string[] ids = { "library", "installed", "settings" }, labels = { "Library", "Installed", "Settings" };
            int updates = lib.Entries.Count(e => e.UpdateAvailable);
            float ny = 86 * s;
            for (int i = 0; i < ids.Length; i++)
            {
                RectangleF r = RF(14 * s, ny, sideW - 28 * s, 42 * s);
                bool act = page == ids[i] || (page == "detail" && backPage == ids[i]);
                float h = Hov("nav:" + ids[i]);
                Gfx.Fill(g, act ? Theme.White(18) : Theme.White((int)(h * 11)), r, 12 * s);
                if (act) Gfx.Fill(g, Theme.Accent, RF(r.X, r.Y + 11 * s, 3 * s, r.Height - 22 * s), 1.5f * s);
                Color fg = act ? Theme.Text : Theme.Mix(Theme.Muted, Theme.Text, h);
                Gfx.Icon(g, ids[i], RF(r.X + 18 * s, r.Y + 12 * s, 18 * s, 18 * s), fg, 1.8f * s);
                Gfx.Text(g, labels[i], Fn(14, 1, s), fg, RF(r.X + 48 * s, r.Y, r.Width - 60 * s, r.Height), Ha.Left, true, true);
                if (ids[i] == "installed" && updates > 0)
                {
                    float d = 20 * s;
                    Chip(g, RF(r.Right - d - 12 * s, r.Y + (r.Height - d) / 2, d, d), updates.ToString(), Theme.Amber, Color.FromArgb(255, 30, 20, 0), s);
                }
                AddHit(Rectangle.Round(r), "nav:" + ids[i]);
                ny += 48 * s;
            }

            // launcher status card
            bool newer = SelfUpdate.IsNewer(lib.LauncherLatest);
            bool upJob = launcherJob != null && !launcherJob.Finished;
            float ch = (newer || upJob ? 118 : 96) * s;
            RectangleF card = RF(14 * s, H - ch - 14 * s, sideW - 28 * s, ch);
            Gfx.Fill(g, Theme.White(9), card, 14 * s);
            Gfx.Stroke(g, Theme.White(16), 1f, card, 14 * s);
            Gfx.Text(g, "Launcher " + Const.Version, Fn(12.5f, 1, s), Theme.Text, RF(card.X + 14 * s, card.Y + 12 * s, card.Width - 56 * s, 18 * s), Ha.Left, false, true);
            RectangleF rf = RF(card.Right - 38 * s, card.Y + 8 * s, 28 * s, 28 * s);
            float rh = Hov("refresh");
            Gfx.Fill(g, Theme.White((int)(rh * 22)), rf, 14 * s);
            Gfx.Icon(g, "refresh", RF(rf.X + 7 * s, rf.Y + 7 * s, 14 * s, 14 * s), Theme.Mix(Theme.Muted, Theme.Text, rh), 1.6f * s);
            AddHit(Rectangle.Round(rf), "refresh");
            string state; Color dot;
            if (loading || lib.Entries.Any(e => e.Checking)) { state = "Checking for updates..."; dot = Theme.Faint; }
            else if (lib.CatalogSourceIsOffline) { state = "Offline"; dot = Theme.Amber; }
            else if (newer) { state = lib.LauncherLatest.Tag + " is available"; dot = Theme.Amber; }
            else { state = "Everything is up to date"; dot = Theme.Green; }
            if (updates > 0 && !newer) { state = updates + (updates == 1 ? " program has an update" : " programs have updates"); dot = Theme.Amber; }
            using (SolidBrush b = new SolidBrush(dot)) g.FillEllipse(b, card.X + 14 * s, card.Y + 42 * s, 8 * s, 8 * s);
            Gfx.Text(g, state, Fn(12, 0, s), Theme.Muted, RF(card.X + 28 * s, card.Y + 35 * s, card.Width - 36 * s, 22 * s), Ha.Left, true, true);
            string src = lib.CatalogSource == "online" ? "Project list: online" : lib.CatalogSource == "saved" ? "Project list: saved copy" : "Project list: built in";
            Gfx.Text(g, src, Fn(11, 0, s), Theme.Faint, RF(card.X + 14 * s, card.Y + 60 * s, card.Width - 28 * s, 16 * s), Ha.Left, false, true);
            if (upJob)
            {
                Job j = launcherJob;
                RectangleF track = RF(card.X + 14 * s, card.Bottom - 22 * s, card.Width - 28 * s, 6 * s);
                Gfx.Fill(g, Theme.White(22), track, 3 * s);
                float f = j.Total > 0 ? (float)Math.Min(1.0, (double)j.Done / j.Total) : 0.3f;
                Gfx.Fill(g, Theme.Accent, RF(track.X, track.Y, Math.Max(track.Height, track.Width * f), track.Height), 3 * s);
            }
            else if (newer) Btn(g, RF(card.X + 14 * s, card.Bottom - 40 * s, card.Width - 28 * s, 30 * s), "Update launcher", "launcher:go", Bs.Accent, Theme.Accent, null, s);
        }

        void DrawTitle(Graphics g, float s, int sideW, int W, int titleH)
        {
            string[] ids = { "min", "max", "close" };
            float bw = 46 * s;
            for (int i = 0; i < 3; i++)
            {
                RectangleF r = RF(W - bw * (3 - i), 0, bw, titleH);
                string id = "w:" + ids[i];
                float h = Hov(id);
                bool isClose = ids[i] == "close";
                if (h > 0.01f)
                {
                    Color hc = isClose ? Color.FromArgb((int)(h * 255), 232, 17, 35) : Theme.White((int)(h * 20));
                    using (SolidBrush b = new SolidBrush(hc)) g.FillRectangle(b, r);
                }
                string icon = ids[i] == "max" && WindowState == FormWindowState.Maximized ? "restore" : ids[i];
                float sz = 10 * s;
                Gfx.Icon(g, icon, RF(r.X + (r.Width - sz) / 2, r.Y + (r.Height - sz) / 2, sz, sz), isClose && h > 0.5f ? Color.White : Theme.Muted, 1.1f * s);
                AddHit(Rectangle.Round(r), id);
            }
        }

        // ================================================================= toast + modal
        void DrawToast(Graphics g, float s, Rectangle content)
        {
            if (toastText == null) return;
            double left = (toastUntil - DateTime.Now).TotalMilliseconds;
            if (left < -300) { toastText = null; return; }
            float a = left < 0 ? 0 : left < 300 ? (float)(left / 300) : 1f;
            Font f = Fn(13, 1, s);
            float tw = Math.Min(content.Width - 60 * s, Gfx.TextW(g, toastText, f) + 48 * s);
            RectangleF r = RF(content.X + (content.Width - tw) / 2, content.Bottom - 30 * s - 44 * s + (1 - a) * 10 * s, tw, 44 * s);
            Gfx.Shadow(g, r, 22 * s, 14 * s, (int)(120 * a));
            Gfx.Fill(g, Theme.A(toastErr ? Color.FromArgb(255, 58, 24, 30) : Theme.CardHi, (int)(250 * a)), r, 22 * s);
            Gfx.Stroke(g, Theme.A(toastErr ? Theme.Red : Color.White, (int)((toastErr ? 90 : 30) * a)), 1f, r, 22 * s);
            Gfx.Text(g, toastText, f, Theme.A(Theme.Text, (int)(255 * a)), RF(r.X + 20 * s, r.Y, r.Width - 40 * s, r.Height), Ha.Center, true, true);
        }

        void DrawModal(Graphics g, float s, int W, int H)
        {
            hits.Clear(); useClip = false;
            using (SolidBrush b = new SolidBrush(Color.FromArgb(170, 0, 0, 0))) g.FillRectangle(b, 0, 0, W, H);
            AddHit(new Rectangle(0, 0, W, H), "modal:cancel");
            float mw = Math.Min(440 * s, W - 60 * s);
            Font tf = Fn(20, 2, s), bf = Fn(14, 0, s);
            float th = Gfx.TextH(g, modal.Text, bf, mw - 56 * s);
            float mh = 28 * s + 30 * s + 12 * s + th + 28 * s + 42 * s + 26 * s;
            RectangleF r = RF((W - mw) / 2, (H - mh) / 2, mw, mh);
            Gfx.Shadow(g, r, 22 * s, 28 * s, 160);
            Gfx.Fill(g, Theme.Card, r, 22 * s);
            Gfx.Stroke(g, Theme.White(26), 1f, r, 22 * s);
            AddHit(Rectangle.Round(r), "noop");
            Gfx.Text(g, modal.Title, tf, Theme.Text, RF(r.X + 28 * s, r.Y + 26 * s, mw - 56 * s, 30 * s), Ha.Left, false, true);
            Gfx.Text(g, modal.Text, bf, Theme.Muted, RF(r.X + 28 * s, r.Y + 26 * s + 42 * s, mw - 56 * s, th + 6 * s), Ha.Left, false, false);
            float by = r.Bottom - 26 * s - 42 * s;
            Btn(g, RF(r.Right - 28 * s - 120 * s, by, 120 * s, 42 * s), modal.Ok, "modal:ok", modal.Danger ? Bs.Danger : Bs.Accent, Theme.Accent, null, s);
            Btn(g, RF(r.Right - 28 * s - 120 * s - 10 * s - 100 * s, by, 100 * s, 42 * s), "Cancel", "modal:cancel", Bs.Ghost, Theme.Accent, null, s);
        }
    }
}
