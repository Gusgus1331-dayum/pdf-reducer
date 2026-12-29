const $ = (id) => document.getElementById(id);
const fileInput = $('file');
const engineUrl = URL.createObjectURL(new Blob([$('engine').textContent], { type: 'text/javascript' }));
const supported = typeof OffscreenCanvas !== 'undefined' && 'convertToBlob' in OffscreenCanvas.prototype;

let file = null;
let worker = null;
let result = null; // File hasil, siap disimpan

const errors = {
  locked: 'PDF ini dikunci dengan kata sandi. Buka kuncinya dulu, lalu pilih lagi.',
  broken: 'File ini tidak bisa dibaca. Pastikan file-nya PDF dan bisa dibuka seperti biasa.',
  memory: 'PDF ini terlalu besar untuk memori perangkat ini. Coba di komputer.',
};

function size(bytes) {
  const mb = bytes >= 1e6;
  const n = bytes / (mb ? 1e6 : 1e3);
  return n.toLocaleString('id-ID', { maximumFractionDigits: n < 10 ? 1 : 0 }) + (mb ? ' MB' : ' KB');
}

function say(text, bad = false) {
  $('message').textContent = text;
  $('message').classList.toggle('bad', bad);
}

function showSizes(big, small) {
  const strong = document.createElement('strong');
  strong.textContent = big;
  $('sizes').replaceChildren(strong, small);
}

// empty → ready → working → done
function setState(state) {
  document.body.dataset.state = state;
  $('picked').hidden = state === 'empty';
  $('change').hidden = state === 'working';
  $('levels').hidden = state === 'empty' || state === 'working';
  $('working').hidden = $('cancel').hidden = state !== 'working';
  $('go').hidden = state === 'working';
  $('go').textContent = { empty: 'Pilih PDF', ready: 'Kecilkan PDF', done: 'Simpan PDF' }[state] ?? '';
  $('share').hidden = !(state === 'done' && navigator.canShare?.({ files: [result] }));
}

function ready() {
  result = null;
  say('');
  $('sheet').style.removeProperty('--left');
  showSizes(size(file.size), 'ukuran sekarang');
  setState('ready');
}

function choose(next) {
  if (!next || worker) return;
  if (next.type !== 'application/pdf' && !/\.pdf$/i.test(next.name)) {
    say('Itu bukan file PDF. Pilih file yang berakhiran .pdf.', true);
    return;
  }
  file = next;
  $('name').textContent = file.name;
  ready();
}

function stop() {
  worker?.terminate();
  worker = null;
}

function start() {
  const bar = $('bar');
  bar.removeAttribute('value');
  say('');
  setState('working');
  $('cancel').focus();
  worker = new Worker(engineUrl);
  worker.onmessage = ({ data }) => {
    if (data.type === 'progress') { bar.value = data.value; return; }
    stop();
    if (data.type === 'error') fail(data.code);
    else finish(data);
  };
  worker.onerror = () => { stop(); fail('memory'); };
  worker.postMessage({ file, level: document.querySelector('[name=level]:checked').value });
}

function fail(code) {
  ready();
  say(errors[code], true);
  $('go').focus();
}

function finish({ before, after, bytes, images, signed }) {
  const saved = Math.round((1 - after / before) * 100);
  if (!bytes || saved < 1) {
    ready();
    say('PDF ini sudah sekecil mungkin di tingkat ini. File aslinya tidak diubah.');
    $('go').focus();
    return;
  }
  result = new File([bytes], file.name.replace(/\.pdf$/i, '') + '-kecil.pdf', { type: 'application/pdf' });
  $('sheet').style.setProperty('--left', Math.max(0.03, after / before));
  showSizes(size(after), `${saved}% lebih kecil dari ${size(before)}`);
  const notes = [`Selesai. Ukurannya turun dari ${size(before)} ke ${size(after)}.`];
  if (!images) notes.push('Tidak ada foto yang bisa dikecilkan di PDF ini, jadi penghematannya terbatas.');
  if (signed) notes.push('PDF ini punya tanda tangan digital, dan tanda tangan itu tidak berlaku lagi di file hasil.');
  say(notes.join(' '));
  setState('done');
  $('go').focus();
}

function save() {
  const a = document.createElement('a');
  a.href = URL.createObjectURL(result);
  a.download = result.name;
  a.click();
  setTimeout(() => URL.revokeObjectURL(a.href), 60_000);
}

$('go').onclick = () => {
  const state = document.body.dataset.state;
  if (state === 'empty') fileInput.click();
  else if (state === 'ready') start();
  else save();
};
$('change').onclick = () => fileInput.click();
$('cancel').onclick = () => { stop(); ready(); $('go').focus(); };
$('share').onclick = () => navigator.share({ files: [result] }).catch(() => {});
document.querySelector('.ghost').onclick = () => { if (document.body.dataset.state === 'empty') fileInput.click(); };
fileInput.onchange = () => { choose(fileInput.files[0]); fileInput.value = ''; };
$('levels').onchange = () => ready();

addEventListener('dragover', (e) => { e.preventDefault(); document.body.classList.add('dragging'); });
addEventListener('dragleave', (e) => { if (!e.relatedTarget) document.body.classList.remove('dragging'); });
addEventListener('drop', (e) => {
  e.preventDefault();
  document.body.classList.remove('dragging');
  if (supported) choose(e.dataTransfer.files[0]);
});

if (!supported) {
  $('go').disabled = true;
  say('Browser ini terlalu lama. Perbarui browser, atau pakai Chrome, Edge, Firefox, atau Safari 16.4 ke atas.', true);
}
if (location.protocol.startsWith('http')) {
  $('offline').hidden = matchMedia('(display-mode: standalone)').matches;
  navigator.serviceWorker?.register('sw.js').catch(() => {});
}
