// Tests for the runtime dependency-graph helpers and for the two scripts that use them.
//
// Run with: node --test --test-isolation=none tests/runtime-graph.test.mjs
// (--test-isolation=none keeps it in one process: this sandbox forbids spawning child processes
// from Node, and the runner itself is enough here.)
//
// The fixture mirrors the shape that broke the LinkBotsCs installer (LBCS-6): execa ships its own
// get-stream 9 under execa/node_modules, whose dependency @sec-ant/readable-stream exists only at
// the top level. A name-only dependency walk reads the top-level get-stream 5 instead, decides
// @sec-ant/readable-stream is unreachable, deletes it, and every `import('execa')` fails - taking
// the plugin manager (and with it the plugin page) down.

import assert from 'node:assert/strict';
import fs from 'node:fs';
import os from 'node:os';
import path from 'node:path';
import test from 'node:test';

import {
  missingRequiredModules, readManifest, requiredDeps, resolvePackageDir, topLevelPackages, unreachableTopLevelPackages,
} from '../scripts/lib/runtime-graph.mjs';
import { pruneRuntime } from '../scripts/prune-dsh-runtime.mjs';
import { verifyRuntime } from '../scripts/verify-dsh-runtime.mjs';

/**
 * Write a package.
 * @param dir its directory.
 * @param options name (defaults to the directory name), version, deps, peer, peerOptional,
 *   `exports`/`main` to shape the entry Node loads, and `code` for the entry's body (so a fixture
 *   can import its dependency the way the real package does).
 */
function pkg(dir, { name = path.basename(dir), version = '1.0.0', deps = {}, peer = {}, peerOptional = [], exports, main = 'index.js', code = 'export default 1;\n' } = {}) {
  fs.mkdirSync(dir, { recursive: true });
  const manifest = { name, version };
  if (main !== null) manifest.main = main;
  if (exports !== undefined) manifest.exports = exports;
  if (Object.keys(deps).length > 0) manifest.dependencies = deps;
  if (Object.keys(peer).length > 0) manifest.peerDependencies = peer;
  if (peerOptional.length > 0) manifest.peerDependenciesMeta = Object.fromEntries(peerOptional.map((n) => [n, { optional: true }]));
  fs.writeFileSync(path.join(dir, 'package.json'), JSON.stringify(manifest));
  // A package with `exports` but no `main` is the execa shape: the entry is the exports target.
  const entry = main === null ? exports?.default ?? exports?.['.']?.default ?? 'index.js' : main;
  fs.mkdirSync(path.dirname(path.join(dir, entry)), { recursive: true });
  fs.writeFileSync(path.join(dir, entry), code);
}

/** The fixture runtime: nested get-stream 9 needing a top-level package, plus a dev leftover. */
function fixture() {
  const root = fs.mkdtempSync(path.join(os.tmpdir(), 'linkbotscs-graph-'));
  const nm = path.join(root, 'node_modules');
  pkg(root, { name: 'linkbot-dsh-runtime', deps: { execa: '^10.0.1', app: '1.0.0', zod: '^4.6.6' } });
  // execa 10 declares no `main`: its entry is the `exports` default, as in the real runtime, and it
  // imports get-stream the way the real one does, so the import check exercises the whole chain.
  pkg(path.join(nm, 'execa'), {
    deps: { 'get-stream': '^9.0.1' }, main: null, exports: { types: './index.d.ts', default: './index.js' },
    code: "import 'get-stream';\nexport default 1;\n",
  });
  pkg(path.join(nm, 'execa', 'node_modules', 'get-stream'), {
    version: '9.0.1', deps: { '@sec-ant/readable-stream': '^0.4.1' }, code: "import '@sec-ant/readable-stream';\nexport default 1;\n",
  });
  pkg(path.join(nm, '@sec-ant', 'readable-stream'), { version: '0.4.1' });
  pkg(path.join(nm, 'get-stream'), { version: '5.2.0', deps: { pump: '3.0.0' } });
  pkg(path.join(nm, 'pump'));
  pkg(path.join(nm, 'app'), { peer: { '@deepseek-ai/cordis': '~4.1.0' }, peerOptional: ['@deepseek-ai/hmr'] });
  pkg(path.join(nm, '@deepseek-ai', 'cordis'));
  pkg(path.join(nm, 'electron-builder'));
  pkg(path.join(nm, 'zod'), { version: '4.6.7' });
  pkg(path.join(nm, 'app', 'node_modules', 'zod'), { version: '4.6.6' });
  return root;
}

test('resolvePackageDir follows Node: own node_modules first, then up the tree', () => {
  const root = fixture();
  const execa = path.join(root, 'node_modules', 'execa');
  assert.equal(resolvePackageDir(execa, 'get-stream'), path.join(execa, 'node_modules', 'get-stream'));
  // @sec-ant/readable-stream is not under execa/node_modules/get-stream: Node walks up to the root.
  const getStream9 = path.join(execa, 'node_modules', 'get-stream');
  assert.equal(resolvePackageDir(getStream9, '@sec-ant/readable-stream'), path.join(root, 'node_modules', '@sec-ant', 'readable-stream'));
  assert.equal(resolvePackageDir(execa, 'electron-builder'), path.join(root, 'node_modules', 'electron-builder'));
  assert.equal(resolvePackageDir(execa, 'nope'), null);
});

test('requiredDeps counts dependencies and required peers, not optional ones', () => {
  const root = fixture();
  assert.deepEqual(requiredDeps(readManifest(path.join(root, 'node_modules', 'app'))), ['@deepseek-ai/cordis']);
  assert.deepEqual(requiredDeps(readManifest(path.join(root, 'node_modules', 'execa'))), ['get-stream']);
});

test('topLevelPackages keeps scope names and skips .bin', () => {
  const root = fixture();
  fs.mkdirSync(path.join(root, 'node_modules', '.bin'));
  const names = topLevelPackages(path.join(root, 'node_modules')).sort();
  assert.deepEqual(names, ['@deepseek-ai/cordis', '@sec-ant/readable-stream', 'app', 'electron-builder', 'execa', 'get-stream', 'pump', 'zod']);
});

test('unreachableTopLevelPackages keeps a nested package its nested parent needs (the LBCS-6 regression)', () => {
  const root = fixture();
  const { names } = unreachableTopLevelPackages(root);
  // @sec-ant/readable-stream is needed by execa/node_modules/get-stream 9 and must stay.
  assert.ok(!names.includes('@sec-ant/readable-stream'), `would delete a needed package: ${names.join(', ')}`);
  assert.ok(!names.includes('execa'));
  // The top-level get-stream 5 is nobody's dependency here, and the electron-builder leftover is dead.
  assert.ok(names.includes('get-stream'));
  assert.ok(names.includes('electron-builder'));
});

test('missingRequiredModules names what Node could not resolve, and nothing when the tree is whole', () => {
  const root = fixture();
  assert.deepEqual(missingRequiredModules(root, ['app', 'execa']), []);
  fs.rmSync(path.join(root, 'node_modules', '@sec-ant'), { recursive: true, force: true });
  const missing = missingRequiredModules(root, ['app', 'execa']);
  assert.equal(missing.length, 1);
  assert.equal(missing[0].name, '@sec-ant/readable-stream');
  assert.equal(missing[0].from, path.join(root, 'node_modules', 'execa', 'node_modules', 'get-stream'));
});

test('pruneRuntime keeps what the tree needs, drops the leftovers, and only dedupes a zod the root satisfies', () => {
  const root = fixture();
  const lines = [];
  pruneRuntime(root, (line) => lines.push(line));

  assert.ok(fs.existsSync(path.join(root, 'node_modules', '@sec-ant', 'readable-stream')), 'a needed package was pruned');
  assert.ok(!fs.existsSync(path.join(root, 'node_modules', 'electron-builder')), 'the leftover was not pruned');
  assert.ok(!fs.existsSync(path.join(root, 'node_modules', 'get-stream')), 'the unreachable get-stream 5 was not pruned');
  assert.deepEqual(missingRequiredModules(root, ['app', 'execa']), []);
  // The root zod is 4.6.7: it serves the nested 4.6.6 (`^4.6.6`), so that copy goes.
  assert.ok(!fs.existsSync(path.join(root, 'node_modules', 'app', 'node_modules', 'zod')), 'a nested zod the root satisfies was kept');
  assert.ok(lines.some((line) => line.includes('deduped zod: 1 nested copies')), lines.join('\n'));
});

test('pruneRuntime keeps a nested zod of another major', () => {
  const root = fixture();
  pkg(path.join(root, 'node_modules', 'app', 'node_modules', 'zod'), { version: '3.25.76' });
  const lines = [];
  pruneRuntime(root, (line) => lines.push(line));
  assert.ok(fs.existsSync(path.join(root, 'node_modules', 'app', 'node_modules', 'zod')), 'a zod 3 copy was pruned');
  assert.ok(lines.some((line) => line.includes('kept 1 nested zod copies the root does not satisfy')), lines.join('\n'));
});

test('pruneRuntime keeps a nested stable zod when the root copy is a prerelease of the same version', () => {
  const root = fixture();
  pkg(path.join(root, 'node_modules', 'zod'), { version: '4.6.7-beta.1' });
  pkg(path.join(root, 'node_modules', 'app', 'node_modules', 'zod'), { version: '4.6.7' });
  pruneRuntime(root, () => {});
  assert.ok(fs.existsSync(path.join(root, 'node_modules', 'app', 'node_modules', 'zod')), 'a stable zod was replaced by a prerelease');
});

test('verifyRuntime passes a whole runtime whose packages declare no main', async () => {
  const root = fixture();
  const lines = [];
  const ok = await verifyRuntime(root, {
    bundles: ['app'],
    mustImport: ['execa'],
    log: (line) => lines.push(line),
    logError: (line) => lines.push(line),
  });
  assert.equal(ok, true, lines.join('\n'));
  // execa declares no `main` here: the check must load its `exports` default and succeed.
  assert.ok(lines.some((line) => line.includes('import execa ok')), lines.join('\n'));
});

test('verifyRuntime fails a runtime with an unresolved module and names it', async () => {
  const root = fixture();
  fs.rmSync(path.join(root, 'node_modules', '@sec-ant'), { recursive: true, force: true });
  const lines = [];
  const ok = await verifyRuntime(root, {
    bundles: ['app'],
    mustImport: ['execa'],
    log: (line) => lines.push(line),
    logError: (line) => lines.push(line),
  });
  assert.equal(ok, false);
  assert.ok(lines.some((line) => line.includes('-> @sec-ant/readable-stream')), lines.join('\n'));
  assert.ok(lines.some((line) => line.includes('import execa failed')), lines.join('\n'));
});
