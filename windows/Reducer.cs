// Mengecilkan foto di dalam PDF, membuang sisa revisi lama, lalu menulis file baru.
using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.IO;
using System.Runtime.InteropServices;
using System.Text;

namespace PdfReducer
{
    enum Level { Ringan, Sedang, Maksimal, Target }

    sealed class ReduceResult { public long Before, After; public int Images; public bool Signed, Missed; public string Output; }

    sealed class Reducer
    {
        static readonly int[] Dpi = { 200, 150, 110 };
        static readonly long[] Quality = { 82, 70, 50 };
        static readonly ImageCodecInfo Jpeg = Array.Find(ImageCodecInfo.GetImageEncoders(), c => c.FormatID == ImageFormat.Jpeg.Guid);

        PdfFile pdf; int maxLong; long quality;
        readonly Action<double> progress; readonly Func<bool> cancelled;
        Dictionary<int, int> number; List<int> order; HashSet<int> masks; bool signed;

        Reducer(Action<double> progress, Func<bool> cancelled) { this.progress = progress; this.cancelled = cancelled; }

        /// Untuk Level.Target, limit adalah ukuran maksimal dalam byte. Missed berarti batas itu tidak tercapai.
        /// Output null berarti hasilnya tidak lebih kecil, dan tidak ada file yang dibuat.
        public static ReduceResult Run(string input, string folder, Level level, Action<double> progress, Func<bool> cancelled, long limit = 0)
        {
            return new Reducer(progress, cancelled).Go(input, folder, level, limit);
        }

        ReduceResult Go(string input, string folder, Level level, long limit)
        {
            byte[] bytes = File.ReadAllBytes(input);
            var r = new ReduceResult { Before = bytes.Length };
            bool target = level == Level.Target;
            if (target && r.Before <= limit) { r.After = r.Before; return r; }
            string temp = Path.Combine(folder, "." + Guid.NewGuid().ToString("N") + ".tmp"), extension = ".pdf";
            bool photo = Photo.Is(input);
            int pages = 0;
            if (!photo)
            {
                pdf = new PdfFile(bytes, cancelled);
                pdf.Retry(Collect);
                r.Signed = signed;
                pages = pdf.Pages;
            }
            // Tulis satu percobaan ke file, kembalikan ukurannya.
            Func<string, double, long> attempt = (path, t) =>
            {
                if (cancelled()) throw new OperationCanceledException();
                if (photo) File.WriteAllBytes(path, Photo.Shrink(bytes, target ? Between(4000, 640, t) : Photo.LongSide[(int)level], target ? Between(92, 45, t) : Photo.Quality[(int)level], out extension));
                else
                {
                    maxLong = Math.Max(1, (int)Math.Min(20000, pdf.LongestSide / 72 * (target ? Between(300, 85, t) : Dpi[(int)level])));
                    quality = target ? Between(90, 38, t) : Quality[(int)level];
                    using (var o = new FileStream(path, FileMode.Create, FileAccess.Write, FileShare.None, 1 << 16)) r.Images = Write(o);
                }
                return new FileInfo(path).Length;
            };
            string trial = temp + "2";
            try
            {
                step = 0; steps = target ? Tries + 1 : 1;
                r.After = attempt(temp, 1);
                r.Missed = target && r.After > limit;
                if (target && !r.Missed)
                {
                    // Cari kualitas terbaik yang masih muat. 0 = paling bagus, 1 = paling kecil.
                    double good = 1, bad = 0;
                    for (step = 1; step <= Tries; step++)
                    {
                        double t = step == 1 ? 0 : (good + bad) / 2;
                        long size = attempt(trial, t);
                        progress((step + 1.0) / steps);
                        if (size > limit) { bad = t; continue; }
                        good = t; r.After = size;
                        File.Delete(temp); File.Move(trial, temp);
                        if (t == 0 || size > limit * 0.96) break;
                    }
                }
                pdf = null; bytes = null;
                if (r.After >= r.Before * 0.99) return r;
                // Baca ulang hasilnya sebelum diberikan ke pengguna.
                if (!photo && new PdfFile(File.ReadAllBytes(temp), cancelled).Pages != pages) throw new PdfBrokenException("verify");
                r.Output = MoveToFree(temp, folder, Path.GetFileNameWithoutExtension(input) + "-kecil", extension);
                return r;
            }
            finally { foreach (string f in new[] { temp, trial }) if (File.Exists(f)) File.Delete(f); }
        }
        const int Tries = 7;
        int step, steps;
        static int Between(double best, double least, double t) { return (int)Math.Round(best * Math.Pow(least / best, t)); }
        // File yang sudah ada tidak pernah ditimpa.
        static string MoveToFree(string temp, string folder, string name, string extension)
        {
            for (int i = 1; ; i++)
            {
                string path = Path.Combine(folder, name + (i == 1 ? "" : " (" + i + ")") + extension);
                if (File.Exists(path)) continue;
                try { File.Move(temp, path); return path; }
                catch (IOException) { if (!File.Exists(path)) throw; }
            }
        }

        // Kumpulkan hanya objek yang masih dipakai, mulai dari akar dokumen.
        void Collect()
        {
            number = new Dictionary<int, int>(); order = new List<int>(); masks = new HashSet<int>(); signed = false;
            var stack = new Stack<object>();
            foreach (string k in new[] { "Info", "Root" }) if (pdf.Trailer.ContainsKey(k)) stack.Push(pdf.Trailer[k]);
            while (stack.Count > 0)
            {
                object o = stack.Pop();
                var rf = o as PdfRef;
                if (rf != null)
                {
                    if (number.ContainsKey(rf.Num)) continue;
                    o = pdf.Resolve(rf);
                    if (o == null) continue;
                    number[rf.Num] = 0;
                    order.Add(rf.Num);
                }
                var s = o as PdfStream;
                var d = s != null ? s.Dict : o as PdfDict;
                var l = o as List<object>;
                if (d != null)
                {
                    if (d.ContainsKey("ByteRange")) signed = true;
                    foreach (var kv in d)
                    {
                        if (s != null && kv.Key == "Length") continue;
                        if (kv.Key == "SMask" && kv.Value is PdfRef) masks.Add(((PdfRef)kv.Value).Num);
                        if (kv.Value is PdfRef || kv.Value is PdfDict || kv.Value is List<object>) stack.Push(kv.Value);
                    }
                }
                else if (l != null) foreach (object v in l) if (v is PdfRef || v is PdfDict || v is List<object>) stack.Push(v);
            }
            for (int i = 0; i < order.Count; i++) number[order[i]] = i + 1;
        }

        // ---- menulis ----
        int Write(Stream o)
        {
            int images = 0, next = order.Count + 1;
            var where = new List<long[]> { new long[] { 0, 0, 65535 } };
            for (int i = 0; i < order.Count; i++) where.Add(null);
            Ascii(o, "%PDF-" + pdf.Version + "\n%\u00e2\u00e3\u00cf\u00d3\n");

            var small = new List<int>();
            for (int i = 0; i < order.Count; i++)
            {
                if (cancelled()) throw new OperationCanceledException();
                var s = pdf.Resolve(new PdfRef(order[i])) as PdfStream;
                if (s == null) { small.Add(order[i]); continue; }
                PdfStream better = null;
                if (pdf.NameOf(s.Dict, "Subtype") == "Image" && !masks.Contains(order[i]))
                {
                    try { better = Shrink(s); }
                    catch (OutOfMemoryException) { }
                    catch (ArgumentException) { }
                    catch (ExternalException) { }
                    catch (OverflowException) { } // gambar yang tidak bisa dibaca dibiarkan seperti aslinya
                    if (better != null) images++;
                }
                where[i + 1] = new long[] { 1, o.Position, 0 };
                WriteStream(o, i + 1, better ?? Pack(s));
                progress((step + (i + 1.0) / order.Count) / steps);
            }

            for (int at = 0; at < small.Count; at += 100)
            {
                int n = Math.Min(100, small.Count - at), id = next++;
                var head = new StringBuilder(); var body = new MemoryStream();
                for (int k = 0; k < n; k++)
                {
                    int old = small[at + k];
                    head.Append(number[old]).Append(' ').Append(body.Length).Append(' ');
                    Put(body, pdf.Resolve(new PdfRef(old)));
                    body.WriteByte(10);
                    where[number[old]] = new long[] { 2, id, k };
                }
                byte[] h = Encoding.ASCII.GetBytes(head.ToString()), all = new byte[h.Length + body.Length];
                h.CopyTo(all, 0); body.ToArray().CopyTo(all, h.Length);
                where.Add(new long[] { 1, o.Position, 0 });
                var d = new PdfDict { { "Type", new PdfName("ObjStm") }, { "N", Num(n) }, { "First", Num(h.Length) }, { "Filter", new PdfName("FlateDecode") } };
                byte[] z = Zlib.Deflate(all, 0, all.Length);
                WriteStream(o, id, new PdfStream(d, z, 0, z.Length));
            }

            long start = o.Position;
            where.Add(new long[] { 1, start, 0 });
            var table = new byte[where.Count * 8]; var prev = new byte[7];
            for (int i = 0; i < where.Count; i++)
            {
                long[] w = where[i];
                var row = new byte[] { (byte)w[0], (byte)(w[1] >> 24), (byte)(w[1] >> 16), (byte)(w[1] >> 8), (byte)w[1], (byte)(w[2] >> 8), (byte)w[2] };
                table[i * 8] = 2;
                for (int k = 0; k < 7; k++) table[i * 8 + 1 + k] = (byte)(row[k] - prev[k]);
                prev = row;
            }
            byte[] packed = Zlib.Deflate(table, 0, table.Length);
            var t = new PdfDict {
                { "Type", new PdfName("XRef") }, { "Size", Num(where.Count) }, { "W", new List<object> { Num(1), Num(4), Num(2) } },
                { "Filter", new PdfName("FlateDecode") }, { "DecodeParms", new PdfDict { { "Predictor", Num(12) }, { "Columns", Num(7) } } } };
            foreach (string k in new[] { "Root", "Info" }) if (pdf.Trailer.ContainsKey(k)) t[k] = pdf.Trailer[k];
            if (pdf.Trailer.ContainsKey("ID")) { object idv = pdf.Resolve(pdf.Trailer["ID"]); if (idv != null) t["ID"] = idv; }
            WriteStream(o, next, new PdfStream(t, packed, 0, packed.Length));
            Ascii(o, "startxref\n" + start + "\n%%EOF\n");
            return images;
        }
        static PdfRaw Num(long n) { return new PdfRaw(n.ToString(System.Globalization.CultureInfo.InvariantCulture)); }
        static void Ascii(Stream o, string s) { byte[] b = PdfFile.Latin.GetBytes(s); o.Write(b, 0, b.Length); }

        void WriteStream(Stream o, int id, PdfStream s)
        {
            Ascii(o, id + " 0 obj\n");
            var d = new PdfDict(s.Dict);
            d["Length"] = Num(s.Len);
            Put(o, d);
            Ascii(o, "\nstream\n");
            o.Write(s.Buf, s.Off, s.Len);
            Ascii(o, "\nendstream\nendobj\n");
        }
        void Put(Stream o, object v)
        {
            var raw = v as PdfRaw; var name = v as PdfName; var rf = v as PdfRef; var d = v as PdfDict; var l = v as List<object>;
            if (raw != null) o.Write(raw.Buf, raw.Off, raw.Len);
            else if (name != null)
            {
                o.WriteByte((byte)'/');
                foreach (char c in name.Key)
                    if (c > 32 && c < 127 && "()<>[]{}/%#".IndexOf(c) < 0) o.WriteByte((byte)c); else Ascii(o, "#" + ((int)c).ToString("X2"));
            }
            else if (rf != null)
            {
                int n;
                Ascii(o, number.TryGetValue(rf.Num, out n) ? n + " 0 R" : "null");
            }
            else if (d != null)
            {
                Ascii(o, "<<");
                foreach (var kv in d)
                {
                    Put(o, new PdfName(kv.Key));
                    if (!(kv.Value is PdfName || kv.Value is PdfDict || kv.Value is List<object>)) o.WriteByte(32);
                    Put(o, kv.Value);
                }
                Ascii(o, ">>");
            }
            else if (l != null)
            {
                o.WriteByte((byte)'[');
                for (int i = 0; i < l.Count; i++) { if (i > 0) o.WriteByte(32); Put(o, l[i]); }
                o.WriteByte((byte)']');
            }
            else Ascii(o, "null");
        }

        // ---- isi stream ----
        PdfStream Pack(PdfStream s)
        {
            // XMP sengaja dibiarkan terbaca oleh program lain.
            if (s.Dict.ContainsKey("Filter") || s.Dict.ContainsKey("F") || s.Len < 64 || pdf.NameOf(s.Dict, "Type") == "Metadata") return s;
            byte[] z = Zlib.Deflate(s.Buf, s.Off, s.Len);
            if (z.Length >= s.Len) return s;
            var d = new PdfDict(s.Dict);
            d["Filter"] = new PdfName("FlateDecode");
            d.Remove("DecodeParms");
            return new PdfStream(d, z, 0, z.Length);
        }

        sealed class Space { public int N; public byte[] Palette; }

        // Hanya abu-abu, RGB, dan palet RGB. CMYK dan warna khusus cetak tidak disentuh.
        Space ColorSpace(object o)
        {
            o = pdf.Resolve(o);
            var name = o as PdfName; var l = o as List<object>;
            if (name != null) return name.Key == "DeviceRGB" ? new Space { N = 3 } : name.Key == "DeviceGray" ? new Space { N = 1 } : null;
            if (l == null || l.Count == 0) return null;
            var kind = pdf.Resolve(l[0]) as PdfName;
            if (kind == null) return null;
            if (l.Count == 1) return ColorSpace(kind);
            if (kind.Key == "CalRGB") return new Space { N = 3 };
            if (kind.Key == "CalGray") return new Space { N = 1 };
            if (kind.Key == "ICCBased")
            {
                var s = pdf.Resolve(l[1]) as PdfStream;
                if (s == null || pdf.NameOf(s.Dict, "Alternate") == "Lab") return null;
                int n = pdf.Number(pdf.Get(s.Dict, "N"), 0);
                return n == 1 || n == 3 ? new Space { N = n } : null;
            }
            if (kind.Key == "Indexed" && l.Count >= 4 && !(pdf.Resolve(l[1]) is List<object> && IsIndexed(l[1])))
            {
                Space b = ColorSpace(l[1]);
                object table = pdf.Resolve(l[3]);
                byte[] p = table is PdfStream ? pdf.Decode((PdfStream)table) : table is PdfRaw ? StringBytes((PdfRaw)table) : null;
                if (b == null || b.N != 3 || p == null) return null;
                Array.Resize(ref p, 768);
                return new Space { N = 1, Palette = p };
            }
            return null;
        }
        bool IsIndexed(object o) { var l = pdf.Resolve(o) as List<object>; var k = l != null && l.Count > 0 ? pdf.Resolve(l[0]) as PdfName : null; return k != null && k.Key == "Indexed"; }

        static byte[] StringBytes(PdfRaw r)
        {
            var o = new MemoryStream(); byte[] b = r.Buf; int end = r.Off + r.Len - 1, p = r.Off + 1;
            if (b[r.Off] == '<')
            {
                int hi = -1;
                for (; p < end; p++) { int v = PdfLexer.Hex(b[p]); if (v < 0) continue; if (hi < 0) hi = v; else { o.WriteByte((byte)(hi * 16 + v)); hi = -1; } }
                if (hi >= 0) o.WriteByte((byte)(hi * 16));
                return o.ToArray();
            }
            if (b[r.Off] != '(') return null;
            while (p < end)
            {
                int c = b[p++];
                if (c == 13) { if (p < end && b[p] == 10) p++; c = 10; }
                else if (c == '\\' && p < end)
                {
                    c = b[p++];
                    if (c >= '0' && c <= '7')
                    {
                        c -= '0';
                        for (int k = 0; k < 2 && p < end && b[p] >= '0' && b[p] <= '7'; k++) c = c * 8 + b[p++] - '0';
                    }
                    else if (c == 13) { if (p < end && b[p] == 10) p++; continue; }
                    else if (c == 10) continue;
                    else { int k = "nrtbf".IndexOf((char)c); if (k >= 0) c = "\n\r\t\b\f"[k]; }
                }
                o.WriteByte((byte)c);
            }
            return o.ToArray();
        }

        PdfStream Shrink(PdfStream s)
        {
            PdfDict d = s.Dict;
            // Kasus yang artinya berubah kalau piksel diganti: lewati saja.
            var im = pdf.Get(d, "ImageMask") as PdfRaw;
            if (im != null && im.ToString() == "true") return null;
            if (pdf.Get(d, "Decode") != null || pdf.Get(d, "Mask") is List<object>) return null;
            var sm = pdf.Get(d, "SMask") as PdfStream;
            if (sm != null && sm.Dict.ContainsKey("Matte")) return null;
            int w = pdf.Number(pdf.Get(d, "Width"), 0), h = pdf.Number(pdf.Get(d, "Height"), 0);
            if (w < 1 || h < 1 || (long)w * h < 4096 || (long)w * h > 150000000 || s.Len < 2048) return null;
            if (Math.Max(w, h) > 10L * Math.Min(w, h)) return null; // pita panjang: patokan resolusi halaman tidak berlaku
            Space cs = d.ContainsKey("ColorSpace") ? ColorSpace(d["ColorSpace"]) : null;
            if (cs == null) return null;

            if (Hollow(w, h, cs.N, s.Len)) return null;
            bool jpeg;
            byte[] data = pdf.Decode(s, out jpeg, ((long)w * cs.N + 1) * h);
            if (data == null) return null;
            byte[] result; int tw, th;
            if (jpeg)
            {
                if (cs.Palette != null) return null;
                data = CleanJpeg(data, cs.N);
                if (data == null) return null;
                using (var ms = new MemoryStream(data))
                using (var img = Image.FromStream(ms, false, false))
                {
                    if ((long)img.Width * img.Height > 150000000 || Hollow(img.Width, img.Height, cs.N, s.Len)) return null; // ukuran di PDF bisa berbeda dari isi JPEG
                    result = Encode(img, out tw, out th);
                }
            }
            else
            {
                if (pdf.Number(pdf.Get(d, "BitsPerComponent"), 8) != 8 || data.Length < (long)w * h * cs.N) return null;
                using (Bitmap img = ToBitmap(data, w, h, cs)) { data = null; result = Encode(img, out tw, out th); }
            }
            if (result.Length > s.Len * 0.95) return null;

            var n = new PdfDict(d);
            n["Width"] = Num(tw); n["Height"] = Num(th); n["BitsPerComponent"] = Num(8);
            n["Filter"] = new PdfName("DCTDecode");
            n.Remove("DecodeParms");
            // Profil RGB asli tetap dipakai kalau ada.
            if (cs.N != 3) n["ColorSpace"] = new PdfName("DeviceRGB");
            return new PdfStream(n, result, 0, result.Length);
        }

        // Gambar raksasa yang nyaris kosong: sudah kecil di file, tetapi memakan ratusan MB saat dibuka.
        static bool Hollow(int w, int h, int n, int stored) { long raw = (long)w * h * n; return raw > 64000000 && raw / 100 > stored; }

        byte[] Encode(Image img, out int tw, out int th)
        {
            double scale = Math.Min(1, (double)maxLong / Math.Max(img.Width, img.Height));
            tw = Math.Max(1, (int)Math.Round(img.Width * scale)); th = Math.Max(1, (int)Math.Round(img.Height * scale));
            using (Bitmap small = Resize(img, tw, th, PixelFormat.Format24bppRgb))
            using (var o = new MemoryStream())
            {
                SaveJpeg(small, o, quality);
                return o.ToArray();
            }
        }
        public static Bitmap Resize(Image img, int w, int h, PixelFormat format)
        {
            var small = new Bitmap(w, h, format);
            using (Graphics g = Graphics.FromImage(small))
            using (var edge = new ImageAttributes())
            {
                edge.SetWrapMode(WrapMode.TileFlipXY); // tanpa ini muncul garis tipis di tepi foto
                g.CompositingMode = CompositingMode.SourceCopy;
                g.InterpolationMode = w < img.Width || h < img.Height ? InterpolationMode.HighQualityBicubic : InterpolationMode.NearestNeighbor;
                g.PixelOffsetMode = PixelOffsetMode.HighQuality;
                g.DrawImage(img, new Rectangle(0, 0, w, h), 0, 0, img.Width, img.Height, GraphicsUnit.Pixel, edge);
            }
            return small;
        }
        public static void SaveJpeg(Bitmap b, Stream o, long quality)
        {
            using (var par = new EncoderParameters(1))
            {
                par.Param[0] = new EncoderParameter(System.Drawing.Imaging.Encoder.Quality, quality);
                b.Save(o, Jpeg, par);
            }
        }

        static Bitmap ToBitmap(byte[] data, int w, int h, Space cs)
        {
            var bmp = new Bitmap(w, h, PixelFormat.Format24bppRgb);
            BitmapData bd = bmp.LockBits(new Rectangle(0, 0, w, h), ImageLockMode.WriteOnly, PixelFormat.Format24bppRgb);
            var row = new byte[w * 3]; int p = 0;
            for (int y = 0; y < h; y++)
            {
                for (int x = 0; x < row.Length; x += 3)
                {
                    if (cs.Palette != null) { int k = data[p++] * 3; row[x + 2] = cs.Palette[k]; row[x + 1] = cs.Palette[k + 1]; row[x] = cs.Palette[k + 2]; }
                    else if (cs.N == 1) row[x] = row[x + 1] = row[x + 2] = data[p++];
                    else { row[x + 2] = data[p++]; row[x + 1] = data[p++]; row[x] = data[p++]; }
                }
                Marshal.Copy(row, 0, new IntPtr(bd.Scan0.ToInt64() + (long)y * bd.Stride), row.Length);
            }
            bmp.UnlockBits(bd);
            return bmp;
        }

        // PDF mengabaikan rotasi EXIF dan profil warna di dalam JPEG, jadi keduanya dibuang.
        public static byte[] CleanJpeg(byte[] b, int components)
        {
            if (b.Length < 4 || b[0] != 0xFF || b[1] != 0xD8) return null;
            var o = new MemoryStream(b.Length); o.Write(b, 0, 2);
            int found = 0, i = 2;
            while (i + 4 <= b.Length)
            {
                if (b[i] != 0xFF) return null;
                int m = b[i + 1];
                if (m == 0xFF) { i++; continue; }
                if (m == 0xDA) break;
                int end = i + 2 + (b[i + 2] << 8 | b[i + 3]);
                if (end > b.Length) return null;
                if (m >= 0xC0 && m <= 0xCF && m != 0xC4 && m != 0xC8 && m != 0xCC && i + 9 < b.Length) found = b[i + 9];
                if (m == 0xEE && end - i >= 16 && b[i + 4] == 'A' && b[i + 5] == 'd' && b[i + 15] == 0 && components == 3) return null; // JPEG RGB tanpa YCbCr
                if (m != 0xE1 && m != 0xE2) o.Write(b, i, end - i);
                i = end;
            }
            if (found != components) return null;
            o.Write(b, i, b.Length - i);
            return o.ToArray();
        }
    }
}
