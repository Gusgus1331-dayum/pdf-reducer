// Menggabungkan src/ menjadi satu file index.html yang bisa jalan sendiri.
import { build } from 'esbuild';
import { createHash } from 'node:crypto';
import { readFileSync, writeFileSync } from 'node:fs';

const read = (p) => readFileSync(p, 'utf8');
const bundle = async (entry) => {
  const r = await build({ entryPoints: [entry], bundle: true, minify: true, write: false, format: 'iife', target: ['chrome111', 'safari16.4', 'firefox113'], charset: 'utf8', legalComments: 'none' });
  return r.outputFiles[0].text.replaceAll('</script', '<\\/script').replaceAll('<!--', '<\\!--');
};

const font = readFileSync('node_modules/@fontsource-variable/bricolage-grotesque/files/bricolage-grotesque-latin-wght-normal.woff2').toString('base64');
const css = (await build({ stdin: { contents: read('src/style.css').replace('FONT', font), loader: 'css' }, minify: true, write: false })).outputFiles[0].text;
const licenses = [['pdf-lib', 'pdf-lib/LICENSE.md'], ['pako', 'pako/LICENSE'], ['Bricolage Grotesque', '@fontsource-variable/bricolage-grotesque/LICENSE']]
  .map(([name, p]) => `${name}\n\n${read('node_modules/' + p).trim()}`).join('\n\n----\n\n').replaceAll('--', '- -');

const parts = {
  '/*STYLE*/': css, '<!--LICENSES-->': `<!--\n${licenses}\n-->`,
  '/*ENGINE*/': await bundle('src/engine.js'), '/*APP*/': await bundle('src/app.js'),
};
let html = read('src/index.html');
for (const [mark, text] of Object.entries(parts)) html = html.replace(mark, () => text);
writeFileSync('index.html', html);

const version = createHash('sha256').update(html).digest('hex').slice(0, 12);
writeFileSync('sw.js', read('src/sw.js').replace('VERSION', version));
console.log(`index.html ${(html.length / 1e6).toFixed(2)} MB`);
