// The patches LinkBots (the Electron shell) applies to its dsh-runtime, re-applied to the runtime
// LinkBotsCs ships. Copied from D:\LinkBots\backup\dsh-rail-patch-20261218-2225\
// (patch-dsh-rail.mjs then patch-dsh-rail-hide-whale.mjs) with the runtime root passed in.
//
// What: in Windows-titlebar mode DSH collapses the sidebar to width 0 and drops the 56px icon rail
// (and shows the whale brand mark). LinkBots' users asked for the browser-like rail; the patch
// keeps a 56px collapsed rail, hides the whale mark, and gives the collapsed icons the rail size.
//
// Usage: node scripts/patch-dsh-runtime.mjs <runtimeDir>
import { readFileSync, writeFileSync } from 'node:fs'
import path from 'node:path'

const runtimeDir = process.argv[2]
if (!runtimeDir) {
  console.error('usage: node scripts/patch-dsh-runtime.mjs <runtimeDir>')
  process.exit(2)
}
const root = path.join(runtimeDir, 'node_modules', '@deepseek-ai')
const layoutLib = path.join(root, 'dsh-client-ui-layout', 'lib', 'client.js')
const layoutSrc = path.join(root, 'dsh-client-ui-layout', 'src', 'client', 'AppFrame.tsx')
const sideLib = path.join(root, 'dsh-client-ui-sidebar', 'lib', 'client.js')
const sideCss = path.join(root, 'dsh-client-ui-sidebar', 'src', 'client', 'SidebarRoot.module.css')
const sideTsx = path.join(root, 'dsh-client-ui-sidebar', 'src', 'client', 'SidebarRoot.tsx')

let failed = 0
function sub(text, from, to, label, expect = 1) {
  const n = text.split(from).length - 1
  if (n !== expect) { console.error(`[MISS] ${label}: expected ${expect}, got ${n}`); failed += 1; return text }
  console.log(`[ok] ${label} x${n}`)
  return text.split(from).join(to)
}

// The source runtime (D:\LinkBots\app\resources\dsh-runtime) may already carry the LinkBots rail
// patch; the rail block is skipped then (still idempotent against a re-run).
const alreadyRailPatched = readFileSync(layoutLib, 'utf8').includes('const collapsedWidth=drawer||darwin?0:56;')
if (alreadyRailPatched) console.log('[skip] rail patch already applied')

if (!alreadyRailPatched) {
// ---------- layout: keep the rail width on Windows titlebar ----------
{
  let s = readFileSync(layoutLib, 'utf8')
  s = sub(s, 'const collapsedWidth=drawer||darwin||windowsTitlebar?0:56;', 'const collapsedWidth=drawer||darwin?0:56;', 'layout lib collapsedWidth')
  writeFileSync(layoutLib, s)

  let t = readFileSync(layoutSrc, 'utf8')
  t = sub(t, 'const collapsedWidth = drawer || darwin || windowsTitlebar ? 0 : SIDEBAR_COLLAPSED', 'const collapsedWidth = drawer || darwin ? 0 : SIDEBAR_COLLAPSED', 'layout src collapsedWidth')
  writeFileSync(layoutSrc, t)
}

// ---------- sidebar compiled css: drop the "windows collapsed = no rail" overrides ----------
{
  let s = readFileSync(sideLib, 'utf8')
  const dels = [
    ['[data-windows-titlebar] .hHd-Xa_root.hHd-Xa_collapsed .hHd-Xa_logoRow{height:0}', '', 'lib css: collapsed logoRow height 0'],
    ['[data-windows-titlebar] .hHd-Xa_root.hHd-Xa_collapsed{padding:0}', '', 'lib css: collapsed padding 0'],
    ['[data-windows-titlebar] .hHd-Xa_collapsed .hHd-Xa_panelList,[data-windows-titlebar] .hHd-Xa_collapsed .hHd-Xa_regionArea,[data-windows-titlebar] .hHd-Xa_collapsed .hHd-Xa_footArea{display:none}', '', 'lib css: collapsed display none'],
    ['[data-windows-titlebar] .hHd-Xa_collapsed .hHd-Xa_newSession{top:calc((var(--dsh-windows-titlebar-height) - 28px) / 2);z-index:30;-webkit-app-region:no-drag;border:none;margin:0;padding:0;position:fixed;left:48px}', '', 'lib css: collapsed newSession fixed'],
    ['[data-windows-titlebar] .hHd-Xa_collapsed .hHd-Xa_toggle,[data-windows-titlebar] .hHd-Xa_collapsed .hHd-Xa_newSession{border-radius:var(--dsw-radius-sm);width:28px;height:28px;color:var(--dsw-alias-label-secondary)}', '', 'lib css: collapsed 28px buttons'],
  ]
  for (const [from, to, label] of dels) s = sub(s, from, to, label)

  const anchor = '[data-windows-titlebar] .hHd-Xa_collapsed .hHd-Xa_toggle .hHd-Xa_panelIcon{display:inline}'
  const rail = '[data-windows-titlebar] .hHd-Xa_root.hHd-Xa_collapsed .hHd-Xa_logoRow{height:36px;margin:0 0 12px;padding:0;justify-content:flex-start;overflow:visible}'
    + '[data-windows-titlebar] .hHd-Xa_root.hHd-Xa_collapsed .hHd-Xa_toggle{position:static;left:auto;top:auto;z-index:auto}'
  s = sub(s, anchor, anchor + rail, 'lib css: append rail overrides')

  // rail mark shows in the collapsed rail on Windows too; collapsed icons take the rail size (18)
  s = sub(s, '!wide&&!windowsTitlebar&&(0,react_jsx_runtime.jsx)(`span`,{className:SidebarRoot_module_css_default.railMark', '!wide&&(0,react_jsx_runtime.jsx)(`span`,{className:SidebarRoot_module_css_default.railMark', 'lib jsx: railMark on windows')
  s = sub(s, 'className:SidebarRoot_module_css_default.panelIcon,size:wide||windowsTitlebar?16:18', 'className:SidebarRoot_module_css_default.panelIcon,size:wide?16:18', 'lib jsx: toggle icon size')
  s = sub(s, 'IconNewChatOutlineRegular,{size:windowsTitlebar?16:18}', 'IconNewChatOutlineRegular,{size:wide?16:18}', 'lib jsx: newSession icon size')
  writeFileSync(sideLib, s)
}

// ---------- sidebar source css / tsx (consistency; not loaded at runtime) ----------
{
  let s = readFileSync(sideCss, 'utf8')
  const dels = [
    [':global([data-windows-titlebar]) .root.collapsed .logoRow {\n  height: 0;\n}\n\n', '', 'src css: collapsed logoRow height 0'],
    [':global([data-windows-titlebar]) .root.collapsed {\n  padding: 0;\n}\n\n', '', 'src css: collapsed padding 0'],
    [':global([data-windows-titlebar]) .collapsed .panelList,\n:global([data-windows-titlebar]) .collapsed .regionArea,\n:global([data-windows-titlebar]) .collapsed .footArea {\n  display: none;\n}\n\n', '', 'src css: collapsed display none'],
    [':global([data-windows-titlebar]) .collapsed .newSession {\n  position: fixed;\n  top: calc((var(--dsh-windows-titlebar-height) - 28px) / 2);\n  left: 48px;\n  margin: 0;\n  padding: 0;\n  border: none;\n  z-index: 30;\n  -webkit-app-region: no-drag;\n}\n\n', '', 'src css: collapsed newSession fixed'],
    [':global([data-windows-titlebar]) .collapsed .toggle,\n:global([data-windows-titlebar]) .collapsed .newSession {\n  width: 28px;\n  height: 28px;\n  border-radius: var(--dsw-radius-sm);\n  color: var(--dsw-alias-label-secondary);\n}\n\n', '', 'src css: collapsed 28px buttons'],
  ]
  for (const [from, to, label] of dels) s = sub(s, from, to, label)
  const anchor = ':global([data-windows-titlebar]) .collapsed .toggle .panelIcon {\n  display: inline;\n}\n'
  const rail = '\n/* Patched: a collapsed sidebar keeps the 56px rail on Windows titlebar too (like the browser). */\n'
    + ':global([data-windows-titlebar]) .root.collapsed .logoRow {\n  height: 36px;\n  margin: 0 0 12px;\n  padding: 0;\n  justify-content: flex-start;\n  overflow: visible;\n}\n\n'
    + ':global([data-windows-titlebar]) .root.collapsed .toggle {\n  position: static;\n  left: auto;\n  top: auto;\n  z-index: auto;\n}\n'
  s = sub(s, anchor, anchor + rail, 'src css: append rail overrides')
  writeFileSync(sideCss, s)

  let t = readFileSync(sideTsx, 'utf8')
  t = sub(t, '{!wide && !windowsTitlebar && (', '{!wide && (', 'src tsx: railMark on windows')
  t = sub(t, 'size={wide || windowsTitlebar ? 16 : 18}', 'size={wide ? 16 : 18}', 'src tsx: toggle icon size')
  t = sub(t, 'size={windowsTitlebar ? 16 : 18}', 'size={wide ? 16 : 18}', 'src tsx: newSession icon size')
  writeFileSync(sideTsx, t)
}

// ---------- hide the whale brand mark in the collapsed rail (user asked) ----------
{
  const from = 'children:[!wide&&(0,react_jsx_runtime.jsx)(`span`,{className:SidebarRoot_module_css_default.railMark'
  const to = 'children:[!wide&&!windowsTitlebar&&(0,react_jsx_runtime.jsx)(`span`,{className:SidebarRoot_module_css_default.railMark'
  let s = readFileSync(sideLib, 'utf8')
  if (s.split(from).length - 1 !== 1) { console.error('[MISS] whale lib: railMark'); failed += 1 }
  else writeFileSync(sideLib, s.split(from).join(to))

  const from2 = '{!wide && (\n          <span className={css.railMark} aria-hidden="true">'
  const to2 = '{!wide && !windowsTitlebar && (\n          <span className={css.railMark} aria-hidden="true">'
  let t = readFileSync(sideTsx, 'utf8')
  if (t.split(from2).length - 1 !== 1) { console.error('[MISS] whale tsx: railMark'); failed += 1 }
  else writeFileSync(sideTsx, t.split(from2).join(to2))
}
}

// ---------- LinkBotsCs: the pruned runtime has no LibreOffice; turn DSH's Office rows off ----------
{
  const p = path.join(root, 'dsh-web-app', 'cordis.patch.yml')
  let s = readFileSync(p, 'utf8')
  const marker = '# LinkBotsCs: the LibreOffice engine is pruned from this runtime; disable the DSH office kit'
  if (!s.includes(marker)) {
    s += '\n' + marker + '\n# and its office skill (Office files go through officecli here).\n- id: office-kit\n  disabled: true\n\n- id: skill-office\n  disabled: true\n'
    writeFileSync(p, s)
    console.log('[ok] disabled office-kit and skill-office rows')
  }
}

if (failed > 0) { console.error(`FAILED: ${failed} replacement(s) did not apply`); process.exit(1) }
console.log('patch-dsh-runtime: applied')
