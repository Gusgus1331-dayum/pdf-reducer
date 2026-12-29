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

    // PDF yang sengaja dibuat untuk menjatuhkan aplikasi.
    static void Jahat(string dst)
    {
        Func<int, Func<int, string>, string> many = (n, f) => string.Concat(Enumerable.Range(0, n).Select(f));
        const string pages = "2 0 obj\n<</Type/Pages/Kids[3 0 R]/Count 1>>\nendobj\n3 0 obj\n<</Type/Page/Parent 2 0 R/MediaBox[0 0 600 800]>>\nendobj\n";
        byte[] zero = Zlib.Deflate(new byte[396000000], 0, 396000000);
        string z = PdfFile.Latin.GetString(zero), image = "/Type/XObject/Subtype/Image/Width 12000/Height 11000/BitsPerComponent 8/ColorSpace/DeviceRGB/Filter/FlateDecode/Length " + zero.Length + ">>\nstream\n" + z + "\nendstream\nendobj\n";
        zero = null;
        Func<string, string> doc = x => "%PDF-1.5\n1 0 obj\n<</Type/Catalog/Pages 2 0 R/X[4 0 R 5 0 R 6 0 R 7 0 R]>>\nendobj\n" + pages + x;
        var files = new System.Collections.Generic.Dictionary<string, string> {
            { "rantai", doc(many(60000, i => (i + 4) + " 0 obj\n<</Length " + (i + 5) + " 0 R>>\nstream\nabc\nendstream\nendobj\n")) },
            { "stream palsu", "%PDF-1.5\n" + many(300000, i => "stream\n") },
            { "objek tanpa akhir", doc(many(100000, i => (i + 4) + " 0 obj<<>>stream\n")) },
            { "teks tanpa akhir", doc(many(100000, i => (i + 4) + " 0 obj(\n")) },
            { "trailer berulang", doc(many(100000, i => "trailer(\n")) },
            { "gambar mengembang", doc(many(4, i => (i + 4) + " 0 obj\n<<" + image)) },
            { "daftar mengembang", doc(many(8, i => (i + 4) + " 0 obj\n<</Type/ObjStm/N 1/First 4" + image.Replace("/Type/XObject", ""))) },
        };
        z = image = null;
        foreach (var f in files)
        {
            string path = Path.Combine(dst, f.Key + ".pdf"), result;
            File.WriteAllBytes(path, PdfFile.Latin.GetBytes(f.Value));
            GC.Collect();
            long top = 0; bool done = false;
            var watch = new System.Threading.Thread(() => { while (!done) { using (var p = System.Diagnostics.Process.GetCurrentProcess()) top = Math.Max(top, p.PrivateMemorySize64); System.Threading.Thread.Sleep(20); } });
            long start; using (var p = System.Diagnostics.Process.GetCurrentProcess()) start = p.PrivateMemorySize64;
            watch.Start();
            var time = System.Diagnostics.Stopwatch.StartNew();
            try { result = Reducer.Run(path, dst, Level.Maksimal, p => { }, () => false).Output == null ? "tidak mengecil" : "jadi"; }
            catch (Exception e) { result = e.GetType().Name; }
            done = true; watch.Join();
            long mb = (top - start) / 1000000;
            Check("tahan " + f.Key, time.ElapsedMilliseconds < 15000 && mb < 1500, result + ", " + time.ElapsedMilliseconds + " ms, +" + mb + " MB");
        }
        var stop = System.Diagnostics.Stopwatch.StartNew();
        try { Reducer.Run(Path.Combine(dst, "teks tanpa akhir.pdf"), dst, Level.Maksimal, p => { }, () => true); Check("bisa dibatalkan saat membaca", false); }
        catch (Exception e) { Check("bisa dibatalkan saat membaca", e is OperationCanceledException && stop.ElapsedMilliseconds < 2000, e.GetType().Name + " " + stop.ElapsedMilliseconds + " ms"); }
    }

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
        Photo.Shrink(File.ReadAllBytes(Path.Combine(src, "layar.png")), 2560, 75, out ext);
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
        foreach (string f in new[] { "miring.jpg", "transparan.png", "dokumen.pdf" })
            foreach (long max in new long[] { 40000, 25000 })
            {
                r = Reducer.Run(Path.Combine(src, f), dst, Level.Target, p => { }, () => false, max);
                Check("target " + f + " " + max, r.Before <= max ? r.Output == null : !r.Missed && new FileInfo(r.Output).Length <= max && (f.EndsWith(".png") || r.After > max * 0.6), r.Before + " -> " + r.After);
            }
        r = Reducer.Run(Path.Combine(src, "transparan.png"), dst, Level.Target, p => { }, () => false, 1000);
        Check("target mustahil dilaporkan", r.Missed && r.Output != null && r.After < r.Before, r.After.ToString());
        r = Reducer.Run(Path.Combine(src, "miring.jpg"), dst, Level.Target, p => { }, () => false, 900000);
        Check("sudah di bawah batas", r.Output == null && !r.Missed);
        Check("tanpa file sisa", Directory.GetFiles(dst, "*.tmp*").Length == 0);
        Jahat(dst);
        Directory.Delete(dst, true);
        return bad;
    }
}
