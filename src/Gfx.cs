// Drawing helpers: theme colours, fonts, rounded shapes, generated artwork, logo.
using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Text;
using System.Linq;

namespace ClashPoint
{
    public static class Theme
    {
        public static Color C(int rgb) { return Color.FromArgb(255, (rgb >> 16) & 255, (rgb >> 8) & 255, rgb & 255); }
        public static readonly Color Bg = C(0x0A0B0F), Side = C(0x0D0F14), Card = C(0x14171E), CardHi = C(0x1B1F29);
        public static readonly Color Text = C(0xF3F5F9), Muted = C(0x9BA4B5), Faint = C(0x6A7286);
        public static readonly Color Accent = C(0xE5384F), Green = C(0x3DDC97), Amber = C(0xFFB84D), Red = C(0xFF6B7A);

        public static Color Hex(string s)
        {
            try { return C(Convert.ToInt32(s.TrimStart('#'), 16)); } catch { return Accent; }
        }
        public static Color A(Color c, int a) { return Color.FromArgb(Math.Max(0, Math.Min(255, a)), c); }
        public static Color Mix(Color a, Color b, float t)
        {
            t = Math.Max(0, Math.Min(1, t));
            return Color.FromArgb(255, (int)(a.R + (b.R - a.R) * t), (int)(a.G + (b.G - a.G) * t), (int)(a.B + (b.B - a.B) * t));
        }
        public static Color White(int a) { return Color.FromArgb(a, 255, 255, 255); }

        public static Color Hue(Color c, float shift, float satMul, float light)
        {
            float h = (c.GetHue() + shift) % 360f; if (h < 0) h += 360f;
            float s = Math.Min(1f, c.GetSaturation() * satMul);
            return Hsl(h, s, light);
        }
        static Color Hsl(float h, float s, float l)
        {
            float cc = (1 - Math.Abs(2 * l - 1)) * s, x = cc * (1 - Math.Abs((h / 60f) % 2 - 1)), m = l - cc / 2;
            float r = 0, g = 0, b = 0;
            if (h < 60) { r = cc; g = x; } else if (h < 120) { r = x; g = cc; } else if (h < 180) { g = cc; b = x; }
            else if (h < 240) { g = x; b = cc; } else if (h < 300) { r = x; b = cc; } else { r = cc; b = x; }
            return Color.FromArgb(255, (int)((r + m) * 255), (int)((g + m) * 255), (int)((b + m) * 255));
        }
    }

    public enum Ha { Left, Center, Right }

    public static class Gfx
    {
        static readonly Dictionary<string, Font> fonts = new Dictionary<string, Font>();
        static string family, semibold;

        static string Pick(params string[] names)
        {
            HashSet<string> have = new HashSet<string>(FontFamily.Families.Select(f => f.Name), StringComparer.OrdinalIgnoreCase);
            foreach (string n in names) if (have.Contains(n)) return n;
            return "Sans Serif";
        }

        // weight: 0 regular, 1 semibold, 2 bold
        public static Font Font(float px, int weight)
        {
            if (family == null)
            {
                family = Pick("Segoe UI Variable Text", "Segoe UI", "Inter", "Open Sans", "DejaVu Sans");
                semibold = Pick("Segoe UI Semibold", family);
            }
            px = (float)Math.Round(px * 2) / 2f;
            string key = px + "/" + weight;
            Font f;
            if (!fonts.TryGetValue(key, out f))
            {
                string fam = weight == 1 ? semibold : family;
                FontStyle st = weight == 2 || (weight == 1 && fam == family) ? FontStyle.Bold : FontStyle.Regular;
                f = new Font(fam, px, st, GraphicsUnit.Pixel);
                fonts[key] = f;
            }
            return f;
        }

        public static GraphicsPath RR(RectangleF r, float rad)
        {
            GraphicsPath p = new GraphicsPath();
            rad = Math.Min(rad, Math.Min(r.Width, r.Height) / 2f);
            if (rad < 0.75f) { p.AddRectangle(r); return p; }
            float d = rad * 2;
            p.AddArc(r.X, r.Y, d, d, 180, 90);
            p.AddArc(r.Right - d, r.Y, d, d, 270, 90);
            p.AddArc(r.Right - d, r.Bottom - d, d, d, 0, 90);
            p.AddArc(r.X, r.Bottom - d, d, d, 90, 90);
            p.CloseFigure();
            return p;
        }

        public static void Fill(Graphics g, Color c, RectangleF r, float rad)
        {
            using (GraphicsPath p = RR(r, rad)) using (SolidBrush b = new SolidBrush(c)) g.FillPath(b, p);
        }

        public static void Stroke(Graphics g, Color c, float w, RectangleF r, float rad)
        {
            RectangleF q = new RectangleF(r.X + w / 2, r.Y + w / 2, r.Width - w, r.Height - w);
            using (GraphicsPath p = RR(q, rad)) using (Pen pen = new Pen(c, w)) g.DrawPath(pen, p);
        }

        public static void Shadow(Graphics g, RectangleF r, float rad, float spread, int alpha)
        {
            for (int i = 6; i >= 1; i--)
            {
                float grow = spread * i / 6f;
                RectangleF q = new RectangleF(r.X - grow, r.Y - grow + spread * 0.5f, r.Width + grow * 2, r.Height + grow * 2);
                Fill(g, Color.FromArgb(Math.Max(1, alpha / (i + 2)), 0, 0, 0), q, rad + grow);
            }
        }

        static readonly StringFormat sfLine = Make(true), sfWrap = Make(false);
        static StringFormat Make(bool oneLine)
        {
            StringFormat f = new StringFormat(StringFormat.GenericDefault);
            f.Trimming = StringTrimming.EllipsisCharacter;
            f.FormatFlags = oneLine ? StringFormatFlags.NoWrap : StringFormatFlags.LineLimit;
            return f;
        }

        public static void Text(Graphics g, string s, Font f, Color c, RectangleF r, Ha ha, bool middle, bool oneLine)
        {
            if (string.IsNullOrEmpty(s)) return;
            StringFormat sf = oneLine ? sfLine : sfWrap;
            sf.Alignment = ha == Ha.Left ? StringAlignment.Near : ha == Ha.Center ? StringAlignment.Center : StringAlignment.Far;
            sf.LineAlignment = middle ? StringAlignment.Center : StringAlignment.Near;
            using (SolidBrush b = new SolidBrush(c)) g.DrawString(s, f, b, r, sf);
        }

        public static float TextW(Graphics g, string s, Font f)
        {
            return g.MeasureString(s ?? "", f, 10000, StringFormat.GenericTypographic).Width;
        }

        public static float TextH(Graphics g, string s, Font f, float width)
        {
            if (string.IsNullOrEmpty(s)) return 0;
            return g.MeasureString(s, f, (int)Math.Max(10, width), StringFormat.GenericDefault).Height;
        }

        // Vertical fade drawn as whole-pixel bands (no gradient-brush seams): transparent at the top, maxAlpha at the bottom.
        public static void FadeDown(Graphics g, RectangleF r, Color c, int maxAlpha)
        {
            int y0 = (int)Math.Floor(r.Y), y1 = (int)Math.Ceiling(r.Bottom), step = 2, x = (int)Math.Floor(r.X), w = (int)Math.Ceiling(r.Width) + 1;
            int total = Math.Max(1, y1 - y0);
            SmoothingMode sm = g.SmoothingMode;
            g.SmoothingMode = SmoothingMode.None;
            for (int y = y0; y < y1; y += step)
            {
                float t = (float)(y - y0) / total;
                t = t * t * (3 - 2 * t);
                int a = (int)(maxAlpha * t);
                if (a <= 0) continue;
                using (SolidBrush b = new SolidBrush(Color.FromArgb(a, c))) g.FillRectangle(b, x, y, w, Math.Min(step, y1 - y));
            }
            g.SmoothingMode = sm;
        }

        // ---------------------------------------------------------------- artwork
        static int Hash(string s)
        {
            unchecked { int h = 17; foreach (char ch in s) h = h * 31 + ch; return h; }
        }

        public static void DrawCover(Graphics g, Image img, RectangleF r, float zoom)
        {
            float ar = (float)img.Width / img.Height, rr = r.Width / r.Height;
            float sw, sh;
            if (ar > rr) { sh = img.Height; sw = sh * rr; } else { sw = img.Width; sh = sw / rr; }
            sw /= zoom; sh /= zoom;
            RectangleF src = new RectangleF((img.Width - sw) / 2f, (img.Height - sh) / 2f, sw, sh);
            g.DrawImage(img, r, src, GraphicsUnit.Pixel);
        }

        // Generated banner: layered colour glows plus crossing slashes, seeded from the project id so each looks different.
        public static void Art(Graphics g, RectangleF r, Color accent, string seed, string mono, float zoom)
        {
            Random rnd = new Random(Hash(seed));
            GraphicsState st = g.Save();
            g.SetClip(r, CombineMode.Intersect);
            if (zoom > 1.0001f)
            {
                float cx = r.X + r.Width / 2, cy = r.Y + r.Height / 2;
                g.TranslateTransform(cx, cy); g.ScaleTransform(zoom, zoom); g.TranslateTransform(-cx, -cy);
            }
            Color dark = Theme.Mix(accent, Color.Black, 0.86f), mid = Theme.Mix(accent, Color.Black, 0.58f);
            using (LinearGradientBrush lb = new LinearGradientBrush(r, mid, dark, 25f + (float)rnd.NextDouble() * 70f)) g.FillRectangle(lb, r);
            for (int i = 0; i < 3; i++)
            {
                Color col = Theme.Hue(accent, (i - 1) * 28f, 1.0f, 0.55f);
                float rad = r.Width * (0.45f + (float)rnd.NextDouble() * 0.4f);
                float bx = r.X + (float)rnd.NextDouble() * r.Width, by = r.Y + (float)rnd.NextDouble() * r.Height;
                using (GraphicsPath gp = new GraphicsPath())
                {
                    gp.AddEllipse(bx - rad, by - rad, rad * 2, rad * 2);
                    using (PathGradientBrush pb = new PathGradientBrush(gp))
                    {
                        pb.CenterColor = Theme.A(col, 105);
                        pb.SurroundColors = new Color[] { Theme.A(col, 0) };
                        g.FillPath(pb, gp);
                    }
                }
            }
            // slashes
            float t = r.Height * 0.07f;
            using (Pen p = new Pen(Theme.White(18), t)) using (Pen p2 = new Pen(Theme.White(10), t * 0.6f))
            {
                p.StartCap = p.EndCap = LineCap.Round; p2.StartCap = p2.EndCap = LineCap.Round;
                float ox = r.X + r.Width * (0.52f + (float)rnd.NextDouble() * 0.2f);
                g.DrawLine(p, ox - r.Height * 0.8f, r.Bottom + t, ox + r.Height * 0.45f, r.Y - t);
                g.DrawLine(p2, ox - r.Height * 0.15f, r.Bottom + t, ox + r.Height * 1.1f, r.Y - t);
            }
            if (!string.IsNullOrEmpty(mono))
            {
                Font f = Font(r.Height * 1.05f, 2);
                Text(g, mono, f, Theme.White(16), new RectangleF(r.X, r.Y - r.Height * 0.08f, r.Width - r.Width * 0.04f, r.Height * 1.2f), Ha.Right, true, true);
            }
            g.Restore(st);
        }

        public static string Mono(string name)
        {
            if (string.IsNullOrEmpty(name)) return "?";
            string[] parts = name.Split(new[] { ' ', '-', '_' }, StringSplitOptions.RemoveEmptyEntries);
            if (parts.Length >= 2) return ("" + parts[0][0] + parts[1][0]).ToUpperInvariant();
            return name.Substring(0, Math.Min(2, name.Length)).ToUpperInvariant();
        }

        public static void IconTile(Graphics g, RectangleF r, Color accent, string name, Image img)
        {
            Shadow(g, r, r.Width * 0.26f, r.Width * 0.18f, 120);
            using (GraphicsPath p = RR(r, r.Width * 0.26f))
            {
                GraphicsState st = g.Save();
                g.SetClip(p, CombineMode.Intersect);
                if (img != null) DrawCover(g, img, r, 1f);
                else
                {
                    using (LinearGradientBrush lb = new LinearGradientBrush(r, Theme.Hue(accent, -12, 1f, 0.62f), Theme.Mix(accent, Color.Black, 0.45f), 55f)) g.FillRectangle(lb, r);
                    Text(g, Mono(name), Font(r.Width * 0.38f, 2), Color.White, r, Ha.Center, true, true);
                }
                g.Restore(st);
            }
            Stroke(g, Theme.White(40), 1f, r, r.Width * 0.26f);
        }

        // The ClashPoint mark: ring with a gap, a slash leaving it, and a centre dot (matches the app icon).
        static Image logoImg; static bool logoTried;
        public static void Logo(Graphics g, RectangleF r)
        {
            if (!logoTried)
            {
                logoTried = true;
                try
                {
                    using (System.IO.Stream st = System.Reflection.Assembly.GetExecutingAssembly().GetManifestResourceStream("logo.png"))
                        if (st != null) using (Image raw = Image.FromStream(st)) logoImg = new Bitmap(raw);
                }
                catch { }
            }
            if (logoImg != null) { g.DrawImage(logoImg, r); return; }
            float rad = r.Width * 0.22f;
            Shadow(g, r, rad, r.Width * 0.12f, 90);
            using (GraphicsPath p = RR(r, rad))
            using (LinearGradientBrush lb = new LinearGradientBrush(r, Color.FromArgb(255, 255, 92, 115), Color.FromArgb(255, 133, 13, 43), 50f))
                g.FillPath(lb, p);
            float cx = r.X + r.Width / 2, cy = r.Y + r.Height / 2, w = r.Width;
            using (Pen pen = new Pen(Color.White, w * 0.085f * 0.92f))
            {
                pen.StartCap = pen.EndCap = LineCap.Round;
                float rr = w * 0.235f * 0.92f;
                g.DrawArc(pen, cx - rr, cy - rr, rr * 2, rr * 2, -8, 286);
                pen.Width = w * 0.078f * 0.92f;
                double a = -Math.PI / 4;
                g.DrawLine(pen, cx, cy, cx + (float)Math.Cos(a) * w * 0.335f * 0.92f, cy + (float)Math.Sin(a) * w * 0.335f * 0.92f);
            }
            float dr = w * 0.088f * 0.92f;
            using (SolidBrush b = new SolidBrush(Color.White)) g.FillEllipse(b, cx - dr, cy - dr, dr * 2, dr * 2);
        }

        // Small line icons for the sidebar / buttons.
        public static void Icon(Graphics g, string kind, RectangleF r, Color c, float stroke)
        {
            float x = r.X, y = r.Y, w = r.Width, h = r.Height;
            using (Pen p = new Pen(c, stroke))
            {
                p.StartCap = p.EndCap = LineCap.Round; p.LineJoin = LineJoin.Round;
                switch (kind)
                {
                    case "library":
                        float q = w * 0.42f, gap = w - 2 * q;
                        for (int i = 0; i < 2; i++) for (int j = 0; j < 2; j++)
                                using (GraphicsPath gp = RR(new RectangleF(x + i * (q + gap), y + j * (q + gap), q, q), 3)) g.DrawPath(p, gp);
                        break;
                    case "installed":
                        g.DrawLine(p, x + w * 0.5f, y + h * 0.06f, x + w * 0.5f, y + h * 0.66f);
                        g.DrawLine(p, x + w * 0.24f, y + h * 0.42f, x + w * 0.5f, y + h * 0.68f);
                        g.DrawLine(p, x + w * 0.76f, y + h * 0.42f, x + w * 0.5f, y + h * 0.68f);
                        g.DrawLine(p, x + w * 0.1f, y + h * 0.92f, x + w * 0.9f, y + h * 0.92f);
                        break;
                    case "settings":
                        for (int i = 0; i < 3; i++)
                        {
                            float yy = y + h * (0.16f + i * 0.34f);
                            g.DrawLine(p, x, yy, x + w, yy);
                            float kx = x + w * (i == 1 ? 0.68f : 0.3f);
                            using (SolidBrush b = new SolidBrush(Theme.Side)) g.FillEllipse(b, kx - 3.5f, yy - 3.5f, 7, 7);
                            g.DrawEllipse(p, kx - 3.5f, yy - 3.5f, 7, 7);
                        }
                        break;
                    case "refresh":
                        g.DrawArc(p, x + w * 0.1f, y + h * 0.1f, w * 0.8f, h * 0.8f, -50, 270);
                        g.DrawLine(p, x + w * 0.74f, y + h * 0.06f, x + w * 0.74f, y + h * 0.3f);
                        g.DrawLine(p, x + w * 0.74f, y + h * 0.3f, x + w * 0.5f, y + h * 0.26f);
                        break;
                    case "back":
                        g.DrawLine(p, x + w * 0.65f, y + h * 0.15f, x + w * 0.3f, y + h * 0.5f);
                        g.DrawLine(p, x + w * 0.3f, y + h * 0.5f, x + w * 0.65f, y + h * 0.85f);
                        break;
                    case "min":
                        g.DrawLine(p, x, y + h / 2, x + w, y + h / 2);
                        break;
                    case "max":
                        g.DrawRectangle(p, x, y, w, h);
                        break;
                    case "restore":
                        g.DrawRectangle(p, x, y + h * 0.22f, w * 0.78f, h * 0.78f);
                        g.DrawLines(p, new PointF[] { new PointF(x + w * 0.22f, y + h * 0.22f), new PointF(x + w * 0.22f, y), new PointF(x + w, y), new PointF(x + w, y + h * 0.78f), new PointF(x + w * 0.78f, y + h * 0.78f) });
                        break;
                    case "close":
                        g.DrawLine(p, x, y, x + w, y + h);
                        g.DrawLine(p, x + w, y, x, y + h);
                        break;
                    case "folder":
                        g.DrawLines(p, new PointF[] { new PointF(x, y + h * 0.2f), new PointF(x + w * 0.36f, y + h * 0.2f), new PointF(x + w * 0.5f, y + h * 0.36f), new PointF(x + w, y + h * 0.36f), new PointF(x + w, y + h * 0.88f), new PointF(x, y + h * 0.88f), new PointF(x, y + h * 0.2f) });
                        break;
                    case "link":
                        g.DrawLine(p, x + w * 0.3f, y + h * 0.7f, x + w * 0.8f, y + h * 0.2f);
                        g.DrawLines(p, new PointF[] { new PointF(x + w * 0.45f, y + h * 0.2f), new PointF(x + w * 0.8f, y + h * 0.2f), new PointF(x + w * 0.8f, y + h * 0.55f) });
                        break;
                    case "check":
                        g.DrawLines(p, new PointF[] { new PointF(x + w * 0.1f, y + h * 0.55f), new PointF(x + w * 0.4f, y + h * 0.85f), new PointF(x + w * 0.9f, y + h * 0.2f) });
                        break;
                }
            }
        }
    }
}
