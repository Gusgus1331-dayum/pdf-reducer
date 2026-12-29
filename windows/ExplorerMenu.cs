// Menu klik kanan di File Explorer, dan penyatuan beberapa file ke satu jendela.
using System;
using System.Diagnostics;
using System.IO;
using System.IO.Pipes;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading;
using System.Windows.Forms;
using Microsoft.Win32;

namespace PdfReducer
{
    static class ExplorerMenu
    {
        public const string Argument = "--kecilkan";
        static readonly string[] Types = { ".pdf", ".jpg", ".jpeg", ".png", ".bmp" };
        static string Command { get { return "\"" + Application.ExecutablePath + "\" " + Argument + " \"%1\""; } }
        // Khusus pengguna ini, jadi tidak perlu izin administrator.
        static string KeyOf(string type) { return @"Software\Classes\SystemFileAssociations\" + type + @"\shell\PDFReducer"; }

        public static bool Installed
        {
            get { using (var k = Registry.CurrentUser.OpenSubKey(KeyOf(".pdf"))) return k != null; }
        }
        static string Label(string type, string setting) { return (type == ".pdf" ? "Kecilkan PDF" : "Kecilkan gambar") + " (" + setting + ")"; }

        /// setting ditulis di menu, misalnya "Sedang" atau "Target 200 KB".
        public static void Set(bool on, string setting)
        {
            foreach (string t in Types)
            {
                if (!on) { Registry.CurrentUser.DeleteSubKeyTree(KeyOf(t), false); continue; }
                using (var k = Registry.CurrentUser.CreateSubKey(KeyOf(t)))
                {
                    k.SetValue("MUIVerb", Label(t, setting));
                    k.SetValue("Icon", "\"" + Application.ExecutablePath + "\"");
                    using (var c = k.CreateSubKey("command")) c.SetValue("", Command);
                }
            }
        }
        /// Samakan menu dengan pengaturan terbaru dan letak aplikasi sekarang.
        public static void Refresh(string setting)
        {
            using (var k = Registry.CurrentUser.OpenSubKey(KeyOf(".pdf")))
            using (var c = k == null ? null : k.OpenSubKey("command"))
                if (c == null || (string)c.GetValue("") == Command && (string)k.GetValue("MUIVerb") == Label(".pdf", setting)) return;
            Set(true, setting);
        }
    }

    /// Windows membuka satu proses per file yang dipilih. Semuanya dikirim ke jendela pertama.
    sealed class Gate : IDisposable
    {
        static readonly string Name = "PDFReducer-" + Process.GetCurrentProcess().SessionId;
        readonly Mutex mutex; public readonly bool Owner;
        public Gate()
        {
            mutex = new Mutex(false, @"Local\" + Name, out Owner);
            if (!Owner) mutex.Dispose();
        }
        public void Dispose() { if (Owner) mutex.Dispose(); }

        public static bool Send(string path)
        {
            try
            {
                using (var p = new NamedPipeClientStream(".", Name, PipeDirection.InOut))
                {
                    p.Connect(8000);
                    AllowSetForegroundWindow(-1);
                    byte[] b = Encoding.UTF8.GetBytes(path);
                    p.Write(BitConverter.GetBytes(b.Length), 0, 4); p.Write(b, 0, b.Length); p.Flush();
                    return p.ReadByte() == 1;
                }
            }
            catch (IOException) { return false; }
            catch (TimeoutException) { return false; }
            catch (UnauthorizedAccessException) { return false; }
        }
        /// accept mengembalikan false kalau jendela ini sedang menutup; pengirim lalu membuka jendela sendiri.
        public void Listen(Func<string, bool> accept)
        {
            if (!Owner) return;
            new Thread(() =>
            {
                while (true)
                {
                    try
                    {
                        using (var p = new NamedPipeServerStream(Name, PipeDirection.InOut, 1))
                        {
                            p.WaitForConnection();
                            var r = new BinaryReader(p);
                            int n = r.ReadInt32();
                            if (n < 1 || n > 100000) continue;
                            string path = Encoding.UTF8.GetString(r.ReadBytes(n));
                            p.WriteByte((byte)(accept(path) ? 1 : 0));
                            p.WaitForPipeDrain();
                        }
                    }
                    catch (IOException) { Thread.Sleep(50); }
                    catch (UnauthorizedAccessException) { return; }
                }
            }) { IsBackground = true }.Start();
        }
        [DllImport("user32.dll")] static extern bool AllowSetForegroundWindow(int pid);
    }
}
