// Tes mesin: dijalankan GitHub Actions di Windows.
using System;
using System.Drawing;
using System.IO;
using System.Linq;
using PdfReducer;

static class Tes
{
    static int bad;
    static void Check(string what, bool ok, string info = "") { Console.WriteLine((ok ? "ok    " : "GAGAL ") + what + " " + info); if (!ok) { bad++; Console.WriteLine("::error::" + what + " " + info); } }
    static bool Near(Color c, int r, int g, int b, int tol) { return Math.Abs(c.R - r) <= tol && Math.Abs(c.G - g) <= tol && Math.Abs(c.B - b) <= tol; }

    static int Main(string[] a)
    {
        string src = a[0], dst = Path.Combine(Path.GetTempPath(), "tes-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(dst);
        Func<string, ReduceResult> run = f => Reducer.Run(Path.Combine(src, f), dst, Level.Maksimal, p => { }, () => false);

        var r = run("miring.jpg");
        using (var b = new Bitmap(r.Output))
        {
            Check("foto lebih kecil", r.After < r.Before, r.Before + " -> " + r.After);
            Check("ukuran diputar", b.Width == 1067 && b.Height == 1600, b.Width + "x" + b.Height);
            Check("arah benar", Near(b.GetPixel(200, 200), 30, 30, 220, 12) && Near(b.GetPixel(900, 200), 220, 30, 30, 12), b.GetPixel(200, 200) + " " + b.GetPixel(900, 200));
            Check("tanggal disimpan", b.PropertyIdList.Contains(0x9003));
            Check("GPS dibuang", !b.PropertyIdList.Any(i => i <= 0x1F));
            Check("tanpa catatan arah", !b.PropertyIdList.Contains(0x112));
        }
        r = run("p3.jpg");
        using (var b = new Bitmap(r.Output)) Check("profil warna diterapkan", Near(b.GetPixel(50, 50), 213, 115, 42, 6), b.GetPixel(50, 50).ToString());
        r = run("transparan.png");
        using (var b = new Bitmap(r.Output)) Check("PNG tetap transparan", r.Output.EndsWith(".png") && b.GetPixel(2, 2).A == 0 && b.GetPixel(800, 500).A == 255, r.Before + " -> " + r.After);
        string ext;
        Photo.Shrink(File.ReadAllBytes(Path.Combine(src, "layar.png")), Level.Sedang, out ext);
        Check("PNG biasa jadi JPG", ext == ".jpg");
        string bmp = Path.Combine(dst, "gambar.bmp");
        using (var b = new Bitmap(Path.Combine(src, "layar.png"))) b.Save(bmp, System.Drawing.Imaging.ImageFormat.Bmp);
        r = Reducer.Run(bmp, dst, Level.Ringan, p => { }, () => false);
        Check("BMP jadi JPG", r.Output != null && r.Output.EndsWith("gambar-kecil.jpg"));
        try { r = run("cmyk.jpg"); Check("CMYK ditolak", false, "tidak ditolak"); }
        catch (Exception e) { Check("CMYK ditolak", e is PhotoUnsupportedException, e.GetType().Name); }

        r = run("dokumen.pdf");
        Check("PDF mengecil", r.Output != null && r.Images == 1 && new PdfFile(File.ReadAllBytes(r.Output)).Pages == 2, r.Before + " -> " + r.After);
        string first = r.Output;
        r = run("dokumen.pdf");
        Check("tidak menimpa", r.Output != first && File.Exists(first), Path.GetFileName(r.Output));
        Check("tanpa file sisa", Directory.GetFiles(dst, "*.tmp").Length == 0);
        Directory.Delete(dst, true);
        return bad;
    }
}
