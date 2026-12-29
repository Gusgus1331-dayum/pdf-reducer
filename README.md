# PDF Reducer

Mengecilkan ukuran file PDF langsung di HP atau komputer. Ringan (di bawah 1 MB), bisa dipakai tanpa internet, dan file kamu tidak dikirim ke mana pun.

## Cara pakai

**Di komputer**

1. Klik **Code**, lalu **Download ZIP**, dan ekstrak.
2. Buka `index.html` dengan Chrome, Edge, Firefox, atau Safari.

File `index.html` bisa jalan sendiri. File lainnya tidak perlu disalin.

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
- Perlu Chrome, Edge, Firefox, atau Safari versi 16.4 ke atas.

## Mengubah kode

Kode sumbernya ada di `src/`. `index.html` dan `sw.js` di folder utama dibuat otomatis, jadi jangan diedit langsung.

```bash
npm install
npm run build
```

Memakai [pdf-lib](https://github.com/Hopding/pdf-lib), [pako](https://github.com/nodeca/pako), dan font [Bricolage Grotesque](https://github.com/ateliertriay/bricolage). Lisensinya disertakan di dalam `index.html`.
