// Mengecilkan foto biasa (JPG, PNG, BMP).
using System;
using System.Drawing;
using System.Drawing.Imaging;
using System.IO;
using System.Runtime.InteropServices;

namespace PdfReducer
{
    sealed class PhotoUnsupportedException : Exception { }

    static class Photo
    {
        public static readonly int[] LongSide = { 4000, 2560, 1600 };
        public static readonly long[] Quality = { 85, 75, 60 };

        public static bool Is(string path)
        {
            string e = Path.GetExtension(path).ToLowerInvariant();
            return e == ".jpg" || e == ".jpeg" || e == ".png" || e == ".bmp";
        }

        /// PNG transparan tetap PNG. Selain itu hasilnya JPG.
        public static byte[] Shrink(byte[] data, int longSide, long quality, out string extension)
        {
            if (Reducer.CleanJpeg(data, 4) != null) throw new PhotoUnsupportedException(); // empat kanal: CMYK
            using (var ms = new MemoryStream(data))
            using (Image img = Image.FromStream(ms, true, true)) // true: profil warna diterapkan, jadi warna tidak bergeser
            {
                if ((long)img.Width * img.Height > 200000000) throw new PhotoUnsupportedException();
                double scale = Math.Min(1, (double)longSide / Math.Max(img.Width, img.Height));
                int w = Math.Max(1, (int)Math.Round(img.Width * scale)), h = Math.Max(1, (int)Math.Round(img.Height * scale));
                bool jpeg = img.RawFormat.Guid == ImageFormat.Jpeg.Guid;
                using (Bitmap small = Reducer.Resize(img, w, h, jpeg ? PixelFormat.Format24bppRgb : PixelFormat.Format32bppArgb))
                using (var o = new MemoryStream())
                {
                    if (!jpeg && Transparent(small))
                    {
                        extension = ".png";
                        small.Save(o, ImageFormat.Png);
                        return o.ToArray();
                    }
                    extension = ".jpg";
                    Rotate(img, small);
                    // Tanggal foto disimpan, lokasi GPS dan data lain dibuang.
                    foreach (int id in new[] { 0x132, 0x9003, 0x9004 })
                        if (Array.IndexOf(img.PropertyIdList, id) >= 0) small.SetPropertyItem(img.GetPropertyItem(id));
                    Reducer.SaveJpeg(small, o, quality);
                    return o.ToArray();
                }
            }
        }

        // Foto HP sering disimpan miring dengan catatan arah. Arahnya langsung diterapkan ke gambar.
        static void Rotate(Image source, Bitmap target)
        {
            if (Array.IndexOf(source.PropertyIdList, 0x112) < 0) return;
            byte[] v = source.GetPropertyItem(0x112).Value;
            if (v == null || v.Length < 2) return;
            RotateFlipType[] turn = {
                RotateFlipType.RotateNoneFlipNone, RotateFlipType.RotateNoneFlipNone, RotateFlipType.RotateNoneFlipX, RotateFlipType.Rotate180FlipNone, RotateFlipType.Rotate180FlipX,
                RotateFlipType.Rotate90FlipX, RotateFlipType.Rotate90FlipNone, RotateFlipType.Rotate270FlipX, RotateFlipType.Rotate270FlipNone };
            int n = BitConverter.ToUInt16(v, 0);
            if (n > 1 && n < turn.Length) target.RotateFlip(turn[n]);
        }

        static bool Transparent(Bitmap b)
        {
            BitmapData d = b.LockBits(new Rectangle(0, 0, b.Width, b.Height), ImageLockMode.ReadOnly, PixelFormat.Format32bppArgb);
            try
            {
                var row = new byte[b.Width * 4];
                for (int y = 0; y < b.Height; y++)
                {
                    Marshal.Copy(new IntPtr(d.Scan0.ToInt64() + (long)y * d.Stride), row, 0, row.Length);
                    for (int x = 3; x < row.Length; x += 4) if (row[x] < 250) return true;
                }
                return false;
            }
            finally { b.UnlockBits(d); }
        }
    }
}
