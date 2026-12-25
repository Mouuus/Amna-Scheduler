// Builds src/locale/messages.en.xlf from the extracted Arabic source (messages.xlf)
// and the English texts in src/locale/en.json.
//
// In en.json, placeholders are written as {$NAME} using the ids Angular
// extracted (INTERPOLATION, START_TAG_STRONG, ...).
//
// Usage: npm run i18n   (extracts, then runs this script; fails if anything is missing)

import { readFileSync, unlinkSync, writeFileSync } from 'node:fs';

const dir = new URL('../src/locale/', import.meta.url);
const sourceXlf = readFileSync(new URL('messages.xlf', dir), 'utf8');
const english = JSON.parse(readFileSync(new URL('en.json', dir), 'utf8'));

const units = [...sourceXlf.matchAll(/<trans-unit id="([^"]+)"[^>]*>\s*<source>([\s\S]*?)<\/source>/g)]
  .map(([, id, source]) => ({ id, source }));

const missing = [];
const problems = [];
const escapeXml = text => text.replace(/&/g, '&amp;').replace(/</g, '&lt;').replace(/>/g, '&gt;');

const body = units.map(({ id, source }) => {
  const text = english[id];
  if (text === undefined) {
    missing.push(id);
    return '';
  }
  const placeholders = new Map([...source.matchAll(/<x id="([^"]+)"[^>]*\/>/g)].map(m => [m[1], m[0]]));
  const target = escapeXml(text).replace(/\{\$([A-Z0-9_]+)\}/g, (_, name) => {
    if (!placeholders.has(name)) problems.push(`${id}: unknown placeholder {$${name}}`);
    return placeholders.get(name) ?? '';
  });
  for (const name of placeholders.keys()) {
    if (!text.includes(`{$${name}}`)) problems.push(`${id}: missing placeholder {$${name}}`);
  }
  return `      <trans-unit id="${id}" datatype="html">
        <source>${source}</source>
        <target>${target}</target>
      </trans-unit>`;
}).filter(Boolean).join('\n');

const unused = Object.keys(english).filter(id => !units.some(u => u.id === id));

writeFileSync(new URL('messages.en.xlf', dir), `<?xml version="1.0" encoding="UTF-8" ?>
<xliff version="1.2" xmlns="urn:oasis:names:tc:xliff:document:1.2">
  <file source-language="ar" target-language="en" datatype="plaintext" original="ng2.template">
    <body>
${body}
    </body>
  </file>
</xliff>
`);
unlinkSync(new URL('messages.xlf', dir));

if (unused.length) console.warn(`Unused English keys: ${unused.join(', ')}`);
if (missing.length || problems.length) {
  if (missing.length) console.error(`Missing English text for: ${missing.join(', ')}`);
  problems.forEach(p => console.error(p));
  process.exit(1);
}
console.log(`messages.en.xlf written (${units.length} messages).`);
