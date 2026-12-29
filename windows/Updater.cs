// Mengecek rilis terbaru di GitHub dan mengganti aplikasi ini dengan versi barunya.
using System;
using System.IO;
using System.Net;
using System.Reflection;
using System.Text.RegularExpressions;
using System.Threading;
using System.Windows.Forms;

namespace PdfReducer
{
    sealed class NewVersion { public Version Number; public string Tag; }

    static class Updater
    {
        public const string Home = "https://github.com/Gusgus1331-dayum/pdf-reducer";
        const string FileName = "PDF-Reducer.exe";
        const int MaxSize = 20000000;
        public static readonly Version Current = new Version(Application.ProductVersion);
        static string Self { get { return Application.ExecutablePath; } }

        /// null berarti belum ada versi baru yang siap diunduh.
        public static NewVersion Find()
        {
            string to;
            using (var r = Request(Home + "/releases/latest", "HEAD", false)) to = r.Headers["Location"] ?? "";
            Match m = Regex.Match(to, @"/releases/tag/(v?(\d+\.\d+\.\d+))$");
            if (!m.Success) return null;
            var found = new NewVersion { Tag = m.Groups[1].Value, Number = new Version(m.Groups[2].Value) };
            if (found.Number <= Current) return null;
            try { Request(FileUrl(found), "HEAD", true).Close(); }
            catch (WebException e) when (e.Response is HttpWebResponse && ((HttpWebResponse)e.Response).StatusCode == HttpStatusCode.NotFound) { return null; } // rilis belum berisi .exe
            return found;
        }
        static string FileUrl(NewVersion v) { return Home + "/releases/download/" + v.Tag + "/" + FileName; }

        static HttpWebResponse Request(string url, string method, bool follow)
        {
            var q = (HttpWebRequest)WebRequest.Create(url);
            q.Method = method; q.AllowAutoRedirect = follow; q.UserAgent = "PDF-Reducer"; q.Timeout = q.ReadWriteTimeout = 15000;
            var r = (HttpWebResponse)q.GetResponse();
            string host = r.ResponseUri.Host;
            if (r.ResponseUri.Scheme != "https" || !(host == "github.com" || host.EndsWith(".githubusercontent.com"))) { r.Close(); throw new WebException("host"); }
            return r;
        }

        /// Unduh, periksa, lalu tukar. Versi lama dikembalikan kalau penukaran gagal.
        public static void Install(NewVersion v)
        {
            string fresh = Self + ".baru", old = Self + ".lama";
            try
            {
                using (var r = Request(FileUrl(v), "GET", true))
                using (Stream s = r.GetResponseStream())
                using (var f = new FileStream(fresh, FileMode.Create, FileAccess.Write))
                {
                    var buf = new byte[65536]; int n;
                    while ((n = s.Read(buf, 0, buf.Length)) > 0) { f.Write(buf, 0, n); if (f.Length > MaxSize) throw new InvalidDataException(); }
                    if (r.ContentLength >= 0 && f.Length != r.ContentLength) throw new InvalidDataException();
                }
                AssemblyName a;
                try { a = AssemblyName.GetAssemblyName(fresh); } catch (BadImageFormatException) { throw new InvalidDataException(); }
                if (a.Name != Assembly.GetExecutingAssembly().GetName().Name || new Version(a.Version.ToString(3)) != v.Number) throw new InvalidDataException();

                File.Delete(old);
                File.Move(Self, old); // Windows membolehkan .exe yang sedang jalan diganti namanya
                try { File.Move(fresh, Self); }
                catch { File.Move(old, Self); throw; }
            }
            finally { if (File.Exists(fresh)) File.Delete(fresh); }
        }

        public static void CleanUp()
        {
            string old = Self + ".lama";
            for (int i = 0; i < 20 && File.Exists(old); i++)
            {
                try { File.Delete(old); return; }
                catch (IOException) { }
                catch (UnauthorizedAccessException) { } // proses lama belum selesai menutup
                Thread.Sleep(250);
            }
        }
    }
}
