// Check a staged DSH runtime before the installer ships it: every dependency the profile's
// bundles need must resolve the way Node resolves it, and the rows the Host imports at boot must
// import. A runtime that fails here would install fine and then show "this deployment has no
// manageable profile" on the plugin page (LBCS-6).
//
// Usage: node scripts/verify-dsh-runtime.mjs <runtimeDir>

import fs from 'node:fs';
import path from 'node:path';
import { pathToFileURL } from 'node:url';
import { missingRequiredModules, resolvePackageDir } from './lib/runtime-graph.mjs';

// The profile bundles LinkBotsCs boots (ProfileBootstrap.Bundles). The factory plugins are
// installed into the profile's node_modules, not the runtime, so they are not checked here.
export const PROFILE_BUNDLES = ['@deepseek-ai/dsh-base', '@deepseek-ai/dsh-web-app'];

// What the Host imports at boot, and what the plugin page talks to. `execa` is the one that broke:
// the plugin manager imports it, so a runtime missing its dependencies loses the plugin-manager
// row without an error anyone sees on the plugin page.
export const MUST_IMPORT = ['execa', '@deepseek-ai/dsh-plugin-manager', '@deepseek-ai/dsh-host-plugin-inventory'];

/**
 * The file a package's bare specifier loads: its `exports["."]` target when it declares one, else
 * `main`, else index.js. `exports` wins because Node ignores `main` for a package that has it.
 */
function entryFile(dir, manifest) {
  /** A conditional or plain exports target, resolved to a path or null. */
  const target = (value) => {
    if (typeof value === 'string') return value;
    if (value === null || typeof value !== 'object') return null;
    for (const condition of ['import', 'node', 'default', 'require']) {
      const picked = target(value[condition]);
      if (picked !== null) return picked;
    }
    return null;
  };
  const exports = manifest.exports;
  let subpath = null;
  if (typeof exports === 'string') subpath = exports;
  else if (exports !== null && typeof exports === 'object') {
    // Either a subpath map (`{ ".": … }`) or a bare condition map (`{ import: … }`).
    subpath = '.' in exports ? target(exports['.']) : target(exports);
  }
  return path.join(dir, subpath ?? manifest.main ?? 'index.js');
}

/**
 * Check one runtime tree.
 * @param root the runtime directory holding node_modules.
 * @param options.bundles entry packages whose dependencies must resolve; defaults to the profile bundles.
 * @param options.mustImport packages that must import; defaults to what the Host imports at boot.
 * @param options.log where ok lines go; defaults to console.log.
 * @param options.logError where failures go; defaults to console.error.
 * @returns {Promise<boolean>} true when the runtime is whole.
 */
export async function verifyRuntime(root, options = {}) {
  const log = options.log ?? console.log;
  const logError = options.logError ?? console.error;
  const bundles = options.bundles ?? PROFILE_BUNDLES;
  const mustImport = options.mustImport ?? MUST_IMPORT;

  if (!fs.existsSync(path.join(root, 'node_modules'))) {
    logError(`verify-dsh-runtime: no node_modules under ${root}`);
    return false;
  }

  let ok = true;
  const missing = missingRequiredModules(root, [...bundles, ...mustImport]);
  if (missing.length > 0) {
    ok = false;
    logError(`verify-dsh-runtime: ${missing.length} required module(s) do not resolve:`);
    for (const row of missing) logError(`  ${path.relative(root, row.from) || '.'} -> ${row.name}`);
  } else {
    log('verify-dsh-runtime: every required module of the profile bundles resolves');
  }

  for (const name of mustImport) {
    const dir = resolvePackageDir(root, name);
    if (dir === null) {
      ok = false;
      logError(`verify-dsh-runtime: ${name} is not installed`);
      continue;
    }
    let manifest;
    try { manifest = JSON.parse(fs.readFileSync(path.join(dir, 'package.json'), 'utf8')); } catch {
      ok = false;
      logError(`verify-dsh-runtime: ${name} has no readable package.json`);
      continue;
    }
    const file = entryFile(dir, manifest);
    if (!fs.existsSync(file)) {
      ok = false;
      logError(`verify-dsh-runtime: ${name} has no entry file (${path.relative(dir, file)})`);
      continue;
    }
    try {
      await import(pathToFileURL(file).href);
      log(`verify-dsh-runtime: import ${name} ok`);
    } catch (error) {
      ok = false;
      logError(`verify-dsh-runtime: import ${name} failed: ${error.code ?? ''} ${error.message.split('\n')[0]}`);
    }
  }

  return ok;
}

if (process.argv[1] !== undefined && import.meta.url === pathToFileURL(process.argv[1]).href) {
  const root = process.argv[2];
  if (!root) {
    console.error('usage: node scripts/verify-dsh-runtime.mjs <runtimeDir>');
    process.exit(2);
  }
  const ok = await verifyRuntime(root);
  if (!ok) {
    console.error('verify-dsh-runtime: FAILED - do not ship this runtime');
    process.exit(1);
  }
  console.log('verify-dsh-runtime: ok');
}
