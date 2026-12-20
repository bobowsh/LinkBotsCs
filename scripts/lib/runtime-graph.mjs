// Node-style package resolution over a DSH runtime tree, shared by the prune step and the
// verify step (and by tests/runtime-graph.test.mjs).
//
// Why this exists: the prune step used to walk dependencies by *name* only, always reading
// node_modules/<name>/package.json. A dependency that npm installed nested — execa's
// get-stream 9, whose dependency @sec-ant/readable-stream lives at the top level only —
// was therefore invisible to that walk, and the reachability pass deleted the package.
// Resolution must follow Node's own rule: look in <dir>/node_modules, then walk up.

import fs from 'node:fs'
import path from 'node:path'

/** The package directory `name` resolves to from `fromDir`, or null. */
export function resolvePackageDir(fromDir, name) {
  let dir = path.resolve(fromDir)
  for (;;) {
    const candidate = path.join(dir, 'node_modules', ...name.split('/'))
    if (fs.existsSync(path.join(candidate, 'package.json'))) return candidate
    const parent = path.dirname(dir)
    if (parent === dir) return null
    dir = parent
  }
}

/** A package's package.json, or null when it is missing or unreadable. */
export function readManifest(dir) {
  try { return JSON.parse(fs.readFileSync(path.join(dir, 'package.json'), 'utf8')) } catch { return null }
}

/**
 * The dependencies a package needs at run time: `dependencies`, plus every peer dependency that
 * is not declared optional. `optionalDependencies` are left out because they are allowed to be
 * absent (platform prebuilds such as @img/sharp-win32-x64 or sherpa-onnx-*).
 */
export function requiredDeps(manifest) {
  const names = new Set(Object.keys(manifest?.dependencies ?? {}))
  for (const name of Object.keys(manifest?.peerDependencies ?? {})) {
    if (manifest?.peerDependenciesMeta?.[name]?.optional !== true) names.add(name)
  }
  return [...names]
}

/** Every package directory directly under a runtime's node_modules, as `name` (scope kept). */
export function topLevelPackages(nodeModules) {
  const names = []
  for (const entry of fs.readdirSync(nodeModules, { withFileTypes: true })) {
    if (!entry.isDirectory() || entry.name === '.bin' || entry.name === '.pnpm') continue
    if (entry.name.startsWith('@')) {
      for (const scoped of fs.readdirSync(path.join(nodeModules, entry.name), { withFileTypes: true })) {
        if (scoped.isDirectory()) names.push(`${entry.name}/${scoped.name}`)
      }
    } else names.push(entry.name)
  }
  return names
}

/**
 * Walk the runtime's dependency graph the way Node resolves it.
 * @returns {{ dirs: Set<string>, unresolved: { from: string, name: string }[] }} the package
 * directories reached, and every name that did not resolve from where it was asked for.
 */
export function reachablePackageDirs(root, entryNames) {
  const manifest = readManifest(root)
  const queue = []
  const roots = entryNames ?? [...Object.keys(manifest?.dependencies ?? {}), ...Object.keys(manifest?.optionalDependencies ?? {})]
  for (const name of roots) queue.push({ fromDir: root, name })

  const dirs = new Set()
  const unresolved = []
  while (queue.length > 0) {
    const { fromDir, name } = queue.pop()
    const dir = resolvePackageDir(fromDir, name)
    if (dir === null) { unresolved.push({ from: fromDir, name }); continue }
    if (dirs.has(dir)) continue
    dirs.add(dir)
    const pkg = readManifest(dir)
    if (pkg === null) continue
    for (const dep of Object.keys(pkg.dependencies ?? {})) queue.push({ fromDir: dir, name: dep })
    for (const dep of Object.keys(pkg.optionalDependencies ?? {})) queue.push({ fromDir: dir, name: dep })
    for (const dep of Object.keys(pkg.peerDependencies ?? {})) queue.push({ fromDir: dir, name: dep })
  }
  return { dirs, unresolved }
}

/**
 * Top-level packages nothing reaches from the runtime's own package.json.
 * @returns {{ names: string[], dirs: Map<string, string> }} the package names and their dirs.
 */
export function unreachableTopLevelPackages(root) {
  const nodeModules = path.join(root, 'node_modules')
  const { dirs } = reachablePackageDirs(root)
  const unreachable = []
  const byName = new Map()
  for (const name of topLevelPackages(nodeModules)) {
    const dir = path.join(nodeModules, ...name.split('/'))
    if (dirs.has(dir)) continue
    unreachable.push(name)
    byName.set(name, dir)
  }
  return { names: unreachable, dirs: byName }
}

/**
 * Names a required entry cannot resolve: the dependencies and required peers of `entryNames`,
 * transitively, that are absent from the tree.
 * @returns {{ name: string, from: string }[]} one row per unresolved name, first place it was asked.
 */
export function missingRequiredModules(root, entryNames) {
  const missing = new Map()
  const seen = new Set()
  const queue = []
  for (const name of entryNames) queue.push({ fromDir: root, name })
  while (queue.length > 0) {
    const { fromDir, name } = queue.pop()
    const dir = resolvePackageDir(fromDir, name)
    if (dir === null) {
      const key = `${path.relative(root, fromDir) || '.'} -> ${name}`
      if (!missing.has(key)) missing.set(key, { from: fromDir, name })
      continue
    }
    if (seen.has(dir)) continue
    seen.add(dir)
    const pkg = readManifest(dir)
    if (pkg === null) continue
    for (const dep of requiredDeps(pkg)) queue.push({ fromDir: dir, name: dep })
  }
  return [...missing.values()]
}
