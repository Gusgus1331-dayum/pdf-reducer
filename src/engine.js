// Mesin kompresi. Jalan di Web Worker supaya tampilan tidak macet.
import {
  PDFDocument, PDFName, PDFNumber, PDFArray, PDFDict, PDFRef, PDFRawStream, PDFStream,
  PDFString, PDFHexString, decodePDFRawStream,
} from 'pdf-lib';
import { inflate, deflate } from 'pako';

// dpi: resolusi foto kalau foto itu memenuhi satu halaman. q: kualitas JPEG.
export const LEVELS = {
  ringan: { dpi: 200, q: 0.82 },
  sedang: { dpi: 150, q: 0.7 },
  maksimal: { dpi: 110, q: 0.5 },
};
const MAX_PIXELS = 16_000_000; // batas canvas di iPhone
const N = (s) => PDFName.of(s);

export async function compress(bytes, level, onProgress = () => {}) {
  const { dpi, q } = LEVELS[level];
  const doc = await PDFDocument.load(bytes, { updateMetadata: false, throwOnInvalidObject: false });
  const ctx = doc.context;
  const signed = isSigned(ctx);

  dropUnreachable(ctx);

  const maxLong = Math.round((longestPageSide(doc) / 72) * dpi);
  const entries = ctx.enumerateIndirectObjects().filter(([, o]) => o instanceof PDFRawStream);
  // Topeng transparansi harus tetap abu-abu, jadi tidak boleh dijadikan JPEG berwarna.
  const masks = new Set(entries.map(([, o]) => o.dict.get(N('SMask'))).filter((r) => r instanceof PDFRef));
  let images = 0;
  for (let i = 0; i < entries.length; i++) {
    const [ref, stream] = entries[i];
    let next = null;
    if (stream.dict.lookup(N('Subtype')) === N('Image') && !masks.has(ref)) {
      try {
        next = await shrinkImage(ctx, stream, maxLong, q);
        if (next) images++;
      } catch {
        next = null; // gambar yang tidak bisa dibaca dibiarkan seperti aslinya
      }
    }
    next ??= deflatePlain(stream);
    if (next) ctx.assign(ref, next);
    onProgress((i + 1) / entries.length);
  }

  const out = await doc.save({ useObjectStreams: true, addDefaultPage: false, updateFieldAppearances: false });
  return { bytes: out, images, pages: doc.getPageCount(), signed };
}

function isSigned(ctx) {
  return ctx.enumerateIndirectObjects().some(([, o]) => o instanceof PDFDict && o.has(N('ByteRange')));
}

function longestPageSide(doc) {
  let max = 0;
  for (const page of doc.getPages()) {
    const { width, height } = page.getMediaBox();
    const unit = page.node.lookup(N('UserUnit'));
    const scale = unit instanceof PDFNumber ? unit.asNumber() : 1;
    max = Math.max(max, Math.abs(width) * scale, Math.abs(height) * scale);
  }
  return max || 842;
}

// Sisa revisi lama sering ikut tersimpan di PDF walau sudah tidak dipakai.
function dropUnreachable(ctx) {
  const seen = new Set();
  const { Root, Info } = ctx.trailerInfo;
  const stack = [Root, Info];
  while (stack.length) {
    const o = stack.pop();
    if (o instanceof PDFRef) {
      if (seen.has(o)) continue;
      seen.add(o);
      stack.push(ctx.lookup(o));
    } else if (o instanceof PDFArray) {
      for (const v of o.asArray()) stack.push(v);
    } else if (o instanceof PDFDict) {
      for (const v of o.values()) stack.push(v);
    } else if (o instanceof PDFStream) {
      stack.push(o.dict);
    }
  }
  for (const [ref] of ctx.enumerateIndirectObjects()) if (!seen.has(ref)) ctx.delete(ref);
}

function deflatePlain(stream) {
  if (stream.dict.has(N('Filter')) || stream.dict.has(N('F'))) return null;
  // XMP sengaja dibiarkan terbaca oleh program lain.
  if (stream.dict.lookup(N('Type')) === N('Metadata')) return null;
  const packed = deflate(stream.contents, { level: 9 });
  if (packed.length >= stream.contents.length) return null;
  const dict = stream.dict.clone();
  dict.set(N('Filter'), N('FlateDecode'));
  dict.delete(N('DecodeParms'));
  return PDFRawStream.of(dict, packed);
}

async function shrinkImage(ctx, stream, maxLong, q) {
  const { dict } = stream;
  const num = (d, k, fallback) => {
    const v = d.lookup(N(k));
    return v instanceof PDFNumber ? v.asNumber() : fallback;
  };
  // Kasus yang artinya berubah kalau piksel diganti: lewati saja.
  if (String(dict.lookup(N('ImageMask'))) === 'true') return null;
  if (dict.has(N('Decode')) || dict.lookup(N('Mask')) instanceof PDFArray) return null;
  const smask = dict.lookup(N('SMask'));
  if (smask instanceof PDFStream && smask.dict.has(N('Matte'))) return null;

  const w = num(dict, 'Width', 0);
  const h = num(dict, 'Height', 0);
  if (w * h < 4096) return null;

  const cs = colorSpace(dict.lookup(N('ColorSpace')));
  if (!cs) return null;

  const filters = asList(dict.lookup(N('Filter')), ctx).map(String);
  const parms = asList(dict.lookup(N('DecodeParms')), ctx);
  let data = stream.contents;
  let source;
  for (let i = 0; i < filters.length; i++) {
    const p = parms[i] instanceof PDFDict ? parms[i] : null;
    if (filters[i] === '/FlateDecode') {
      data = inflate(data);
      const predictor = p ? num(p, 'Predictor', 1) : 1;
      if (predictor >= 10) data = undoPng(data, num(p, 'Columns', 1), num(p, 'Colors', 1), num(p, 'BitsPerComponent', 8));
      else if (predictor !== 1) return null;
    } else if (filters[i] === '/ASCII85Decode' || filters[i] === '/ASCIIHexDecode') {
      const one = ctx.obj({ Filter: filters[i].slice(1) });
      data = decodePDFRawStream(PDFRawStream.of(one, data)).decode();
    } else if (filters[i] === '/DCTDecode' && i === filters.length - 1) {
      if (p || cs.palette) return null;
      const jpeg = readJpeg(data);
      if (!jpeg || jpeg.components !== cs.n) return null;
      // PDF mengabaikan rotasi EXIF dan profil warna di dalam JPEG, jadi keduanya dibuang.
      source = await createImageBitmap(new Blob([jpeg.bytes], { type: 'image/jpeg' }), { colorSpaceConversion: 'none' });
    } else return null;
  }

  let bpc = 8;
  if (!source) {
    bpc = num(dict, 'BitsPerComponent', 8);
    if (bpc !== 8 || w * h > 60_000_000 || data.length < w * h * cs.n) return null;
    source = await createImageBitmap(new ImageData(toRgba(data, w, h, cs), w, h));
  }

  const sw = source.width;
  const sh = source.height;
  const scale = Math.min(1, maxLong / Math.max(sw, sh), Math.sqrt(MAX_PIXELS / (sw * sh)));
  const tw = Math.max(1, Math.round(sw * scale));
  const th = Math.max(1, Math.round(sh * scale));
  const canvas = new OffscreenCanvas(tw, th);
  const g = canvas.getContext('2d', { alpha: false });
  g.imageSmoothingQuality = 'high';
  g.drawImage(source, 0, 0, tw, th);
  source.close();
  const blob = await canvas.convertToBlob({ type: 'image/jpeg', quality: q });
  canvas.width = canvas.height = 1; // lepas memori lebih cepat di HP
  if (blob.type !== 'image/jpeg' || blob.size > stream.contents.length * 0.95) return null;

  const next = dict.clone();
  next.set(N('Width'), PDFNumber.of(tw));
  next.set(N('Height'), PDFNumber.of(th));
  next.set(N('BitsPerComponent'), PDFNumber.of(8));
  next.set(N('Filter'), N('DCTDecode'));
  next.delete(N('DecodeParms'));
  // JPEG dari browser selalu tiga kanal. Profil RGB asli tetap dipakai kalau ada.
  if (cs.n !== 3) next.set(N('ColorSpace'), N('DeviceRGB'));
  return PDFRawStream.of(next, new Uint8Array(await blob.arrayBuffer()));
}

function asList(v, ctx) {
  if (v === undefined) return [];
  return v instanceof PDFArray ? v.asArray().map((x) => ctx.lookup(x)) : [v];
}

// Hanya abu-abu, RGB, dan palet RGB. CMYK dan warna khusus cetak tidak disentuh.
function colorSpace(v) {
  const name = String(v);
  if (name === '/DeviceRGB') return { n: 3 };
  if (name === '/DeviceGray') return { n: 1 };
  if (!(v instanceof PDFArray)) return null;
  const kind = String(v.lookup(0));
  if (kind === '/CalRGB') return { n: 3 };
  if (kind === '/CalGray') return { n: 1 };
  if (kind === '/ICCBased') {
    const n = v.lookup(1)?.dict?.lookup(N('N'))?.asNumber();
    const alt = String(v.lookup(1)?.dict?.lookup(N('Alternate')));
    return (n === 3 || n === 1) && alt !== '/Lab' ? { n } : null;
  }
  if (kind === '/Indexed') {
    const base = colorSpace(v.lookup(1));
    if (!base || base.n !== 3 || base.palette) return null;
    const table = v.lookup(3);
    let palette;
    if (table instanceof PDFString || table instanceof PDFHexString) palette = table.asBytes();
    else if (table instanceof PDFRawStream) {
      const f = table.dict.lookup(N('Filter'));
      if (f === undefined) palette = table.contents;
      else if (String(f) === '/FlateDecode' && !table.dict.has(N('DecodeParms'))) palette = inflate(table.contents);
    }
    return palette ? { n: 1, palette } : null;
  }
  return null;
}

function toRgba(data, w, h, { n, palette }) {
  const out = new Uint8ClampedArray(w * h * 4);
  for (let i = 0, o = 0; o < out.length; i += n, o += 4) {
    if (palette) {
      const p = data[i] * 3;
      out[o] = palette[p]; out[o + 1] = palette[p + 1]; out[o + 2] = palette[p + 2];
    } else if (n === 1) {
      out[o] = out[o + 1] = out[o + 2] = data[i];
    } else {
      out[o] = data[i]; out[o + 1] = data[i + 1]; out[o + 2] = data[i + 2];
    }
    out[o + 3] = 255;
  }
  return out;
}

function undoPng(data, columns, colors, bits) {
  const bpp = Math.max(1, (colors * bits) >> 3);
  const row = Math.ceil((columns * colors * bits) / 8);
  const rows = Math.floor(data.length / (row + 1));
  const out = new Uint8Array(rows * row);
  for (let y = 0; y < rows; y++) {
    const type = data[y * (row + 1)];
    const src = y * (row + 1) + 1;
    const dst = y * row;
    for (let x = 0; x < row; x++) {
      const a = x >= bpp ? out[dst + x - bpp] : 0;
      const b = y ? out[dst + x - row] : 0;
      let add = 0;
      if (type === 1) add = a;
      else if (type === 2) add = b;
      else if (type === 3) add = (a + b) >> 1;
      else if (type === 4) {
        const c = x >= bpp && y ? out[dst + x - row - bpp] : 0;
        const pa = Math.abs(b - c), pb = Math.abs(a - c), pc = Math.abs(a + b - 2 * c);
        add = pa <= pb && pa <= pc ? a : pb <= pc ? b : c;
      }
      out[dst + x] = data[src + x] + add;
    }
  }
  return out;
}

// Baca jumlah kanal, dan salin JPEG tanpa APP1 (EXIF) serta APP2 (profil warna).
function readJpeg(b) {
  if (b[0] !== 0xff || b[1] !== 0xd8) return null;
  const parts = [b.subarray(0, 2)];
  let components = 0;
  let i = 2;
  while (i + 4 <= b.length) {
    if (b[i] !== 0xff) return null;
    const m = b[i + 1];
    if (m === 0xff) { i++; continue; }
    if (m === 0xda) break;
    const end = i + 2 + ((b[i + 2] << 8) | b[i + 3]);
    if (m >= 0xc0 && m <= 0xcf && m !== 0xc4 && m !== 0xc8 && m !== 0xcc) components = b[i + 9];
    if (m !== 0xe1 && m !== 0xe2) parts.push(b.subarray(i, end));
    i = end;
  }
  if (!components) return null;
  parts.push(b.subarray(i));
  return { components, bytes: new Blob(parts) };
}

if (typeof WorkerGlobalScope !== 'undefined') {
  self.onmessage = async ({ data: { file, level } }) => {
    try {
      const input = new Uint8Array(await file.arrayBuffer());
      const before = input.length;
      const r = await compress(input, level, (value) => self.postMessage({ type: 'progress', value }));
      const smaller = r.bytes.length < before;
      self.postMessage(
        { type: 'done', before, after: r.bytes.length, images: r.images, pages: r.pages, signed: r.signed, bytes: smaller ? r.bytes : null },
        smaller ? [r.bytes.buffer] : [],
      );
    } catch (e) {
      const code = /is encrypted/.test(e?.message) ? 'locked' : e instanceof RangeError ? 'memory' : 'broken';
      self.postMessage({ type: 'error', code });
    }
  };
}
