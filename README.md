# PDF Reducer

Mengecilkan ukuran file PDF langsung di komputer atau HP. Ringan, bisa dipakai tanpa internet, dan file kamu tidak dikirim ke mana pun.

## Cara pakai

**Di Windows**

1. [Unduh PDF-Reducer.exe](https://github.com/Gusgus1331-dayum/pdf-reducer/raw/main/PDF-Reducer.exe) (sekitar 60 KB), lalu klik dua kali. Tidak perlu instalasi.
2. Tarik PDF ke jendelanya, atau klik kotaknya. Boleh beberapa file sekaligus.
3. Pilih seberapa kecil, dan pilih folder untuk menyimpan hasilnya.
4. Klik **Kecilkan PDF**. Hasilnya file baru berakhiran `-kecil`, dan file aslinya tidak diubah.

Aplikasi ini belum punya sertifikat penerbit, jadi Windows bisa menampilkan "Windows protected your PC" saat pertama dibuka. Klik **More info**, lalu **Run anyway**.

**Di Mac dan Linux**

Klik **Code**, lalu **Download ZIP**, ekstrak, dan buka `index.html` di browser.

**Di HP**

1. Buka https://gusgus1331-dayum.github.io/pdf-reducer/
2. Pilih **Tambahkan ke layar utama** di menu browser.
3. Setelah itu aplikasinya bisa dibuka tanpa internet.

## Tingkat kompresi

| Tingkat | Resolusi foto maksimal | Cocok untuk |
| --- | --- | --- |
| Ringan | 200 dpi | Dicetak |
| Sedang | 150 dpi | Email dan WhatsApp |
| Maksimal | 110 dpi | Ukuran sekecil mungkin |

Resolusi dihitung seolah foto memenuhi satu halaman. Teks tidak diubah menjadi gambar, jadi tetap tajam dan bisa disalin.

## Batasan

- PDF yang isinya hanya teks biasanya cuma mengecil sedikit.
- Foto CMYK, JPEG 2000, dan hasil scan hitam-putih (CCITT, JBIG2) dibiarkan seperti aslinya.
- PDF berkata sandi harus dibuka kuncinya dulu.
- Tanda tangan digital tidak berlaku lagi di file hasil.
- Aplikasi Windows perlu Windows 10 (versi 1903 ke atas) atau Windows 11.
- Versi browser perlu Chrome, Edge, Firefox, atau Safari versi 16.4 ke atas.

## Mengubah kode

**Aplikasi Windows** ada di `windows/`, C# tanpa library luar. Perlu .NET SDK:

```bash
dotnet build windows -c Release -o out
```

Untuk versi baru: naikkan `<Version>` di `windows/PdfReducer.csproj`, build, lalu salin `out/PDF-Reducer.exe` ke folder utama. Nomor versi terlihat di pojok kiri bawah aplikasi.

**Versi browser** ada di `src/`. `index.html` dan `sw.js` di folder utama dibuat otomatis, jadi jangan diedit langsung.

```bash
npm install
npm run build
```

Versi browser memakai [pdf-lib](https://github.com/Hopding/pdf-lib), [pako](https://github.com/nodeca/pako), dan font [Bricolage Grotesque](https://github.com/ateliertriay/bricolage). Lisensinya disertakan di dalam `index.html`.
