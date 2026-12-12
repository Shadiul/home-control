using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.IO;
using System.Runtime.InteropServices;

/// <summary>Picture tools for make.ps1: cutting out, scaling, tinting layers and icons.</summary>
public static class Art
{
    static byte[] Bytes(Bitmap b)
    {
        var d = b.LockBits(new Rectangle(0, 0, b.Width, b.Height), ImageLockMode.ReadOnly, PixelFormat.Format32bppArgb);
        var p = new byte[b.Width * b.Height * 4]; Marshal.Copy(d.Scan0, p, 0, p.Length); b.UnlockBits(d); return p;
    }
    public static Bitmap From(byte[] p, int w, int h)
    {
        var b = new Bitmap(w, h, PixelFormat.Format32bppArgb);
        var d = b.LockBits(new Rectangle(0, 0, w, h), ImageLockMode.WriteOnly, PixelFormat.Format32bppArgb);
        Marshal.Copy(p, 0, d.Scan0, p.Length); b.UnlockBits(d); return b;
    }
    public static Bitmap Load(string f) { using (var i = Image.FromFile(f)) { var b = new Bitmap(i.Width, i.Height, PixelFormat.Format32bppArgb); using (var g = Graphics.FromImage(b)) g.DrawImage(i, 0, 0, i.Width, i.Height); return b; } }

    // Takes a flat green or magenta background away, and its tint from the edges.
    public static Bitmap Cut(Bitmap src, bool green)
    {
        int w = src.Width, h = src.Height; var p = Bytes(src);
        double br = 0, bg = 0, bb = 0; int n = 0;
        for (int y = 2; y < 12; y++) for (int x = 2; x < 12; x++) { int i = (y * w + x) * 4; bb += p[i]; bg += p[i + 1]; br += p[i + 2]; n++; }
        br /= n; bg /= n; bb /= n;
        double kb = green ? bg - Math.Max(br, bb) : Math.Min(br, bb) - bg;
        for (int i = 0; i < p.Length; i += 4)
        {
            double b = p[i], g = p[i + 1], r = p[i + 2];
            double k = green ? g - Math.Max(r, b) : Math.Min(r, b) - g;
            double a = 1 - Math.Min(1, Math.Max(0, k / kb));
            a = Math.Min(1, Math.Max(0, (a - 0.08) / 0.84));
            if (a <= 0) { p[i] = p[i + 1] = p[i + 2] = p[i + 3] = 0; continue; }
            r = (r - (1 - a) * br) / a; g = (g - (1 - a) * bg) / a; b = (b - (1 - a) * bb) / a;
            if (green) g = Math.Min(g, Math.Max(r, b));
            else if (Math.Min(r, b) > g) { double m = Math.Min(r, b) - g; r -= m; b -= m; }
            p[i] = C(b); p[i + 1] = C(g); p[i + 2] = C(r); p[i + 3] = C(a * 255);
        }
        Biggest(p, w, h);
        return From(p, w, h);
    }

    // Keeps the large pieces and clears stray specks left by the picture's compression.
    static void Biggest(byte[] p, int w, int h)
    {
        var seen = new bool[w * h]; var stack = new System.Collections.Generic.Stack<int>(); var piece = new System.Collections.Generic.List<int>();
        for (int s = 0; s < seen.Length; s++)
        {
            if (seen[s] || p[s * 4 + 3] < 12) continue;
            piece.Clear(); stack.Push(s); seen[s] = true;
            while (stack.Count > 0)
            {
                int i = stack.Pop(), x = i % w, y = i / w; piece.Add(i);
                for (int k = 0; k < 4; k++)
                {
                    int u = x + (k == 0 ? 1 : k == 1 ? -1 : 0), v = y + (k == 2 ? 1 : k == 3 ? -1 : 0), j = v * w + u;
                    if (u >= 0 && v >= 0 && u < w && v < h && !seen[j] && p[j * 4 + 3] >= 12) { seen[j] = true; stack.Push(j); }
                }
            }
            if (piece.Count < w * h / 400) foreach (int i in piece) p[i * 4 + 3] = 0;
        }
        for (int i = 0; i < seen.Length; i++) if (!seen[i]) p[i * 4 + 3] = 0;
    }
    static byte C(double v) { return (byte)Math.Max(0, Math.Min(255, Math.Round(v))); }

    public static Rectangle Box(Bitmap b)
    {
        var p = Bytes(b); int x0 = b.Width, y0 = b.Height, x1 = 0, y1 = 0;
        for (int y = 0; y < b.Height; y++) for (int x = 0; x < b.Width; x++) if (p[(y * b.Width + x) * 4 + 3] > 40) { x0 = Math.Min(x0, x); x1 = Math.Max(x1, x); y0 = Math.Min(y0, y); y1 = Math.Max(y1, y); }
        x0 = Math.Max(0, x0 - 2); y0 = Math.Max(0, y0 - 2); x1 = Math.Min(b.Width - 1, x1 + 2); y1 = Math.Min(b.Height - 1, y1 + 2);
        return new Rectangle(x0, y0, x1 - x0 + 1, y1 - y0 + 1);
    }

    // Draws part of a picture at a new size, in steps of at most half so nothing gets jagged.
    public static Bitmap Fit(Bitmap src, Rectangle part, int w, int h)
    {
        var p = Bytes(src); int sw = src.Width; var o = new byte[w * h * 4];
        double kx = (double)part.Width / w, ky = (double)part.Height / h;
        for (int y = 0; y < h; y++) for (int x = 0; x < w; x++)
        {
            double x0 = part.X + x * kx, x1 = x0 + kx, y0 = part.Y + y * ky, y1 = y0 + ky, r = 0, g = 0, b = 0, a = 0, n = 0;
            for (int v = (int)y0; v < Math.Min(part.Bottom, Math.Ceiling(y1)); v++) for (int u = (int)x0; u < Math.Min(part.Right, Math.Ceiling(x1)); u++)
            {
                double c = (Math.Min(x1, u + 1) - Math.Max(x0, u)) * (Math.Min(y1, v + 1) - Math.Max(y0, v)); int i = (v * sw + u) * 4; double q = p[i + 3] * c;
                b += p[i] * q; g += p[i + 1] * q; r += p[i + 2] * q; a += q; n += c;
            }
            int j = (y * w + x) * 4; if (a <= 0) continue;
            o[j] = C(b / a); o[j + 1] = C(g / a); o[j + 2] = C(r / a); o[j + 3] = C(a / n);
        }
        return From(o, w, h);
    }

    // A rounded tile like the old icon: margin and corner in 256ths of the picture.
    public static Bitmap Tile(Bitmap src, int size, double margin, double radius)
    {
        int big = size * 4; var b = new Bitmap(big, big, PixelFormat.Format32bppArgb);
        double k = big / 256.0; float m = (float)(margin * k), r = (float)(radius * k), s = big - 2 * m;
        using (var g = Graphics.FromImage(b)) using (var path = new GraphicsPath()) using (var brush = new TextureBrush(src, WrapMode.Clamp))
        {
            g.SmoothingMode = SmoothingMode.AntiAlias; g.InterpolationMode = InterpolationMode.HighQualityBicubic; g.PixelOffsetMode = PixelOffsetMode.HighQuality;
            path.AddArc(m, m, 2 * r, 2 * r, 180, 90); path.AddArc(m + s - 2 * r, m, 2 * r, 2 * r, 270, 90);
            path.AddArc(m + s - 2 * r, m + s - 2 * r, 2 * r, 2 * r, 0, 90); path.AddArc(m, m + s - 2 * r, 2 * r, 2 * r, 90, 90); path.CloseFigure();
            brush.TranslateTransform(m, m); brush.ScaleTransform(s / src.Width, s / src.Height);
            g.FillPath(brush, path);
        }
        return Fit(b, new Rectangle(0, 0, big, big), size, size);
    }

    public static void Png(Bitmap b, string f) { b.Save(f, ImageFormat.Png); }
    public static void Jpg(Bitmap b, string f, long q)
    {
        foreach (var c in ImageCodecInfo.GetImageEncoders()) if (c.MimeType == "image/jpeg") using (var e = new EncoderParameters(1)) { e.Param[0] = new EncoderParameter(Encoder.Quality, q); using (var flat = new Bitmap(b.Width, b.Height, PixelFormat.Format24bppRgb)) { using (var g = Graphics.FromImage(flat)) g.DrawImage(b, 0, 0, b.Width, b.Height); flat.Save(f, c, e); } }
    }

    // An .ico: plain bitmaps up to 128 pixels, which every reader knows, and a PNG for 256.
    public static void Ico(Bitmap[] sizes, string f)
    {
        using (var o = new BinaryWriter(File.Create(f)))
        {
            o.Write((short)0); o.Write((short)1); o.Write((short)sizes.Length);
            var data = new byte[sizes.Length][]; int at = 6 + 16 * sizes.Length;
            for (int i = 0; i < sizes.Length; i++) data[i] = sizes[i].Width >= 256 ? PngBytes(sizes[i]) : Dib(sizes[i]);
            for (int i = 0; i < sizes.Length; i++) { int s = sizes[i].Width; o.Write((byte)(s == 256 ? 0 : s)); o.Write((byte)(s == 256 ? 0 : s)); o.Write((short)0); o.Write((short)1); o.Write((short)32); o.Write(data[i].Length); o.Write(at); at += data[i].Length; }
            foreach (var d in data) o.Write(d);
        }
    }

    static byte[] PngBytes(Bitmap b) { using (var m = new MemoryStream()) { b.Save(m, ImageFormat.Png); return m.ToArray(); } }

    static byte[] Dib(Bitmap b)
    {
        int s = b.Width, row = (s + 31) / 32 * 4; var p = Bytes(b);
        using (var m = new MemoryStream()) using (var o = new BinaryWriter(m))
        {
            o.Write(40); o.Write(s); o.Write(s * 2); o.Write((short)1); o.Write((short)32); o.Write(0); o.Write(s * s * 4 + row * s); o.Write(0); o.Write(0); o.Write(0); o.Write(0);
            for (int y = s - 1; y >= 0; y--) o.Write(p, y * s * 4, s * 4);
            for (int y = s - 1; y >= 0; y--) { var mask = new byte[row]; for (int x = 0; x < s; x++) if (p[(y * s + x) * 4 + 3] == 0) mask[x / 8] |= (byte)(128 >> (x % 8)); o.Write(mask); }
            return m.ToArray();
        }
    }

    // White, see-through by how much the function says (0-1 in the picture's own 0-1 coordinates), within the picture's shape.
    public static Bitmap Mask(Bitmap cut, Func<double, double, double> amount)
    {
        var p = Bytes(cut); int w = cut.Width, h = cut.Height;
        for (int y = 0; y < h; y++) for (int x = 0; x < w; x++) { int i = (y * w + x) * 4; p[i + 3] = C(p[i + 3] * Math.Max(0, Math.Min(1, amount((x + 0.5) / w, (y + 0.5) / h)))); p[i] = p[i + 1] = p[i + 2] = 255; }
        return From(p, w, h);
    }

    // The four panes of the window, as a white mask the size of the whole picture.
    public static Bitmap Panes(Bitmap cut, params int[] e)
    {
        var b = new Bitmap(cut.Width, cut.Height, PixelFormat.Format32bppArgb);
        using (var g = Graphics.FromImage(b)) { g.SmoothingMode = SmoothingMode.AntiAlias; for (int i = 0; i < e.Length; i += 4) g.FillRectangle(Brushes.White, e[i], e[i + 1], e[i + 2] - e[i], e[i + 3] - e[i + 1]); }
        return b;
    }

    // A round piece of a picture.
    public static Bitmap Round(Bitmap src, int cx, int cy, int r, int size)
    {
        var b = src.Clone(new Rectangle(cx - r, cy - r, 2 * r, 2 * r), PixelFormat.Format32bppArgb);
        var p = Bytes(b); int w = b.Width;
        for (int y = 0; y < w; y++) for (int x = 0; x < w; x++) { double d = Math.Sqrt(Math.Pow(x + 0.5 - r, 2) + Math.Pow(y + 0.5 - r, 2)); int i = (y * w + x) * 4; p[i + 3] = C(p[i + 3] * Math.Max(0, Math.Min(1, (r - d) / 3))); }
        return Fit(From(p, w, w), new Rectangle(0, 0, w, w), size, size);
    }

    // Lifts the dark parts: below 1 is brighter.
    public static Bitmap Gamma(Bitmap b, double g)
    {
        var p = Bytes(b); for (int i = 0; i < p.Length; i++) if (i % 4 != 3) p[i] = C(255 * Math.Pow(p[i] / 255.0, g)); return From(p, b.Width, b.Height);
    }
}
