# PDF Reducer

Mengecilkan ukuran PDF dan foto langsung di komputer, atau PDF di HP. Ringan, bisa dipakai tanpa internet, dan file kamu tidak dikirim ke mana pun.

## Cara pakai

**Di Windows**

1. [Unduh PDF-Reducer.exe](https://github.com/Gusgus1331-dayum/pdf-reducer/raw/main/PDF-Reducer.exe) (sekitar 80 KB), lalu klik dua kali. Tidak perlu instalasi.
2. Tarik PDF atau foto (JPG, PNG, BMP) ke jendelanya, atau klik kotaknya. Boleh beberapa file sekaligus.
3. Pilih seberapa kecil. Kalau ada batas ukuran, misalnya 200 KB, pilih **Target** dan isi batasnya. Lalu pilih folder untuk menyimpan hasilnya.
4. Klik **Kecilkan file**. Hasilnya file baru berakhiran `-kecil`, dan file aslinya tidak diubah.

Aplikasi ini belum punya sertifikat penerbit, jadi Windows bisa menampilkan "Windows protected your PC" saat pertama dibuka. Klik **More info**, lalu **Run anyway**.

Lebih cepat lagi: centang **Tampilkan di menu klik kanan Windows**, lalu klik kanan file di File Explorer dan pilih **Kecilkan gambar** atau **Kecilkan PDF**. Hasilnya langsung jadi tanpa membuka jendela, dan muncul notifikasi setelah selesai. Tingkat dan tempat simpannya mengikuti pilihan terakhir di aplikasi. Di Windows 11 letaknya di **Tampilkan opsi lainnya**. Bisa sampai 15 file sekaligus. Hapus centangnya sebelum membuang aplikasi ini.

Kalau ada versi baru, muncul tulisan **Update ke versi ...** di pojok kanan bawah. Klik sekali, dan aplikasinya memperbarui diri lalu terbuka lagi. Fitur ini ada mulai versi 2.1.0. Internet hanya dipakai untuk mengecek dan mengunduh versi baru dari GitHub.

**Di Mac dan Linux** (hanya PDF)

Klik **Code**, lalu **Download ZIP**, ekstrak, dan buka `index.html` di browser.

**Di HP** (hanya PDF)

1. Buka https://gusgus1331-dayum.github.io/pdf-reducer/
2. Pilih **Tambahkan ke layar utama** di menu browser.
3. Setelah itu aplikasinya bisa dibuka tanpa internet.

## Tingkat kompresi

| Tingkat | Foto di dalam PDF | File foto, sisi panjang | Cocok untuk |
| --- | --- | --- | --- |
| Ringan | 200 dpi | 4000 piksel | Dicetak |
| Sedang | 150 dpi | 2560 piksel | Email dan WhatsApp |
| Maksimal | 110 dpi | 1600 piksel | Ukuran sekecil mungkin |
| Target | 85 sampai 300 dpi | 640 sampai 4000 piksel | Batas ukuran di portal pendaftaran |

Target mencari kualitas terbaik yang masih muat. Kalau batasnya tidak bisa dicapai tanpa merusak isi, hasilnya tetap dibuat sekecil mungkin dan aplikasinya memberi tahu. 1 KB dihitung 1000 byte.

File foto menjadi JPG, kecuali PNG transparan yang tetap PNG. Tanggal foto disimpan, sedangkan lokasi GPS dibuang.

Resolusi di dalam PDF dihitung seolah foto memenuhi satu halaman. Teks tidak diubah menjadi gambar, jadi tetap tajam dan bisa disalin.

## Batasan

- PDF yang isinya hanya teks biasanya cuma mengecil sedikit.
- Foto CMYK, JPEG 2000, dan hasil scan hitam-putih (CCITT, JBIG2) dibiarkan seperti aslinya.
- PDF berkata sandi harus dibuka kuncinya dulu.
- Foto HEIC, WebP, dan CMYK belum didukung.
- Tanda tangan digital tidak berlaku lagi di file hasil.
- Aplikasi Windows perlu Windows 10 (versi 1903 ke atas) atau Windows 11.
- Versi browser perlu Chrome, Edge, Firefox, atau Safari versi 16.4 ke atas.

## Mengubah kode

**Aplikasi Windows** ada di `windows/`, C# tanpa library luar. Perlu .NET SDK:

```bash
dotnet build windows -c Release -o out
```

Merilis versi baru:

1. Naikkan `<Version>` di `windows/PdfReducer.csproj`, build, lalu salin `out/PDF-Reducer.exe` ke folder utama.
2. Buat rilis di GitHub dengan tag yang sama, misalnya `v2.4.0`, dan lampirkan `PDF-Reducer.exe`. Nama filenya jangan diganti.

Aplikasi yang sudah terpasang baru menawarkan update setelah langkah 2 selesai.

**Versi browser** ada di `src/`. `index.html` dan `sw.js` di folder utama dibuat otomatis, jadi jangan diedit langsung.

```bash
npm install
npm run build
```

Versi browser memakai [pdf-lib](https://github.com/Hopding/pdf-lib), [pako](https://github.com/nodeca/pako), dan font [Bricolage Grotesque](https://github.com/ateliertriay/bricolage). Lisensinya disertakan di dalam `index.html`.
