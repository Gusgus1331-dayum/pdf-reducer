using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Windows.Forms;

namespace PdfReducer
{
    static class Theme
    {
        public static readonly Color Ink = Color.FromArgb(24, 33, 30), Soft = Color.FromArgb(95, 107, 103), Line = Color.FromArgb(214, 221, 218),
            Green = Color.FromArgb(11, 107, 87), GreenDark = Color.FromArgb(8, 84, 68), Pale = Color.FromArgb(234, 244, 240), Bad = Color.FromArgb(172, 42, 30);
        public static float Scale = 1;
        public static int Px(int v) { return (int)Math.Round(v * Scale); }
        public static Font Font(float size, bool bold = false) { return new Font(bold ? "Segoe UI Semibold" : "Segoe UI", size); }

        public static GraphicsPath Round(Rectangle r, int radius)
        {
            int d = radius * 2; var p = new GraphicsPath();
            p.AddArc(r.X, r.Y, d, d, 180, 90); p.AddArc(r.Right - d, r.Y, d, d, 270, 90);
            p.AddArc(r.Right - d, r.Bottom - d, d, d, 0, 90); p.AddArc(r.X, r.Bottom - d, d, d, 90, 90);
            p.CloseFigure();
            return p;
        }
        public static void Box(Graphics g, Rectangle r, Color fill, Color line, float width = 1, bool dash = false)
        {
            g.SmoothingMode = SmoothingMode.AntiAlias;
            int w = (int)Math.Ceiling(width);
            r = new Rectangle(r.X + w / 2, r.Y + w / 2, r.Width - w - 1 + w % 2, r.Height - w - 1 + w % 2);
            using (var p = Round(r, Px(6)))
            using (var b = new SolidBrush(fill))
            using (var pen = new Pen(line, width))
            {
                if (dash) pen.DashPattern = new float[] { 5, 4 };
                g.FillPath(b, p); g.DrawPath(pen, p);
            }
        }
        public static void Text(Graphics g, string s, Font f, Rectangle r, Color c, TextFormatFlags flags = TextFormatFlags.Left)
        {
            TextRenderer.DrawText(g, s, f, r, c, flags | TextFormatFlags.NoPadding | TextFormatFlags.NoPrefix);
        }
    }

    sealed class FlatBtn : Button
    {
        public bool Primary, Link; bool hover;
        public FlatBtn() { SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer, true); Cursor = Cursors.Hand; }
        protected override void OnMouseEnter(EventArgs e) { hover = true; Invalidate(); base.OnMouseEnter(e); }
        protected override void OnMouseLeave(EventArgs e) { hover = false; Invalidate(); base.OnMouseLeave(e); }
        protected override void OnTextChanged(EventArgs e) { Invalidate(); base.OnTextChanged(e); }
        protected override void OnPaint(PaintEventArgs e)
        {
            e.Graphics.Clear(Color.White);
            if (Link) // tombol yang tampil seperti link, rata kanan
            {
                TextFormatFlags right = TextFormatFlags.Right | TextFormatFlags.VerticalCenter;
                if (hover || Focused && ShowFocusCues) using (var f = new Font(Font, FontStyle.Underline)) Theme.Text(e.Graphics, Text, f, ClientRectangle, Theme.GreenDark, right);
                else Theme.Text(e.Graphics, Text, Font, ClientRectangle, Enabled ? Theme.Green : Theme.Soft, right);
                return;
            }
            Color fill = Primary ? (!Enabled ? Theme.Line : hover ? Theme.GreenDark : Theme.Green) : hover && Enabled ? Theme.Pale : Color.White;
            Theme.Box(e.Graphics, ClientRectangle, fill, Primary ? fill : Theme.Line);
            if (Focused && ShowFocusCues) { var r = ClientRectangle; r.Inflate(-Theme.Px(4), -Theme.Px(4)); Theme.Box(e.Graphics, r, Color.Transparent, Primary ? Color.White : Theme.Green); }
            Theme.Text(e.Graphics, Text, Font, ClientRectangle, !Enabled ? Theme.Soft : Primary ? Color.White : Theme.Ink, TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis);
        }
    }

    /// Kotak pilihan tingkat. Tetap RadioButton, jadi panah keyboard dan pembaca layar jalan.
    sealed class LevelTile : RadioButton
    {
        public string Hint = "";
        readonly Font small = Theme.Font(8.25f);
        public LevelTile() { SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer, true); AutoSize = false; Cursor = Cursors.Hand; }
        protected override void OnCheckedChanged(EventArgs e) { Invalidate(); base.OnCheckedChanged(e); }
        protected override void OnPaint(PaintEventArgs e)
        {
            e.Graphics.Clear(Color.White);
            Theme.Box(e.Graphics, ClientRectangle, Checked ? Theme.Pale : Color.White, Checked ? Theme.Green : Theme.Line, Checked ? Theme.Px(2) : 1);
            if (Focused && ShowFocusCues) { var r = ClientRectangle; r.Inflate(-Theme.Px(4), -Theme.Px(4)); Theme.Box(e.Graphics, r, Color.Transparent, Theme.Green); }
            int x = Theme.Px(12), w = Width - 2 * x;
            Theme.Text(e.Graphics, Text, Font, new Rectangle(x, Theme.Px(10), w, Theme.Px(22)), Enabled ? Theme.Ink : Theme.Soft);
            Theme.Text(e.Graphics, Hint, small, new Rectangle(x, Theme.Px(32), w, Theme.Px(18)), Theme.Soft, TextFormatFlags.EndEllipsis);
        }
        protected override void Dispose(bool d) { if (d) small.Dispose(); base.Dispose(d); }
    }

    sealed class Item { public string Path, Name, Right = "", Detail = ""; public long Size; public bool Done, Failed; public string Output; }

    /// Tempat menaruh file sekaligus daftarnya.
    sealed class FileList : ListBox
    {
        readonly Font small = Theme.Font(8.25f), bold = Theme.Font(9.75f, true), big = Theme.Font(12f, true);
        bool over;
        public bool Over { set { if (over != value) { over = value; Invalidate(); } } }
        public FileList()
        {
            SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true);
            DrawMode = DrawMode.OwnerDrawFixed; BorderStyle = BorderStyle.None; IntegralHeight = false; BackColor = Color.White;
        }
        protected override void OnSelectedIndexChanged(EventArgs e) { Invalidate(); base.OnSelectedIndexChanged(e); }
        protected override void WndProc(ref Message m)
        {
            base.WndProc(ref m);
            if (m.Msg == 0x115 || m.Msg == 0x20A) Invalidate(); // gulir
        }
        protected override void OnPaint(PaintEventArgs e)
        {
            Graphics g = e.Graphics;
            g.Clear(Color.White);
            if (Items.Count == 0)
            {
                Theme.Box(g, ClientRectangle, over ? Theme.Pale : Color.White, over ? Theme.Green : Theme.Soft, over ? Theme.Px(2) : 1, true);
                int mid = Height / 2;
                Theme.Text(g, "Taruh PDF atau foto di sini", big, new Rectangle(0, mid - Theme.Px(26), Width, Theme.Px(26)), Theme.Ink, TextFormatFlags.HorizontalCenter);
                Theme.Text(g, "atau klik untuk memilih file", Font, new Rectangle(0, mid + Theme.Px(4), Width, Theme.Px(22)), Theme.Soft, TextFormatFlags.HorizontalCenter);
                return;
            }
            for (int i = TopIndex; i < Items.Count; i++)
            {
                Rectangle r = GetItemRectangle(i);
                if (r.Top > Height) break;
                var it = (Item)Items[i];
                if (SelectedIndex == i && Focused) using (var b = new SolidBrush(Theme.Pale)) g.FillRectangle(b, r);
                int pad = Theme.Px(8), rw = Theme.Px(84);
                Theme.Text(g, it.Name, bold, new Rectangle(r.X + pad, r.Y + Theme.Px(6), r.Width - rw - 2 * pad, Theme.Px(20)), Theme.Ink, TextFormatFlags.EndEllipsis);
                Theme.Text(g, it.Detail, small, new Rectangle(r.X + pad, r.Y + Theme.Px(26), r.Width - 2 * pad, Theme.Px(18)), it.Failed ? Theme.Bad : Theme.Soft, TextFormatFlags.EndEllipsis);
                Theme.Text(g, it.Right, bold, new Rectangle(r.Right - rw - pad, r.Y + Theme.Px(6), rw, Theme.Px(20)), Theme.Green, TextFormatFlags.Right);
                using (var pen = new Pen(Theme.Line)) g.DrawLine(pen, r.X, r.Bottom - 1, r.Right, r.Bottom - 1);
            }
            if (over) Theme.Box(g, ClientRectangle, Color.FromArgb(60, Theme.Pale), Theme.Green, Theme.Px(2));
        }
        protected override void Dispose(bool d) { if (d) { small.Dispose(); bold.Dispose(); big.Dispose(); } base.Dispose(d); }
    }

    /// Jendela pilih folder yang modern (WinForms bawaan masih memakai yang lama).
    static class FolderPicker
    {
        public static string Pick(IWin32Window owner, string start)
        {
            try
            {
                var d = (IFileDialog)new FileOpenDialog();
                d.SetOptions(0x20 | 0x40 | 0x800); // pilih folder, hanya folder asli, harus ada
                d.SetTitle("Pilih folder untuk menyimpan hasil");
                d.SetOkButtonLabel("Pilih folder ini");
                if (System.IO.Directory.Exists(start))
                {
                    object item; Guid id = typeof(IShellItem).GUID;
                    if (SHCreateItemFromParsingName(start, IntPtr.Zero, ref id, out item) == 0) d.SetFolder((IShellItem)item);
                }
                if (d.Show(owner.Handle) != 0) return null;
                IShellItem r; string path;
                d.GetResult(out r); r.GetDisplayName(0x80058000, out path);
                return path;
            }
            catch (System.Runtime.InteropServices.COMException) { }
            catch (InvalidCastException) { }
            using (var f = new FolderBrowserDialog { SelectedPath = start }) return f.ShowDialog(owner) == DialogResult.OK ? f.SelectedPath : null;
        }

        [System.Runtime.InteropServices.DllImport("shell32.dll", CharSet = System.Runtime.InteropServices.CharSet.Unicode)]
        static extern int SHCreateItemFromParsingName(string path, IntPtr ctx, ref Guid id, [System.Runtime.InteropServices.MarshalAs(System.Runtime.InteropServices.UnmanagedType.Interface)] out object item);

        [System.Runtime.InteropServices.ComImport, System.Runtime.InteropServices.Guid("DC1C5A9C-E88A-4dde-A5A1-60F82A20AEF7")]
        class FileOpenDialog { }

        [System.Runtime.InteropServices.ComImport, System.Runtime.InteropServices.Guid("43826D1E-E718-42EE-BC55-A1E261C37BFE"), System.Runtime.InteropServices.InterfaceType(System.Runtime.InteropServices.ComInterfaceType.InterfaceIsIUnknown)]
        interface IShellItem
        {
            void BindToHandler(); void GetParent();
            void GetDisplayName(uint kind, [System.Runtime.InteropServices.MarshalAs(System.Runtime.InteropServices.UnmanagedType.LPWStr)] out string name);
        }

        [System.Runtime.InteropServices.ComImport, System.Runtime.InteropServices.Guid("42f85136-db7e-439c-85f1-e4075d135fc8"), System.Runtime.InteropServices.InterfaceType(System.Runtime.InteropServices.ComInterfaceType.InterfaceIsIUnknown)]
        interface IFileDialog
        {
            [System.Runtime.InteropServices.PreserveSig] int Show(IntPtr owner);
            void SetFileTypes(); void SetFileTypeIndex(); void GetFileTypeIndex(); void Advise(); void Unadvise();
            void SetOptions(uint o);
            void GetOptions(); void SetDefaultFolder();
            void SetFolder(IShellItem item);
            void GetFolder(); void GetCurrentSelection(); void SetFileName(); void GetFileName();
            void SetTitle([System.Runtime.InteropServices.MarshalAs(System.Runtime.InteropServices.UnmanagedType.LPWStr)] string s);
            void SetOkButtonLabel([System.Runtime.InteropServices.MarshalAs(System.Runtime.InteropServices.UnmanagedType.LPWStr)] string s);
            void SetFileNameLabel();
            void GetResult(out IShellItem item);
        }
    }
}
