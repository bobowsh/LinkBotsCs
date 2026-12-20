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
//   - packages nothing reaches from the runtime's own package.json, resolved the way Node does
//     (see scripts/lib/runtime-graph.mjs). Resolving per directory matters: execa ships its own
//     get-stream 9 under execa/node_modules, whose dependency @sec-ant/readable-stream only exists
//     at the top level. A name-only walk read the top-level get-stream 5 instead, called that
//     dependency unreachable and deleted it, and every `import('execa')` then failed - which is
//     how the plugin manager went missing from the profile and the plugin page started saying
//     "this deployment has no manageable profile" (LBCS-6).

import fs from 'node:fs';
import path from 'node:path';
import { pathToFileURL } from 'node:url';
import { readManifest, unreachableTopLevelPackages } from './lib/runtime-graph.mjs';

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

/**
 * Prune one runtime tree in place.
 * @param root the runtime directory holding node_modules.
 * @param log where progress lines go; defaults to console.log.
 * @returns {{ removedBytes: number, removedFiles: number }} what the prune deleted.
 */
export function pruneRuntime(root, log = console.log) {
  const nodeModules = path.join(root, 'node_modules');
  if (!fs.existsSync(nodeModules)) throw new Error(`prune-dsh-runtime: no node_modules under ${root}`);

  let removedBytes = 0;
  let removedFiles = 0;

  const removeDir = (dir, label) => {
    if (!fs.existsSync(dir)) return;
    const { total, files } = directorySize(dir);
    fs.rmSync(dir, { recursive: true, force: true });
    removedBytes += total;
    removedFiles += files;
    log(`pruned ${label} (${(total / 1024 / 1024).toFixed(1)} MB, ${files} files)`);
  };

  const pruneFiles = (dir) => {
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
  };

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
  // ~236 MB) while the runtime root already has zod. LobsterAI pins one shared zod at the runtime
  // root (its verifySharedZod); Node finds the root copy once the nested one is gone. A nested copy
  // goes only when the root copy is the same major, not older, and not a prerelease of that same
  // version, so `^4.6.6` is served by the root 4.6.7 while a zod 3 copy stays where it was
  // installed. The parent's own range is not consulted: reading it would mean resolving every
  // dependant, and a copy of another major is the only case this has to protect.
  const rootZod = readManifest(path.join(nodeModules, 'zod'));
  if (rootZod !== null) {
    const parsed = (version) => {
      const match = /^(\d+)\.(\d+)\.(\d+)(?:-([^+]*))?/.exec(String(version));
      if (match === null) return null;
      return { major: Number(match[1]), minor: Number(match[2]), patch: Number(match[3]), prerelease: match[4] ?? null };
    };
    const rootVersion = parsed(rootZod.version);
    const satisfies = (copy) => {
      const nestedVersion = parsed(copy.version);
      if (rootVersion === null || nestedVersion === null) return false;
      if (rootVersion.major !== nestedVersion.major) return false;
      // A prerelease only replaces an older release of the same major; it never replaces the same
      // version's stable build, and a stable root never replaces a nested prerelease.
      if (nestedVersion.prerelease === null && rootVersion.prerelease !== null) return false;
      if (nestedVersion.prerelease !== null && rootVersion.prerelease === null) return false;
      const keys = ['minor', 'patch'];
      for (const key of keys) {
        if (rootVersion[key] > nestedVersion[key]) return true;
        if (rootVersion[key] < nestedVersion[key]) return false;
      }
      return rootVersion.prerelease === nestedVersion.prerelease;
    };
    const nested = [];
    const kept = [];
    const scan = (dir) => {
      let entries;
      try { entries = fs.readdirSync(dir, { withFileTypes: true }); } catch { return; }
      for (const entry of entries) {
        if (!entry.isDirectory()) continue;
        if (entry.name === '.bin' || entry.name === '.pnpm') continue;
        const p = path.join(dir, entry.name);
        if (entry.name === 'zod' && path.resolve(dir) !== path.resolve(nodeModules)) {
          const copy = readManifest(p);
          if (copy !== null && satisfies(copy)) nested.push(p);
          else kept.push(`${path.relative(nodeModules, p)}@${copy?.version ?? '?'}`);
          continue;
        }
        scan(p);
      }
    };
    scan(nodeModules);
    for (const p of nested) removeDir(p, `nested ${path.relative(nodeModules, p)}`);
    log(`deduped zod: ${nested.length} nested copies -> the root zod ${rootZod.version}`);
    if (kept.length > 0) log(`kept ${kept.length} nested zod copies the root does not satisfy: ${kept.join(', ')}`);
  }

  // LobsterAI prunes the speech engine (sherpa-onnx-*) too; the sensevoice plugin only lives in the
  // optional voice-input bundle, not in the linkbot profile's bundles.
  for (const entry of fs.readdirSync(nodeModules, { withFileTypes: true })) {
    if (!entry.isDirectory() || !entry.name.startsWith('sherpa-onnx')) continue;
    removeDir(path.join(nodeModules, entry.name), entry.name);
  }

  // Drop packages nothing needs: walk the runtime package.json's dependency graph the way Node
  // resolves it (per directory, so nested copies keep their own dependencies), then delete every
  // top-level package that walk did not reach (the electron-builder toolchain npm left installed,
  // plus optional platform leftovers). Same effect as LobsterAI's `npm install --omit=dev`.
  const { names } = unreachableTopLevelPackages(root);
  for (const name of names) removeDir(path.join(nodeModules, ...name.split('/')), name);
  log(`pruned ${names.length} unreachable top-level packages`);

  log(`prune-dsh-runtime: removed ${(removedBytes / 1024 / 1024).toFixed(0)} MB / ${removedFiles} files from ${root}`);
  return { removedBytes, removedFiles };
}

if (process.argv[1] !== undefined && import.meta.url === pathToFileURL(process.argv[1]).href) {
  const root = process.argv[2];
  if (!root) {
    console.error('usage: node scripts/prune-dsh-runtime.mjs <runtimeDir>');
    process.exit(2);
  }
  try {
    pruneRuntime(root);
  } catch (error) {
    console.error(error.message);
    process.exit(2);
  }
}
