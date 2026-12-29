// Pembaca struktur PDF. Isi yang tidak diubah tetap berupa potongan file asli, jadi hemat memori.
using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Text;

namespace PdfReducer
{
    sealed class PdfLockedException : Exception { }
    sealed class PdfBrokenException : Exception { public PdfBrokenException(string m) : base(m) { } }

    /// PDF yang sengaja atau tidak sengaja dibuat sangat berat, supaya aplikasi tidak macet atau kehabisan memori.
    sealed class PdfHeavyException : Exception { }

    sealed class PdfName
    {
        public readonly string Key;
        public PdfName(string key) { Key = key; }
    }
    /// Angka, teks, true/false/null: disalin apa adanya.
    sealed class PdfRaw
    {
        public readonly byte[] Buf; public readonly int Off, Len;
        public PdfRaw(byte[] b, int off, int len) { Buf = b; Off = off; Len = len; }
        public PdfRaw(string s) { Buf = Encoding.ASCII.GetBytes(s); Len = Buf.Length; }
        public override string ToString() { return PdfFile.Latin.GetString(Buf, Off, Len); }
    }
    sealed class PdfRef
    {
        public readonly int Num;
        public PdfRef(int n) { Num = n; }
    }
    sealed class PdfDict : Dictionary<string, object>
    {
        public PdfDict() { }
        public PdfDict(PdfDict d) : base(d) { }
    }
    sealed class PdfStream
    {
        public PdfDict Dict; public byte[] Buf; public int Off, Len;
        public PdfStream(PdfDict d, byte[] b, int off, int len) { Dict = d; Buf = b; Off = off; Len = len; }
    }

    sealed class PdfLexer
    {
        readonly byte[] b; readonly int end; public int Pos; int depth;
        public PdfLexer(byte[] buf, int pos, int end) { b = buf; Pos = pos; this.end = end; }

        public static bool IsSpace(int c) { return c == 32 || (c >= 9 && c <= 13 && c != 11) || c == 0; }
        static bool IsDelim(int c) { return c == '(' || c == ')' || c == '<' || c == '>' || c == '[' || c == ']' || c == '{' || c == '}' || c == '/' || c == '%'; }
        static bool IsRegular(int c) { return !IsSpace(c) && !IsDelim(c); }

        public void Skip()
        {
            while (Pos < end)
            {
                if (IsSpace(b[Pos])) Pos++;
                else if (b[Pos] == '%') { while (Pos < end && b[Pos] != 10 && b[Pos] != 13) Pos++; }
                else break;
            }
        }
        public bool At(string s)
        {
            if (Pos + s.Length > end) return false;
            for (int i = 0; i < s.Length; i++) if (b[Pos + i] != s[i]) return false;
            return true;
        }
        public bool Take(string s)
        {
            Skip();
            if (!At(s)) return false;
            Pos += s.Length;
            return true;
        }
        /// Bilangan bulat tanpa tanda, atau -1 (posisi tidak berubah).
        public long Int()
        {
            int save = Pos;
            Skip();
            int start = Pos; long v = 0;
            while (Pos < end && b[Pos] >= '0' && b[Pos] <= '9' && Pos - start < 18) v = v * 10 + b[Pos++] - '0';
            if (Pos == start || (Pos < end && IsRegular(b[Pos]) && b[Pos] != 'o')) { Pos = save; return -1; }
            return v;
        }

        /// null berarti tidak ada objek lagi di sini.
        public object Parse()
        {
            Skip();
            if (Pos >= end) return null;
            int c = b[Pos], start = Pos;
            if (c == '/') return Name();
            if (c == '(') return Text();
            if (c == '[')
            {
                Enter(); Pos++;
                var list = new List<object>();
                while (true)
                {
                    Skip();
                    if (Pos >= end || At("endobj") || At(">>")) break;
                    if (b[Pos] == ']') { Pos++; break; }
                    object v = Parse();
                    if (v != null) list.Add(v);
                }
                depth--;
                return list;
            }
            if (c == '<')
            {
                if (Pos + 1 < end && b[Pos + 1] == '<') return Dict();
                while (Pos < end && b[Pos] != '>') Pos++;
                if (Pos < end) Pos++;
                return new PdfRaw(b, start, Pos - start);
            }
            if (!IsRegular(c)) { Pos++; return null; }

            if (c >= '0' && c <= '9')
            {
                long num = Int();
                if (num >= 0)
                {
                    int afterNum = Pos;
                    if (Int() >= 0)
                    {
                        Skip();
                        if (Pos < end && b[Pos] == 'R' && (Pos + 1 >= end || !IsRegular(b[Pos + 1])))
                        {
                            Pos++;
                            return new PdfRef(num > int.MaxValue ? -1 : (int)num);
                        }
                    }
                    Pos = afterNum;
                    return new PdfRaw(b, start, Pos - start);
                }
            }
            while (Pos < end && IsRegular(b[Pos])) Pos++;
            return new PdfRaw(b, start, Pos - start);
        }
        void Enter() { if (++depth > 200) throw new PdfBrokenException("nesting"); }

        PdfName Name()
        {
            Pos++;
            var sb = new StringBuilder();
            while (Pos < end && IsRegular(b[Pos]))
            {
                int hi, lo;
                if (b[Pos] == '#' && Pos + 2 < end && (hi = Hex(b[Pos + 1])) >= 0 && (lo = Hex(b[Pos + 2])) >= 0) { sb.Append((char)(hi * 16 + lo)); Pos += 3; }
                else sb.Append((char)b[Pos++]);
            }
            return new PdfName(sb.ToString());
        }
        public static int Hex(int c)
        {
            return c >= '0' && c <= '9' ? c - '0' : c >= 'a' && c <= 'f' ? c - 'a' + 10 : c >= 'A' && c <= 'F' ? c - 'A' + 10 : -1;
        }
        PdfRaw Text()
        {
            int start = Pos, level = 0;
            while (Pos < end)
            {
                int c = b[Pos++];
                if (c == '\\') Pos++;
                else if (c == '(') level++;
                else if (c == ')' && --level == 0) return new PdfRaw(b, start, Pos - start);
            }
            throw new PdfBrokenException("string");
        }
        PdfDict Dict()
        {
            Enter(); Pos += 2;
            var d = new PdfDict();
            while (true)
            {
                Skip();
                if (Pos >= end || At("endobj") || At("stream")) break;
                if (At(">>")) { Pos += 2; break; }
                if (b[Pos] != '/') { int p = Pos; Parse(); if (Pos == p) Pos++; continue; }
                string key = Name().Key;
                Skip();
                if (At(">>") || At("endobj")) continue;
                object v = Parse();
                if (v != null) d[key] = v;
            }
            depth--;
            return d;
        }
    }

    sealed class PdfFile
    {
        public static readonly Encoding Latin = Encoding.GetEncoding(28591);
        struct Entry { public int Kind; public int Off; public int Index; } // 0 kosong, 1 di file, 2 di object stream

        readonly byte[] b;
        readonly Dictionary<int, Entry> xref = new Dictionary<int, Entry>();
        readonly Dictionary<int, object> cache = new Dictionary<int, object>();
        readonly HashSet<int> loading = new HashSet<int>();
        readonly Func<bool> cancelled;
        int shift, deep; bool rebuilt; long work, tables;
        public PdfDict Trailer = new PdfDict();
        public int Pages; public double LongestSide; public string Version = "1.5";

        public PdfFile(byte[] bytes, Func<bool> cancelled = null)
        {
            b = bytes; this.cancelled = cancelled;
            shift = Math.Max(0, Find("%PDF-", 0, Math.Min(b.Length, 2048)));
            if (Find("%PDF-", 0, Math.Min(b.Length, 2048)) < 0) throw new PdfBrokenException("header");
            if (shift + 8 <= b.Length) { string v = Latin.GetString(b, shift + 5, 3); if (string.CompareOrdinal(v, "1.5") > 0 && string.CompareOrdinal(v, "2.0") <= 0) Version = v; }
            try { ReadXref(); CheckLock(); ReadPages(); }
            catch (PdfLockedException) { throw; }
            catch (OutOfMemoryException) { throw; }
            catch (PdfHeavyException) { throw; }
            catch (OperationCanceledException) { throw; }
            catch (Exception) { Rebuild(); }
            if (Pages == 0 && !rebuilt) Rebuild();
            if (Pages == 0) throw new PdfBrokenException("pages");
        }

        void CheckLock() { if (Trailer.ContainsKey("Encrypt") && Resolve(Trailer["Encrypt"]) is PdfDict) throw new PdfLockedException(); }

        /// Jalankan pekerjaan; kalau daftar objek ternyata salah, susun ulang lalu coba sekali lagi.
        public void Retry(Action work)
        {
            try { work(); }
            catch (PdfBrokenException) { if (rebuilt) throw; Rebuild(); work(); }
        }

        // Batas kerja dihitung dari ukuran file, jauh di atas kebutuhan PDF biasa.
        void Spend(long bytes)
        {
            work += bytes;
            if (work > 400000000 + 50L * b.Length) throw new PdfHeavyException();
            if (cancelled != null && cancelled()) throw new OperationCanceledException();
        }
        /// Untuk daftar objek: isinya menjadi banyak objek kecil di memori.
        byte[] DecodeTable(PdfStream s)
        {
            bool jpeg; long most = 32000000 + 32L * b.Length;
            byte[] d = Decode(s, out jpeg, most + 1);
            if (jpeg) return null;
            if (d != null && (tables += d.Length) > most) throw new PdfHeavyException();
            return d;
        }
        // Yang sudah pasti tidak ada tidak dicari lagi dari awal.
        readonly Dictionary<string, int> missing = new Dictionary<string, int>();
        int FindToEnd(string s, int from)
        {
            int m;
            if (missing.TryGetValue(s, out m) && from >= m) return -1;
            int at = Find(s, from, b.Length);
            Spend((at < 0 ? b.Length : at) - from);
            if (at < 0) missing[s] = from;
            return at;
        }
        int Find(string s, int from, int to)
        {
            for (int i = Math.Max(0, from); i <= to - s.Length; i++)
            {
                if (b[i] != s[0]) continue;
                int j = 1;
                while (j < s.Length && b[i + j] == s[j]) j++;
                if (j == s.Length) return i;
            }
            return -1;
        }

        // ---- daftar objek ----
        void ReadXref()
        {
            int at = -1;
            for (int i = b.Length - 9; i >= Math.Max(0, b.Length - 2048); i--) if (b[i] == 's' && Find("startxref", i, i + 9) == i) { at = i; break; }
            if (at < 0) throw new PdfBrokenException("startxref");
            long pos = new PdfLexer(b, at + 9, b.Length).Int();
            var seen = new HashSet<long>();
            bool first = true;
            while (pos >= 0 && seen.Add(pos))
            {
                PdfDict t = Section(pos);
                if (first) { Trailer = t; first = false; }
                pos = t.ContainsKey("Prev") ? Number(t["Prev"], -1) : -1;
            }
            if (!(Get(Trailer, "Root") is PdfDict)) throw new PdfBrokenException("root");
        }
        PdfDict Section(long pos)
        {
            pos += shift;
            if (pos >= b.Length) throw new PdfBrokenException("xref");
            var lx = new PdfLexer(b, (int)pos, b.Length);
            if (!lx.Take("xref")) return StreamSection((int)pos);
            var free = new List<int>();
            while (!lx.Take("trailer"))
            {
                long start = lx.Int(), count = lx.Int();
                if (start < 0 || count < 0) throw new PdfBrokenException("xref");
                for (long i = 0; i < count; i++)
                {
                    long off = lx.Int();
                    if (off < 0 || lx.Int() < 0) throw new PdfBrokenException("xref");
                    int n = checked((int)(start + i));
                    if (lx.Take("n")) Add(n, new Entry { Kind = 1, Off = checked((int)(off + shift)) });
                    else if (lx.Take("f")) free.Add(n);
                    else throw new PdfBrokenException("xref");
                }
            }
            var d = lx.Parse() as PdfDict;
            if (d == null) throw new PdfBrokenException("trailer");
            if (d.ContainsKey("XRefStm")) { long p = Number(d["XRefStm"], -1); if (p >= 0) StreamSection((int)(p + shift)); }
            foreach (int n in free) Add(n, new Entry());
            return d;
        }
        void Add(int n, Entry e) { if (!xref.ContainsKey(n)) xref[n] = e; }

        PdfDict StreamSection(int pos)
        {
            int num;
            var s = ReadObject(pos, out num) as PdfStream;
            if (s == null) throw new PdfBrokenException("xref stream");
            byte[] data = DecodeTable(s);
            var w = Get(s.Dict, "W") as List<object>;
            if (data == null || w == null || w.Count < 3) throw new PdfBrokenException("xref stream");
            int w0 = Number(w[0], 0), w1 = Number(w[1], 0), w2 = Number(w[2], 0), p = 0;
            if (w0 < 0 || w1 < 1 || w2 < 0) throw new PdfBrokenException("xref stream");
            var index = Get(s.Dict, "Index") as List<object> ?? new List<object> { new PdfRaw("0"), s.Dict.ContainsKey("Size") ? s.Dict["Size"] : new PdfRaw("0") };
            for (int k = 0; k + 1 < index.Count; k += 2)
            {
                int start = Number(index[k], 0), count = Number(index[k + 1], 0);
                for (int i = 0; i < count && p + w0 + w1 + w2 <= data.Length; i++)
                {
                    long type = w0 == 0 ? 1 : Big(data, ref p, w0), x = Big(data, ref p, w1), y = Big(data, ref p, w2);
                    if (type == 1) Add(start + i, new Entry { Kind = 1, Off = checked((int)(x + shift)) });
                    else if (type == 2) Add(start + i, new Entry { Kind = 2, Off = checked((int)x), Index = (int)y });
                    else Add(start + i, new Entry());
                }
            }
            return s.Dict;
        }
        static long Big(byte[] d, ref int p, int n) { long v = 0; while (n-- > 0) v = v << 8 | d[p++]; return v; }

        // File yang daftarnya rusak: telusuri seluruh isi file.
        void Rebuild()
        {
            rebuilt = true; work = tables = 0;
            xref.Clear(); cache.Clear(); loading.Clear(); Pages = 0; LongestSide = 0;
            var found = new List<KeyValuePair<int, int>>();
            var trailer = new PdfDict();
            for (int i = 0; i < b.Length - 3; i++)
            {
                if (b[i] == 'o' && b[i + 1] == 'b' && b[i + 2] == 'j')
                {
                    int p = i - 1;
                    while (p >= 0 && PdfLexer.IsSpace(b[p])) p--;
                    int g = p;
                    while (p >= 0 && b[p] >= '0' && b[p] <= '9') p--;
                    if (p == g || p < 0 || !PdfLexer.IsSpace(b[p])) continue;
                    while (p >= 0 && PdfLexer.IsSpace(b[p])) p--;
                    int last = p;
                    while (p >= 0 && b[p] >= '0' && b[p] <= '9') p--;
                    if (p == last || last - p > 9) continue;
                    found.Add(new KeyValuePair<int, int>((int)new PdfLexer(b, p + 1, b.Length).Int(), p + 1));
                    i += 2;
                }
                else if (b[i] == 's' && i > 0 && b[i - 1] != 'd' && (b[i + 6 < b.Length ? i + 6 : i] == 13 || b[i + 6 < b.Length ? i + 6 : i] == 10) && Find("stream", i, i + 6) == i)
                {
                    int e = FindToEnd("endstream", i + 6);
                    if (e > 0) i = e + 8;
                }
                else if (b[i] == 't' && i + 7 < b.Length && Find("trailer", i, i + 7) == i)
                {
                    var lx = new PdfLexer(b, i + 7, b.Length);
                    try { Merge(trailer, lx.Parse() as PdfDict); } catch (PdfBrokenException) { }
                    Spend(lx.Pos - i);
                }
            }
            foreach (var f in found) xref[f.Key] = new Entry { Kind = 1, Off = f.Value };
            PdfRef catalog = null;
            foreach (var f in found)
            {
                if (xref[f.Key].Kind != 1 || xref[f.Key].Off != f.Value) continue;
                try
                {
                    int num;
                    object o = ReadObject(f.Value, out num);
                    var s = o as PdfStream;
                    var d = s != null ? s.Dict : o as PdfDict;
                    if (d == null) continue;
                    string type = NameOf(d, "Type");
                    if (type == "Catalog") catalog = new PdfRef(f.Key);
                    else if (type == "XRef") Merge(trailer, d);
                    else if (type == "ObjStm" && s != null)
                        foreach (int n in Members(s).Keys)
                            if (!xref.ContainsKey(n) || xref[n].Kind == 2 || xref[n].Off < f.Value) xref[n] = new Entry { Kind = 2, Off = f.Key };
                }
                catch (PdfBrokenException) { }
            }
            Trailer = trailer;
            cache.Clear();
            CheckLock();
            if (!(Get(Trailer, "Root") is PdfDict))
            {
                if (catalog == null)
                    foreach (int n in new List<int>(xref.Keys)) { var d = Resolve(new PdfRef(n)) as PdfDict; if (d != null && NameOf(d, "Type") == "Catalog") catalog = new PdfRef(n); }
                if (catalog == null) throw new PdfBrokenException("root");
                Trailer["Root"] = catalog;
            }
            ReadPages();
        }
        static void Merge(PdfDict to, PdfDict from)
        {
            if (from == null) return;
            foreach (string k in new[] { "Root", "Info", "ID", "Encrypt" }) if (from.ContainsKey(k)) to[k] = from[k];
        }

        // ---- objek ----
        public object Resolve(object o)
        {
            for (int i = 0; o is PdfRef && i < 20; i++) o = Load(((PdfRef)o).Num);
            return o is PdfRef ? null : o;
        }
        public object Get(PdfDict d, string key) { object v; return d.TryGetValue(key, out v) ? Resolve(v) : null; }
        public string NameOf(PdfDict d, string key) { var n = Get(d, key) as PdfName; return n == null ? null : n.Key; }
        public int Number(object o, int fallback)
        {
            double v = Real(o, double.NaN);
            return double.IsNaN(v) || Math.Abs(v) > int.MaxValue ? fallback : (int)v;
        }
        public double Real(object o, double fallback)
        {
            var r = Resolve(o) as PdfRaw; double v;
            return r != null && r.Len < 40 && double.TryParse(r.ToString(), System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out v) ? v : fallback;
        }

        object Load(int num)
        {
            object o; Entry e;
            if (cache.TryGetValue(num, out o)) return o;
            if (!xref.TryGetValue(num, out e) || e.Kind == 0 || !loading.Add(num)) return null;
            deep++;
            try
            {
                if (deep > 100) throw new PdfHeavyException(); // rantai rujukan sepanjang ini menghabiskan stack
                if (e.Kind == 1)
                {
                    int got;
                    o = ReadObject(e.Off, out got);
                    if (got != num) throw new PdfBrokenException("offset");
                    cache[num] = o;
                }
                else
                {
                    var s = Load(e.Off) as PdfStream;
                    if (s == null) throw new PdfBrokenException("objstm");
                    foreach (var m in Members(s))
                    {
                        Entry me;
                        if (!cache.ContainsKey(m.Key) && xref.TryGetValue(m.Key, out me) && me.Kind == 2 && me.Off == e.Off) cache[m.Key] = m.Value;
                    }
                    if (!cache.TryGetValue(num, out o)) cache[num] = o = null;
                }
                return o;
            }
            finally { deep--; loading.Remove(num); }
        }

        Dictionary<int, object> Members(PdfStream s)
        {
            byte[] data = DecodeTable(s);
            if (data == null) throw new PdfBrokenException("objstm");
            int n = Number(Get(s.Dict, "N"), 0), first = Number(Get(s.Dict, "First"), 0);
            var head = new PdfLexer(data, 0, data.Length);
            var r = new Dictionary<int, object>();
            for (int i = 0; i < n; i++)
            {
                long num = head.Int(), off = head.Int();
                if (num < 0 || off < 0 || num > int.MaxValue || first + off > data.Length) break;
                var lx = new PdfLexer(data, (int)(first + off), data.Length);
                try { r[(int)num] = lx.Parse(); }
                finally { Spend(lx.Pos - first - off); }
            }
            return r;
        }

        object ReadObject(int pos, out int num)
        {
            if (pos < 0 || pos >= b.Length) throw new PdfBrokenException("offset");
            var lx = new PdfLexer(b, pos, b.Length);
            long n = lx.Int();
            if (n < 0 || n > int.MaxValue || lx.Int() < 0 || !lx.Take("obj")) throw new PdfBrokenException("obj");
            num = (int)n;
            lx.Skip();
            if (lx.At("endobj")) return null;
            object o;
            try { o = lx.Parse(); }
            finally { Spend(lx.Pos - pos); }
            var d = o as PdfDict;
            if (d == null) return o;
            if (!lx.Take("stream")) return d;
            int off = lx.Pos;
            while (off < b.Length && b[off] == ' ') off++;
            if (off < b.Length && b[off] == 13) off++;
            if (off < b.Length && b[off] == 10) off++;
            int len = d.ContainsKey("Length") ? Number(d["Length"], -1) : -1;
            if (len >= 0 && len <= b.Length - off)
            {
                var tail = new PdfLexer(b, off + len, b.Length);
                while (tail.Pos < b.Length && PdfLexer.IsSpace(b[tail.Pos])) tail.Pos++;
                if (tail.At("endstream")) return new PdfStream(d, b, off, len);
            }
            int stop = FindToEnd("endstream", off);
            if (stop < 0) stop = FindToEnd("endobj", off);
            if (stop < 0) stop = b.Length;
            if (stop > off && b[stop - 1] == 10) stop--;
            if (stop > off && b[stop - 1] == 13) stop--;
            return new PdfStream(d, b, off, stop - off);
        }

        // ---- halaman ----
        void ReadPages()
        {
            var root = Get(Trailer, "Root") as PdfDict;
            if (root == null) throw new PdfBrokenException("root");
            var stack = new Stack<object>();
            var seen = new HashSet<object>();
            stack.Push(Get(root, "Pages"));
            while (stack.Count > 0)
            {
                var d = stack.Pop() as PdfDict;
                if (d == null || !seen.Add(d)) continue;
                var box = Get(d, "MediaBox") as List<object>;
                if (box != null && box.Count == 4)
                {
                    double unit = d.ContainsKey("UserUnit") ? Real(d["UserUnit"], 1) : 1;
                    LongestSide = Math.Max(LongestSide, unit * Math.Max(Math.Abs(Real(box[2], 0) - Real(box[0], 0)), Math.Abs(Real(box[3], 0) - Real(box[1], 0))));
                }
                var kids = Get(d, "Kids") as List<object>;
                if (kids == null) Pages++;
                else foreach (object k in kids) stack.Push(Resolve(k));
            }
            if (LongestSide <= 0) LongestSide = 842;
        }

        // ---- filter ----
        public List<object> Listed(object o)
        {
            o = Resolve(o);
            if (o == null) return new List<object>();
            var l = o as List<object>;
            return l == null ? new List<object> { o } : l.ConvertAll(Resolve);
        }
        /// Buka semua filter. null kalau ada filter yang tidak dikenal.
        public byte[] Decode(PdfStream s)
        {
            bool jpeg;
            byte[] d = Decode(s, out jpeg);
            return jpeg ? null : d;
        }
        /// most: isi yang dibutuhkan pemanggil. Sisanya tidak ikut dibuka, 0 berarti semua.
        public byte[] Decode(PdfStream s, out bool jpeg, long most = 0)
        {
            jpeg = false;
            var data = new byte[s.Len];
            Buffer.BlockCopy(s.Buf, s.Off, data, 0, s.Len);
            object f, p;
            s.Dict.TryGetValue("Filter", out f); s.Dict.TryGetValue("DecodeParms", out p);
            List<object> filters = Listed(f), parms = Listed(p);
            for (int i = 0; i < filters.Count; i++)
            {
                var name = filters[i] as PdfName;
                var parm = i < parms.Count ? parms[i] as PdfDict : null;
                string key = name == null ? "" : name.Key;
                if (key == "FlateDecode" || key == "Fl") { data = Unpredict(Zlib.Inflate(data, i == filters.Count - 1 ? most : 0), parm); if (data == null) return null; }
                else if (key == "ASCII85Decode" || key == "A85") data = Ascii85(data);
                else if (key == "ASCIIHexDecode" || key == "AHx") data = AsciiHex(data);
                else if ((key == "DCTDecode" || key == "DCT") && i == filters.Count - 1 && parm == null) jpeg = true;
                else return null;
            }
            return data;
        }
        byte[] Unpredict(byte[] d, PdfDict p)
        {
            int kind = p == null ? 1 : Number(Get(p, "Predictor"), 1);
            if (kind < 2) return d;
            if (kind < 10) return null;
            int colors = Number(Get(p, "Colors"), 1), bits = Number(Get(p, "BitsPerComponent"), 8), columns = Number(Get(p, "Columns"), 1);
            if (colors < 1 || bits < 1 || columns < 1) return null;
            int bpp = Math.Max(1, colors * bits / 8), row = checked((int)(((long)columns * colors * bits + 7) / 8));
            int rows = d.Length / (row + 1);
            for (int y = 0; y < rows; y++) // di tempat: hasil selalu lebih pendek dari sumbernya
            {
                int src = y * (row + 1), type = d[src++], dst = y * row;
                for (int x = 0; x < row; x++)
                {
                    int a = x >= bpp ? d[dst + x - bpp] : 0, up = y > 0 ? d[dst + x - row] : 0, add = 0;
                    if (type == 1) add = a;
                    else if (type == 2) add = up;
                    else if (type == 3) add = (a + up) >> 1;
                    else if (type == 4)
                    {
                        int c = x >= bpp && y > 0 ? d[dst + x - row - bpp] : 0;
                        int pa = Math.Abs(up - c), pb = Math.Abs(a - c), pc = Math.Abs(a + up - 2 * c);
                        add = pa <= pb && pa <= pc ? a : pb <= pc ? up : c;
                    }
                    d[dst + x] = (byte)(d[src + x] + add);
                }
            }
            Array.Resize(ref d, rows * row);
            return d;
        }
        static byte[] AsciiHex(byte[] d)
        {
            var o = new MemoryStream(d.Length / 2); int hi = -1;
            foreach (byte c in d)
            {
                if (c == '>') break;
                int v = PdfLexer.Hex(c);
                if (v < 0) continue;
                if (hi < 0) hi = v; else { o.WriteByte((byte)(hi * 16 + v)); hi = -1; }
            }
            if (hi >= 0) o.WriteByte((byte)(hi * 16));
            return o.ToArray();
        }
        static byte[] Ascii85(byte[] d)
        {
            var o = new MemoryStream(d.Length * 4 / 5 + 4); uint v = 0; int n = 0;
            foreach (byte c in d)
            {
                if (c == '~') break;
                if (c == 'z' && n == 0) { o.Write(new byte[4], 0, 4); continue; }
                if (c < '!' || c > 'u') continue;
                v = unchecked(v * 85 + (uint)(c - '!'));
                if (++n == 5) { for (int k = 24; k >= 0; k -= 8) o.WriteByte((byte)(v >> k)); v = 0; n = 0; }
            }
            if (n > 1)
            {
                for (int k = n; k < 5; k++) v = unchecked(v * 85 + 84);
                for (int k = 0; k < n - 1; k++) o.WriteByte((byte)(v >> (24 - 8 * k)));
            }
            return o.ToArray();
        }
    }

    static class Zlib
    {
        public static byte[] Inflate(byte[] d, long most = 0)
        {
            var o = new MemoryStream();
            if (d.Length < 3) return new byte[0];
            using (var z = new DeflateStream(new MemoryStream(d, 2, d.Length - 2), CompressionMode.Decompress))
            {
                var buf = new byte[65536]; int n;
                try { while ((n = z.Read(buf, 0, buf.Length)) > 0) { o.Write(buf, 0, n); if (most > 0 && o.Length >= most) break; if (o.Length > 1 << 29) throw new OutOfMemoryException(); } }
                catch (InvalidDataException) { } // ekor rusak: pakai yang sudah terbaca
                catch (IOException) { }
            }
            return o.ToArray();
        }
        public static byte[] Deflate(byte[] d, int off, int len)
        {
            var o = new MemoryStream(len / 2 + 16);
            o.WriteByte(0x78); o.WriteByte(0xDA);
            using (var z = new DeflateStream(o, CompressionLevel.Optimal, true)) z.Write(d, off, len);
            uint a = 1, c = 0;
            for (int i = 0; i < len; i++) { a += d[off + i]; if (a >= 65521) a -= 65521; c += a; if (c >= 65521) c -= 65521; }
            o.WriteByte((byte)(c >> 8)); o.WriteByte((byte)c); o.WriteByte((byte)(a >> 8)); o.WriteByte((byte)a);
            return o.ToArray();
        }
    }
}
