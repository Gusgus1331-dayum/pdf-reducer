# PDF Reducer

Mengecilkan ukuran PDF dan foto langsung di komputer, atau PDF di HP. Ringan, bisa dipakai tanpa internet, dan file kamu tidak dikirim ke mana pun.

**[Unduh untuk Windows](https://github.com/Gusgus1331-dayum/pdf-reducer/releases/latest/download/PDF-Reducer.exe)** (sekitar 80 KB, tanpa instalasi) | [Buka di HP](https://gusgus1331-dayum.github.io/pdf-reducer/) | [Riwayat perubahan](CHANGELOG.md)

## Cara pakai di Windows

### Pertama kali

1. Unduh `PDF-Reducer.exe` dari link di atas dan simpan di folder tetap, misalnya `Documents\PDF Reducer`.
2. Klik dua kali untuk membuka.
3. Kalau muncul "Windows protected your PC", klik **More info**, lalu **Run anyway**. Peringatan ini muncul karena aplikasinya belum punya sertifikat penerbit.

### Mengecilkan file

1. Tarik PDF atau foto (JPG, PNG, BMP) ke jendelanya, atau klik kotaknya. Boleh beberapa file sekaligus.
2. Pilih seberapa kecil: **Ringan**, **Sedang**, **Maksimal**, atau **Target**.
3. Pilih folder untuk menyimpan hasilnya.
4. Klik **Kecilkan file**.

Hasilnya file baru berakhiran `-kecil`. File aslinya tidak diubah.

### Kalau ada batas ukuran

Misalnya portal pendaftaran hanya menerima file sampai 200 KB:

1. Pilih **Target**.
2. Pilih batasnya dari daftar, atau ketik sendiri, misalnya `350 KB`.
3. Klik **Kecilkan file**.

### Langsung dari klik kanan

Aktifkan sekali saja:

1. Buka aplikasinya dan centang **Tampilkan di menu klik kanan Windows**.
2. Pilih tingkat dan folder simpan yang biasa kamu pakai, lalu tutup aplikasinya.

Setelah itu:

1. Di File Explorer, klik kanan satu file atau lebih, sampai 15 sekaligus. Di Windows 11, tekan **Shift + klik kanan** atau pilih **Tampilkan opsi lainnya**.
2. Pilih **Kecilkan gambar** atau **Kecilkan PDF**.

Hasilnya langsung jadi tanpa membuka jendela, dan muncul notifikasi setelah selesai. Tulisan dalam kurung di menu, misalnya **(Sedang)**, adalah tingkat yang dipakai. Untuk menggantinya, buka aplikasinya dan pilih tingkat lain.

### Update

Kalau ada versi baru, muncul tulisan **Update ke versi ...** di kanan bawah. Klik sekali, dan aplikasinya memperbarui diri lalu terbuka lagi. Internet hanya dipakai untuk mengecek dan mengunduh versi baru dari GitHub. Pengguna versi 2.0.0 perlu mengunduh ulang sekali.

### Menghapus aplikasi

Hapus centang **Tampilkan di menu klik kanan Windows** dulu, lalu hapus `PDF-Reducer.exe`.

## Cara pakai di HP

Versi HP hanya untuk PDF, satu file sekali proses.

1. Buka https://gusgus1331-dayum.github.io/pdf-reducer/
2. Ketuk **Pilih PDF**, lalu pilih filenya.
3. Pilih seberapa kecil, lalu ketuk **Kecilkan PDF**.
4. Ketuk **Simpan PDF**.

Supaya bisa dibuka seperti aplikasi, pilih **Tambahkan ke layar utama** di menu browser. Setelah dibuka sekali, halamannya bisa dipakai tanpa internet.

## Cara pakai di Mac dan Linux

Buka [halaman yang sama](https://gusgus1331-dayum.github.io/pdf-reducer/) di browser. Ini juga hanya untuk PDF.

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
- Gambar raksasa yang nyaris kosong di dalam PDF dibiarkan seperti aslinya.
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

1. Tulis perubahannya di `CHANGELOG.md`.
2. Naikkan `<Version>` di `windows/PdfReducer.csproj`, build, lalu salin `out/PDF-Reducer.exe` ke folder utama.
3. Buat rilis di GitHub dengan tag yang sama, misalnya `v2.4.0`, dan lampirkan `PDF-Reducer.exe`. Nama filenya jangan diganti.

Aplikasi yang sudah terpasang baru menawarkan update setelah langkah 3 selesai.

**Versi browser** ada di `src/`. `index.html` dan `sw.js` di folder utama dibuat otomatis, jadi jangan diedit langsung.

```bash
npm install
npm run build
```

Versi browser memakai [pdf-lib](https://github.com/Hopding/pdf-lib), [pako](https://github.com/nodeca/pako), dan font [Bricolage Grotesque](https://github.com/ateliertriay/bricolage). Lisensinya disertakan di dalam `index.html`.
