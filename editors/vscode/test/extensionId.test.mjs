// The extension's id (publisher.name in package.json) is the one the release tools and the READMEs name: the
// rename from Bamen left publish-marketplace.ps1 asking the Marketplace for `yotsuda.hana`, which would have waited
// 30 minutes after a good upload and called it unlisted. Run (in editors\vscode): npm test
import test from 'node:test';
import assert from 'node:assert/strict';
import { readFileSync } from 'node:fs';

const root = new URL('../../../', import.meta.url);
const pkg = JSON.parse(readFileSync(new URL('editors/vscode/package.json', root), 'utf8'));
const id = `${pkg.publisher}.${pkg.name}`;
// Extensions other than this one that the files may name.
const others = new Set(['yotsuda.shosa', 'yotsuda.lilysharp', 'yotsuda.lilysharp-soundfont', 'yotsuda.cantoria']);

for (const file of ['tools/publish-marketplace.ps1', 'tools/deploy-extension.ps1', 'README.md', 'editors/vscode/README.md']) {
  test(`${file} names the extension as ${id}`, () => {
    const text = readFileSync(new URL(file, root), 'utf8');
    const named = [...text.matchAll(/\byotsuda\.[a-z][a-z0-9]*(?:-[a-z0-9]+)*(?![\w.])/g)].map(m => m[0]).filter(n => !others.has(n));
    assert.ok(named.length > 0 || file.endsWith('README.md'), `${file} does not name ${id}`);
    for (const n of named) assert.equal(n, id, `${file} names ${n}`);
  });
}

test('the root README names the extension', () => {
  assert.match(readFileSync(new URL('README.md', root), 'utf8'), new RegExp(id.replace('.', '\\.')));
});