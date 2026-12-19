// Trim the DSH runtime the LinkBotsCs installer ships, the way LobsterAI's build-dsh-runtime.cjs
// does: drop the heavy optional native packages we do not use, other platforms' prebuilds, and
// the files no runtime reads (source maps, typings, docs, tests).
//
// Usage: node scripts/prune-dsh-runtime.mjs <runtimeDir>
//
// What goes and why:
//   - @deepseek-ai/libreoffice-kit-wasm + libreoffice-kit-win32-x64: the LibreOffice engine
//     (~335 MB). Office files are handled by officecli now; the profile patch disables the
//     office-kit / skill-office rows (see ProfileBootstrap).
//   - electron, electron-winstaller: a dev leftover in the npm tree (nothing in DSH imports it).
//   - *.map / *.d.ts / README / CHANGELOG / tests: ~170 MB the runtime never reads.
//   - node-pty prebuilds for other platforms + *.pdb debug symbols: only this platform is shipped.

import fs from 'node:fs';
import path from 'node:path';

const root = process.argv[2];
if (!root) {
  console.error('usage: node scripts/prune-dsh-runtime.mjs <runtimeDir>');
  process.exit(2);
}
const nodeModules = path.join(root, 'node_modules');
if (!fs.existsSync(nodeModules)) {
  console.error(`prune-dsh-runtime: no node_modules under ${root}`);
  process.exit(2);
}

const FILE_PATTERNS = [
  /\.map$/i,
  /\.d\.ts$/i,
  /\.d\.cts$/i,
  /\.d\.mts$/i,
  /^readme(\.(md|txt|rst))?$/i,
  /^changelog(\.(md|txt|rst))?$/i,
  /^history(\.(md|txt|rst))?$/i,
  /^authors(\.(md|txt))?$/i,
  /^contributors(\.(md|txt))?$/i,
  /^\.eslintrc/i,
  /^\.prettierrc/i,
  /^\.editorconfig$/i,
  /^\.npmignore$/i,
  /^\.gitignore$/i,
  /^\.gitattributes$/i,
  /^tsconfig(\..+)?\.json$/i,
  /^jest\.config/i,
  /^vitest\.config/i,
  /^\.babelrc/i,
  /^babel\.config/i,
  /\.test\.\w+$/i,
  /\.spec\.\w+$/i,
];
const DIR_NAMES = new Set(['test', 'tests', '__tests__', '__mocks__', '.github', 'example', 'examples', 'coverage']);

// Paths relative to node_modules, removed whole.
const HEAVY_PACKAGES = [
  '@deepseek-ai/libreoffice-kit-wasm',
  '@deepseek-ai/libreoffice-kit-win32-x64',
  'electron',
  'electron-winstaller',
];

let removedBytes = 0;
let removedFiles = 0;

function directorySize(dir) {
  let total = 0;
  let files = 0;
  const walk = (d) => {
    for (const entry of fs.readdirSync(d, { withFileTypes: true })) {
      const p = path.join(d, entry.name);
      if (entry.isDirectory()) walk(p);
      else if (entry.isFile()) {
        total += fs.statSync(p).size;
        files += 1;
      }
    }
  };
  try { walk(dir); } catch { /* raced away */ }
  return { total, files };
}

function removeDir(dir, label) {
  if (!fs.existsSync(dir)) return;
  const { total, files } = directorySize(dir);
  fs.rmSync(dir, { recursive: true, force: true });
  removedBytes += total;
  removedFiles += files;
  console.log(`pruned ${label} (${(total / 1024 / 1024).toFixed(1)} MB, ${files} files)`);
}

function pruneFiles(dir) {
  let entries;
  try { entries = fs.readdirSync(dir, { withFileTypes: true }); } catch { return; }
  for (const entry of entries) {
    const p = path.join(dir, entry.name);
    if (entry.isDirectory()) {
      if (DIR_NAMES.has(entry.name.toLowerCase())) { removeDir(p, p.slice(nodeModules.length + 1)); continue; }
      pruneFiles(p);
      continue;
    }
    if (!entry.isFile()) continue;
    if (FILE_PATTERNS.some((re) => re.test(entry.name))) {
      try {
        const size = fs.statSync(p).size;
        fs.rmSync(p);
        removedBytes += size;
        removedFiles += 1;
      } catch { /* raced away */ }
    }
  }
}

for (const rel of HEAVY_PACKAGES) removeDir(path.join(nodeModules, ...rel.split('/')), rel);

// node-pty prebuilds: keep the current platform only (and drop .pdb debug symbols).
const prebuilds = path.join(nodeModules, 'node-pty', 'prebuilds');
if (fs.existsSync(prebuilds)) {
  const keep = `${process.platform}-${process.arch}`;
  for (const entry of fs.readdirSync(prebuilds, { withFileTypes: true })) {
    if (entry.isDirectory() && entry.name !== keep) removeDir(path.join(prebuilds, entry.name), `node-pty/prebuilds/${entry.name}`);
  }
  for (const f of fs.readdirSync(prebuilds, { recursive: true })) {
    const p = path.join(prebuilds, String(f));
    if (p.toLowerCase().endsWith('.pdb')) removeDir(p, 'node-pty .pdb');
  }
}

pruneFiles(nodeModules);

// Dedupe zod: npm left a copy of zod under almost every @deepseek-ai package (67 copies,
// ~236 MB) while the runtime root already has zod 4.6.6. LobsterAI pins one shared zod at the
// runtime root (its verifySharedZod); Node finds the root copy once the nested one is gone.
{
  const rootZod = path.join(nodeModules, 'zod', 'package.json');
  if (fs.existsSync(rootZod)) {
    const nested = [];
    const scan = (dir) => {
      let entries;
      try { entries = fs.readdirSync(dir, { withFileTypes: true }); } catch { return; }
      for (const entry of entries) {
        if (!entry.isDirectory()) continue;
        if (entry.name === '.bin' || entry.name === '.pnpm') continue;
        const p = path.join(dir, entry.name);
        if (entry.name === 'zod' && path.resolve(dir) !== path.resolve(nodeModules)) { nested.push(p); continue; }
        scan(p);
      }
    };
    scan(nodeModules);
    for (const p of nested) removeDir(p, `nested ${path.relative(nodeModules, p)}`);
    console.log(`deduped zod: ${nested.length} nested copies -> the root zod`);
  }
}

console.log(`prune-dsh-runtime: removed ${(removedBytes / 1024 / 1024).toFixed(0)} MB / ${removedFiles} files from ${root}`);
