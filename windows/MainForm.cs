using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Globalization;
using System.IO;
using System.Threading;
using System.Windows.Forms;

namespace PdfReducer
{
    static class Program
    {
        [STAThread]
        static void Main(string[] args)
        {
            Application.EnableVisualStyles();
            Application.SetCompatibleTextRenderingDefault(false);
            bool quick = args.Length == 2 && args[0] == ExplorerMenu.Argument;
            using (var gate = new Gate())
            {
                if (quick && !gate.Owner && Gate.Send(args[1])) return;
                Application.Run(new MainForm(args, gate, quick));
            }
        }
    }

    /// Timer bawaan WinForms tidak berbunyi selama jendelanya belum pernah tampil, jadi dipakai yang ini.
    sealed class Delay : IDisposable
    {
        readonly System.Threading.Timer timer; readonly int wait; int turn;
        public Delay(Control owner, int wait, Action action)
        {
            this.wait = wait;
            timer = new System.Threading.Timer(_ =>
            {
                int mine = turn;
                try { owner.BeginInvoke((Action)(() => { if (mine == turn) action(); })); }
                catch (InvalidOperationException) { }
            });
        }
        /// Mulai menunggu dari awal lagi.
        public void Start() { turn++; timer.Change(wait, Timeout.Infinite); }
        public void Stop() { turn++; timer.Change(Timeout.Infinite, Timeout.Infinite); }
        public void Dispose() { timer.Dispose(); }
    }

    sealed class MainForm : Form
    {
        const string Updated = "--diperbarui";
        static readonly CultureInfo Id = CultureInfo.GetCultureInfo("id-ID");
        static readonly string SettingsFile = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "PDF Reducer", "settings.txt");

        readonly FileList list = new FileList();
        readonly LevelTile[] tiles = new LevelTile[4];
        readonly ComboBox limit = new ComboBox();
        readonly CheckBox menu = new CheckBox();
        readonly Delay auto, leave;
        bool autoWaiting, autoRun;
        // Dari klik kanan: tanpa jendela, hasilnya diberitahukan lewat notifikasi.
        readonly bool quiet;
        readonly NotifyIcon tray = new NotifyIcon();
        readonly RadioButton same = new RadioButton(), other = new RadioButton();
        readonly FlatBtn go = new FlatBtn { Primary = true }, pick = new FlatBtn(), update = new FlatBtn { Link = true };
        readonly LinkLabel add, clear, help;
        readonly Label status = new Label(), limitLabel = new Label { Text = "Maksimal per file" };
        readonly Panel guide = new Panel();
        string folder = "", lastFolder;
        volatile bool cancel;
        bool working, closing, checking, asked, upgrading;
        NewVersion newer;

        public MainForm(string[] args, Gate gate, bool quick)
        {
            this.quiet = quick;
            using (Graphics g = CreateGraphics()) Theme.Scale = g.DpiX / 96f;
            Text = "PDF Reducer";
            Font = Theme.Font(9.75f);
            BackColor = Color.White; ForeColor = Theme.Ink;
            AutoScaleMode = AutoScaleMode.None;
            FormBorderStyle = FormBorderStyle.FixedSingle; MaximizeBox = false;
            StartPosition = FormStartPosition.CenterScreen;
            ClientSize = new Size(Theme.Px(440), Theme.Px(644));
            try { Icon = Icon.ExtractAssociatedIcon(Application.ExecutablePath); } catch (Exception) { }

            Heading("Kecilkan PDF dan foto", 24, 18, 280, 14f);
            help = Link("Cara pakai", 316, 24, 100, true);
            help.LinkClicked += (s, e) => ShowGuide(true);

            Place(list, 24, 62, 392, 192);
            list.ItemHeight = Theme.Px(50); list.AllowDrop = true; list.Cursor = Cursors.Hand;
            list.AccessibleName = "Daftar file";
            list.MouseClick += (s, e) => { if (list.Items.Count == 0) Browse(); };
            list.KeyDown += (s, e) =>
            {
                if (list.Items.Count == 0 && (e.KeyCode == Keys.Enter || e.KeyCode == Keys.Space)) Browse();
                else if (e.KeyCode == Keys.Delete && !working && list.SelectedIndex >= 0) { list.Items.RemoveAt(list.SelectedIndex); Sync(); }
            };
            AllowDrop = true;
            foreach (Control c in new Control[] { this, list })
            {
                c.DragEnter += (s, e) => { bool ok = !working && e.Data.GetDataPresent(DataFormats.FileDrop); e.Effect = ok ? DragDropEffects.Copy : DragDropEffects.None; list.Over = ok; };
                c.DragLeave += (s, e) => list.Over = false;
                c.DragDrop += (s, e) => { list.Over = false; AddFiles((string[])e.Data.GetData(DataFormats.FileDrop)); };
            }
            add = Link("Tambah file", 24, 260, 120, false); add.LinkClicked += (s, e) => Browse();
            clear = Link("Kosongkan daftar", 266, 260, 150, true); clear.LinkClicked += (s, e) => { list.Items.Clear(); Sync(); };

            Heading("Seberapa kecil?", 24, 294, 140, 9.75f);
            var levels = new Panel(); Place(levels, 24, 318, 392, 60);
            string[] names = { "Ringan", "Sedang", "Maksimal", "Target" }, hints = { "Siap cetak", "Email, WA", "Terkecil", "Batas KB" };
            for (int i = 0; i < 4; i++)
            {
                var t = tiles[i] = new LevelTile { Text = names[i], Hint = hints[i], AccessibleDescription = hints[i], Font = Theme.Font(9.75f, true) };
                t.SetBounds(Theme.Px(i * 100), 0, Theme.Px(92), Theme.Px(60));
                levels.Controls.Add(t);
            }

            // Hanya terlihat kalau Target dipilih.
            limit.Items.AddRange(new object[] { "200 KB", "300 KB", "500 KB", "800 KB", "1 MB", "2 MB" });
            limit.AccessibleName = "Ukuran maksimal per file"; limit.Text = "200 KB";
            Place(limitLabel, 170, 294, 138, 22); limitLabel.TextAlign = ContentAlignment.TopRight; limitLabel.ForeColor = Theme.Soft;
            Place(limit, 314, 290, 102, 26);

            Heading("Simpan hasil di", 24, 396, 300, 9.75f);
            var places = new Panel(); Place(places, 24, 418, 392, 64);
            same.Text = "Folder yang sama dengan file asli"; same.SetBounds(0, 0, Theme.Px(392), Theme.Px(28));
            other.SetBounds(0, Theme.Px(32), Theme.Px(276), Theme.Px(28)); other.AutoEllipsis = true;
            pick.Text = "Pilih folder"; pick.SetBounds(Theme.Px(284), Theme.Px(30), Theme.Px(108), Theme.Px(32));
            places.Controls.AddRange(new Control[] { same, other, pick });
            pick.Click += (s, e) => PickFolder();

            Place(go, 24, 500, 392, 46); go.Font = Theme.Font(11f, true);
            go.Click += (s, e) => Go();
            Place(status, 24, 552, 392, 22); status.ForeColor = Theme.Soft; status.AutoEllipsis = true;
            var v = new Label { Text = "Versi " + Updater.Current.ToString(3), ForeColor = Theme.Soft, Font = Theme.Font(8.25f) }; Place(v, 24, 614, 150, 20);
            update.Text = "Cek versi baru"; Place(update, 256, 608, 160, 28); update.Font = Theme.Font(8.25f);
            update.Click += (s, e) => { if (newer != null) Upgrade(); else CheckUpdate(true); };

            menu.Text = "Tampilkan di menu klik kanan Windows"; menu.ForeColor = Theme.Soft; Place(menu, 24, 580, 392, 26);
            try { menu.Checked = ExplorerMenu.Installed; }
            catch (Exception e) when (e is UnauthorizedAccessException || e is System.Security.SecurityException) { menu.Enabled = false; }
            menu.CheckedChanged += (s, e) =>
            {
                try { ExplorerMenu.Set(menu.Checked, SettingName()); status.Text = menu.Checked ? "Siap. Klik kanan PDF atau gambar, pilih Kecilkan." : "Menu klik kanan dihapus."; }
                catch (Exception x) when (x is UnauthorizedAccessException || x is System.Security.SecurityException) { status.Text = "Windows tidak mengizinkan perubahan menu klik kanan."; }
            };

            BuildGuide();
            LoadSettings();
            RefreshMenu();
            limit.TextChanged += (s, e) => Changed();
            // Dipasang setelah pengaturan dimuat supaya tidak langsung terpicu.
            foreach (var t in tiles) t.CheckedChanged += (s, e) => { if (((RadioButton)s).Checked) Changed(); };
            other.CheckedChanged += (s, e) => { if (other.Checked && folder == "" && !PickFolder()) same.Checked = true; Changed(); };
            auto = new Delay(this, 500, () =>
            {
                if (working || upgrading) { autoWaiting = true; return; }
                autoRun = true;
                if (Todo().Count > 0) Go();
                if (!working) Notify(); // tidak ada yang bisa dikerjakan: sebutkan alasannya
            });
            leave = new Delay(this, 7000, () => { closing = true; Application.ExitThread(); });
            tray.Icon = Icon ?? SystemIcons.Application; tray.Text = "PDF Reducer";
            tray.BalloonTipClicked += (s, e) => { if (lastFolder != null) Open(lastFolder); };
            AddFiles(Array.FindAll(args, a => a != Updated && a != ExplorerMenu.Argument));
            Sync();
            Func<string, bool> accept = p =>
            {
                try
                {
                    return (bool)Invoke((Func<bool>)(() =>
                    {
                        if (closing || upgrading) return false;
                        leave.Stop(); AddFiles(new[] { p }); auto.Start();
                        return true;
                    }));
                }
                catch (InvalidOperationException) { return false; }
            };
            if (quiet)
            {
                if (!IsHandleCreated) CreateHandle();
                tray.Visible = true;
                gate.Listen(accept);
                auto.Start(); // beri waktu file lain yang dipilih bersamaan untuk ikut masuk
                CheckUpdate(false);
            }
            else Shown += (s, e) => gate.Listen(accept);
            if (Array.IndexOf(args, Updated) >= 0) status.Text = "Aplikasi sudah diperbarui ke versi " + Updater.Current.ToString(3) + ".";
            Shown += (s, e) => CheckUpdate(false);
        }

        protected override void SetVisibleCore(bool value) { base.SetVisibleCore(value && !quiet); }
        protected override void Dispose(bool disposing)
        {
            if (disposing) { tray.Dispose(); auto.Dispose(); leave.Dispose(); }
            base.Dispose(disposing);
        }
        void Notify()
        {
            autoRun = false;
            string first = null; int bad = 0;
            foreach (Item i in list.Items) if (i.Failed) { bad++; first = first ?? i.Name + ": " + i.Detail; }
            string text = status.Text;
            if (list.Items.Count == 1) { var i = (Item)list.Items[0]; text = i.Name + ": " + i.Detail; if (text.Length < 10 || !i.Done && !i.Failed) text = status.Text; }
            else if (first != null) text += "\n" + first;
            if (newer != null) text += "\nVersi " + newer.Number + " tersedia. Buka aplikasinya untuk update.";
            if (text.Length > 250) text = text.Substring(0, 247) + "...";
            tray.Visible = true;
            tray.ShowBalloonTip(5000, bad > 0 && !AnyOutput() ? "Gagal dikecilkan" : AnyOutput() ? "Selesai dikecilkan" : "PDF Reducer", text == "" ? "Tidak ada file yang dikecilkan." : text, bad > 0 ? ToolTipIcon.Warning : ToolTipIcon.None);
            if (quiet) leave.Start();
        }

        // ---- penyusun tampilan ----
        void Place(Control c, int x, int y, int w, int h, Control parent = null)
        {
            c.SetBounds(Theme.Px(x), Theme.Px(y), Theme.Px(w), Theme.Px(h));
            (parent ?? this).Controls.Add(c);
        }
        Label Heading(string text, int x, int y, int w, float size, Control parent = null)
        {
            var l = new Label { Text = text, Font = Theme.Font(size, true), ForeColor = Theme.Ink };
            l.Margin = l.Padding = Padding.Empty;
            Place(l, x - 3, y, w, size > 10 ? 32 : 22, parent);
            return l;
        }
        LinkLabel Link(string text, int x, int y, int w, bool right, Control parent = null)
        {
            var l = new LinkLabel { Text = text, LinkColor = Theme.Green, ActiveLinkColor = Theme.GreenDark, LinkBehavior = LinkBehavior.HoverUnderline, TextAlign = right ? ContentAlignment.TopRight : ContentAlignment.TopLeft };
            Place(l, right ? x + 3 : x - 3, y, w, 22, parent);
            return l;
        }

        void BuildGuide()
        {
            guide.BackColor = Color.White; guide.Visible = false; guide.AutoScroll = true;
            Heading("Cara pakai", 24, 18, 280, 14f, guide);
            string[,] steps = {
                { "1. Masukkan file", "Tarik PDF atau foto (JPG, PNG, BMP) ke kotak di jendela utama, atau klik kotaknya. Boleh beberapa sekaligus." },
                { "2. Pilih seberapa kecil", "Sedang cocok untuk kebanyakan file. Kalau ada batas ukuran, misalnya 200 KB, pilih Target dan isi batasnya." },
                { "3. Pilih tempat simpan", "Hasil bisa disimpan di folder file asli atau di folder pilihanmu. Pilihan ini diingat untuk berikutnya." },
                { "4. Klik Kecilkan file", "Hasilnya jadi file baru berakhiran \"-kecil\". File aslimu tidak diubah." },
            };
            int y = 66;
            for (int i = 0; i < 4; i++)
            {
                Heading(steps[i, 0], 24, y, 392, 10f, guide);
                Place(new Label { Text = steps[i, 1], ForeColor = Theme.Soft }, 21, y + 22, 395, 58, guide);
                y += 78;
            }
            Heading("Lebih cepat lewat klik kanan", 24, y, 392, 10f, guide);
            Place(new Label { ForeColor = Theme.Soft, Text = "Centang menu klik kanan di jendela utama. Lalu klik kanan file dan pilih Kecilkan. Hasilnya langsung jadi tanpa membuka jendela, dengan pilihan terakhirmu. Di Windows 11 ada di Tampilkan opsi lainnya." }, 21, y + 22, 395, 58, guide);
            y += 78;
            Heading("Perlu diketahui", 24, y, 392, 10f, guide);
            Place(new Label { ForeColor = Theme.Soft, Text = "PDF yang isinya hanya teks biasanya cuma mengecil sedikit. PDF berkata sandi harus dibuka kuncinya dulu. File kamu tidak dikirim ke mana pun. Internet hanya dipakai untuk mengecek versi baru di GitHub." }, 21, y + 22, 395, 78, guide);
            var back = new FlatBtn { Primary = true, Text = "Kembali", Font = Theme.Font(11f, true) };
            back.Click += (s, e) => ShowGuide(false);
            Place(back, 24, 580, 392, 46, guide);
            guide.SetBounds(0, 0, ClientSize.Width, ClientSize.Height);
            Controls.Add(guide);
        }
        void ShowGuide(bool on)
        {
            foreach (Control c in Controls) if (c != guide) c.Visible = !on;
            guide.Visible = on;
            if (!on) { Sync(); help.Focus(); }
        }
        protected override bool ProcessCmdKey(ref Message m, Keys k)
        {
            if (k == Keys.Escape && guide.Visible) { ShowGuide(false); return true; }
            if (k == (Keys.Control | Keys.O) && !working && !guide.Visible) { Browse(); return true; }
            return base.ProcessCmdKey(ref m, k);
        }

        // ---- file ----
        static string Human(long bytes)
        {
            double n = bytes >= 1000000 ? bytes / 1e6 : bytes / 1e3;
            return n.ToString(n < 10 ? "0.#" : "0", Id) + (bytes >= 1000000 ? " MB" : " KB");
        }
        void Browse()
        {
            using (var d = new OpenFileDialog { Multiselect = true, Filter = "PDF dan foto|*.pdf;*.jpg;*.jpeg;*.png;*.bmp", Title = "Pilih PDF atau foto" })
                if (d.ShowDialog(this) == DialogResult.OK) AddFiles(d.FileNames);
        }
        void AddFiles(string[] paths)
        {
            int skipped = 0;
            foreach (string p in paths)
            {
                bool have = false;
                foreach (Item i in list.Items) have |= string.Equals(i.Path, p, StringComparison.OrdinalIgnoreCase);
                if (have) continue;
                if (!(p.EndsWith(".pdf", StringComparison.OrdinalIgnoreCase) || Photo.Is(p)) || !File.Exists(p)) { skipped++; continue; }
                long size = new FileInfo(p).Length;
                list.Items.Add(new Item { Path = Path.GetFullPath(p), Name = Path.GetFileName(p), Size = size, Detail = Human(size) });
            }
            Sync();
            if (skipped > 0) status.Text = skipped + " file dilewati. Yang bisa: PDF, JPG, PNG, BMP.";
        }
        // Pilihan berubah: file yang sudah selesai boleh dikerjakan lagi.
        void Changed()
        {
            foreach (Item i in list.Items) { i.Done = i.Failed = false; i.Right = ""; i.Detail = Human(i.Size); i.Output = null; }
            SaveSettings();
            Sync();
        }
        // File yang gagal baru dicoba lagi kalau tidak ada hasil lain yang bisa dibuka.
        List<Item> Todo()
        {
            var fresh = new List<Item>(); var failed = new List<Item>();
            foreach (Item i in list.Items) if (i.Failed) failed.Add(i); else if (!i.Done) fresh.Add(i);
            return fresh.Count > 0 || AnyOutput() ? fresh : failed;
        }
        bool AnyOutput() { foreach (Item i in list.Items) if (i.Output != null) return true; return false; }

        void Sync()
        {
            int n = Todo().Count;
            bool any = list.Items.Count > 0;
            go.Text = working ? "Batalkan" : !any ? "Pilih file" : n > 0 || !AnyOutput() ? (n > 1 ? "Kecilkan " + n + " file" : "Kecilkan file") : "Buka folder hasil";
            go.Enabled = !upgrading && (working || !any || n > 0 || AnyOutput());
            add.Visible = clear.Visible = any && !working && !guide.Visible;
            foreach (var t in tiles) t.Enabled = !working;
            update.Enabled = !working && !upgrading;
            limit.Enabled = !working;
            limit.Visible = limitLabel.Visible = tiles[3].Checked && !guide.Visible;
            same.Enabled = other.Enabled = pick.Enabled = !working;
            other.Text = folder == "" ? "Folder lain" : folder;
            list.Cursor = any ? Cursors.Default : Cursors.Hand;
            if (!working && n > 0) status.Text = "";
            list.Invalidate();
        }

        // ---- tempat simpan dan pengaturan ----
        bool PickFolder()
        {
            string p = FolderPicker.Pick(this, folder != "" ? folder : Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments));
            if (string.IsNullOrEmpty(p)) return false;
            folder = p;
            if (other.Checked) Changed(); else other.Checked = true;
            return true;
        }
        void LoadSettings()
        {
            int level = 1; bool useFolder = false;
            try
            {
                string[] s = File.ReadAllLines(SettingsFile);
                if (s.Length >= 3) { int.TryParse(s[0], out level); useFolder = s[1] == "folder"; if (Directory.Exists(s[2])) folder = s[2]; }
                if (s.Length >= 4 && ParseLimit(s[3]) > 0) { limit.SelectedIndex = -1; limit.Text = s[3]; } // tanpa -1, isian sendiri kembali ke pilihan pertama
            }
            catch (IOException) { }
            catch (UnauthorizedAccessException) { }
            tiles[level >= 0 && level < 4 ? level : 1].Checked = true;
            other.Checked = useFolder && folder != ""; same.Checked = !other.Checked;
        }
        void SaveSettings()
        {
            try
            {
                Directory.CreateDirectory(Path.GetDirectoryName(SettingsFile));
                File.WriteAllLines(SettingsFile, new[] { ((int)Chosen()).ToString(), other.Checked ? "folder" : "same", folder, limit.Text });
            }
            catch (IOException) { }
            catch (UnauthorizedAccessException) { }
            RefreshMenu();
        }
        string SettingName() { return Chosen() == Level.Target ? ParseLimit(limit.Text) > 0 ? "Target " + limit.Text.Trim() : "Target" : Chosen().ToString(); }
        void RefreshMenu()
        {
            try { ExplorerMenu.Refresh(SettingName()); }
            catch (UnauthorizedAccessException) { }
            catch (System.Security.SecurityException) { }
        }
        Level Chosen() { return tiles[0].Checked ? Level.Ringan : tiles[2].Checked ? Level.Maksimal : tiles[3].Checked ? Level.Target : Level.Sedang; }
        /// "200 KB", "200", "1,5 MB". 1 KB dihitung 1000 byte supaya pasti lolos di portal mana pun. 0 kalau tidak valid.
        static long ParseLimit(string s)
        {
            var m = System.Text.RegularExpressions.Regex.Match(s.Trim(), @"^(\d{1,6}(?:[.,]\d{1,2})?)\s*(kb|mb|k|m)?$", System.Text.RegularExpressions.RegexOptions.IgnoreCase);
            if (!m.Success) return 0;
            double n = double.Parse(m.Groups[1].Value.Replace(',', '.'), CultureInfo.InvariantCulture) * (m.Groups[2].Value.ToLowerInvariant().StartsWith("m") ? 1e6 : 1e3);
            return n >= 10000 && n <= 1e9 ? (long)n : 0;
        }

        // ---- kerja ----
        void Go()
        {
            if (upgrading) return;
            if (working) { cancel = true; go.Enabled = false; status.Text = "Membatalkan"; return; }
            if (list.Items.Count == 0) { Browse(); return; }
            List<Item> todo = Todo();
            if (todo.Count == 0) { Open(lastFolder); return; }
            Level level = Chosen(); long max = level == Level.Target ? ParseLimit(limit.Text) : 0;
            if (level == Level.Target && max == 0) { status.Text = "Isi batasnya, misalnya 200 KB atau 1,5 MB. Paling kecil 10 KB."; limit.Focus(); return; }
            string target = other.Checked ? folder : null;
            working = true; cancel = false; Sync();
            new Thread(() => Work(todo, level, target, max)) { IsBackground = true }.Start();
        }
        void Work(List<Item> todo, Level level, string target, long max)
        {
            long before = 0, after = 0; int ok = 0, bad = 0, n = 0;
            foreach (Item it in todo)
            {
                if (cancel) break;
                string prefix = todo.Count > 1 ? "File " + ++n + " dari " + todo.Count + ", " : "";
                int last = -1;
                Ui(() => { it.Detail = "Sedang dikecilkan"; it.Failed = false; status.Text = prefix + "membaca file"; list.Invalidate(); });
                string detail, right = ""; bool failed = false; ReduceResult r = null;
                try
                {
                    r = Reducer.Run(it.Path, target ?? Path.GetDirectoryName(it.Path), level,
                        p => { int pc = (int)(p * 100); if (pc != last) { last = pc; Ui(() => status.Text = prefix + pc + "%"); } }, () => cancel, max);
                    if (r.Output == null) detail = Human(r.Before) + (level != Level.Target ? ", sudah sekecil mungkin di tingkat ini" : r.Missed ? ", tidak bisa dikecilkan lagi" : ", sudah di bawah batas");
                    else
                    {
                        detail = Human(r.Before) + " menjadi " + Human(r.After) + (r.Missed ? ", belum sampai " + Human(max) : "") + (r.Signed ? ". Tanda tangan digital tidak berlaku di hasil" : "");
                        right = "-" + Math.Round(100 - 100.0 * r.After / r.Before) + "%";
                        before += r.Before; after += r.After; ok++;
                    }
                }
                catch (OperationCanceledException) { Ui(() => { it.Detail = Human(it.Size); list.Invalidate(); }); break; }
                catch (PdfLockedException) { failed = true; detail = "Dikunci kata sandi. Buka kuncinya dulu"; }
                catch (UnauthorizedAccessException) { failed = true; detail = "Tidak boleh menyimpan di folder ini. Pilih folder lain"; }
                catch (OutOfMemoryException) { failed = true; detail = "Terlalu besar untuk memori komputer ini"; }
                catch (PdfHeavyException) { failed = true; detail = "Isinya terlalu rumit untuk diproses"; }
                catch (IOException e) { failed = true; detail = e is FileNotFoundException || e is DirectoryNotFoundException ? "File atau foldernya tidak ditemukan" : "Gagal dibaca atau disimpan. Cek sisa ruang disk"; }
                catch (PhotoUnsupportedException) { failed = true; detail = "Foto CMYK atau foto yang sangat besar belum didukung"; }
                catch (Exception) { failed = true; detail = "File ini rusak atau tidak bisa dibaca"; }
                if (failed) bad++;
                Ui(() =>
                {
                    it.Done = !failed; it.Failed = failed; it.Detail = detail; it.Right = right;
                    if (r != null && r.Output != null) { it.Output = r.Output; lastFolder = Path.GetDirectoryName(r.Output); }
                    list.Invalidate();
                });
            }
            // Kembalikan memori ke Windows setelah selesai.
            System.Runtime.GCSettings.LargeObjectHeapCompactionMode = System.Runtime.GCLargeObjectHeapCompactionMode.CompactOnce;
            GC.Collect(); GC.WaitForPendingFinalizers(); GC.Collect();
            Ui(() =>
            {
                working = false; Sync();
                status.Text = cancel ? "Dibatalkan." : ok > 0 ? "Selesai. Hemat " + Human(before - after) + "." : "Tidak ada file yang dikecilkan.";
                if (!cancel && bad > 0) status.Text += " " + bad + " file gagal, lihat daftarnya.";
                if (closing) Close();
                else if (autoWaiting && !cancel && Todo().Count > 0) Go();
                else if (autoRun) Notify();
                autoWaiting = false;
            });
        }
        // ---- versi baru ----
        void CheckUpdate(bool byUser)
        {
            // Klik saat pengecekan otomatis masih jalan tetap dijawab.
            if (byUser) { asked = true; status.Text = "Mengecek versi baru"; }
            if (checking) return;
            checking = true;
            new Thread(() =>
            {
                Updater.CleanUp();
                NewVersion v = null; bool failed = false;
                try { v = Updater.Find(); }
                catch (Exception) { failed = true; } // tanpa internet aplikasi tetap jalan seperti biasa
                Ui(() =>
                {
                    checking = false; newer = v;
                    if (v != null) { update.Text = "Update ke versi " + v.Number; update.Font = Theme.Font(9.75f, true); }
                    if (asked) status.Text = failed ? "Tidak bisa mengecek versi. Periksa internet." : v != null ? "Versi " + v.Number + " tersedia." : "Ini sudah versi terbaru.";
                    asked = false;
                });
            }) { IsBackground = true }.Start();
        }
        void Upgrade()
        {
            upgrading = true; Sync();
            status.Text = "Mengunduh versi " + newer.Number;
            new Thread(() =>
            {
                string error = null;
                try { Updater.Install(newer); }
                catch (UnauthorizedAccessException) { error = "Folder aplikasi terkunci. Pindahkan aplikasinya, misalnya ke Dokumen."; }
                catch (InvalidDataException) { error = "File versi baru di GitHub belum benar. Coba lagi nanti."; }
                catch (Exception) { error = "Update gagal. Periksa internet, lalu coba lagi."; }
                Ui(() =>
                {
                    if (error == null)
                        try { Process.Start(new ProcessStartInfo(Application.ExecutablePath, Updated) { UseShellExecute = false }).Dispose(); Close(); return; }
                        catch (System.ComponentModel.Win32Exception) { error = "Versi baru sudah terpasang. Tutup lalu buka lagi aplikasinya."; }
                    upgrading = false; Sync(); status.Text = error;
                });
            }) { IsBackground = true }.Start();
        }
        void Ui(Action a) { try { BeginInvoke(a); } catch (InvalidOperationException) { } }

        // Tunggu pekerjaan berhenti supaya tidak ada file sementara yang tertinggal.
        protected override void OnFormClosing(FormClosingEventArgs e)
        {
            if (working && e.CloseReason == CloseReason.UserClosing) { closing = cancel = true; e.Cancel = true; Hide(); }
            base.OnFormClosing(e);
        }
        void Open(string what)
        {
            try { Process.Start(new ProcessStartInfo(what) { UseShellExecute = true }).Dispose(); }
            catch (Exception) { status.Text = "Tidak bisa membuka " + what; }
        }
    }
}
