namespace LinkBotsCs;

/// <summary>
/// Scripts the shell puts into every page before DSH's own scripts run (WebView2
/// <c>AddScriptToExecuteOnDocumentCreatedAsync</c>). They bring over what the Electron shell's
/// preload.cjs does.
/// </summary>
public static class PageInjection
{
    /// <summary>
    /// DSH's "this is a desktop shell" marker: the web frontend checks only for the presence of
    /// <c>dshDesktop</c> to drop the web welcome notice and the automatic API-key onboarding.
    /// Without a <c>protocolVersion</c> the optional desktop bridges stay undefined and the web
    /// behaviour is kept (same as the Electron preload: <c>contextBridge.exposeInMainWorld('dshDesktop', {})</c>).
    /// </summary>
    public const string DesktopMarkerScript = "try { if (!('dshDesktop' in window)) window.dshDesktop = {}; } catch {}";

    /// <summary>
    /// Hide DeepSeek's own entries in the sidebar account menu: "Sign in / 登录" (user icon) and
    /// "Feedback / 意见反馈" (paper-plane icon); "Settings / 设置" stays. The menu items are created
    /// each time the menu opens, so a persistent stylesheet keyed on the menu primitive's stable
    /// role + icon attributes is used (same selectors as the Electron preload).
    /// </summary>
    public const string HideOfficialEntriesScript = """
        (() => {
          const css = '[role="menu"] button[role="menuitem"]:has(svg[data-icon="dsw-icon-user-outline-medium"]),'
            + '[role="menu"] button[role="menuitem"]:has(svg[data-icon="dsw-icon-paper-plane-outline-medium"])'
            + '{display:none !important}';
          const add = () => {
            try {
              const root = document.head || document.documentElement;
              if (!root) return false;
              if (document.querySelector('style[data-linkbot-hide-official]')) return true;
              const style = document.createElement('style');
              style.setAttribute('data-linkbot-hide-official', '');
              style.textContent = css;
              root.appendChild(style);
              return true;
            } catch { return false; }
          };
          if (document.readyState === 'loading') document.addEventListener('DOMContentLoaded', add, { once: true });
          add();
        })();
        """;

    /// <summary>
    /// The frameless window frame, the way the Electron preload does it on Windows: mark the
    /// document so DSH's own layout reserves the 40px caption row (data-windows-titlebar), then add
    /// the minimize/maximize/close buttons at its right end (the browser has no titleBarOverlay)
    /// and report a drag on the band. The clicks arrive as web messages in MainForm.
    /// </summary>
    public const string FrameScript = """
        (() => {
          if (location.hostname === 'linkbotcs.boot') return; // the boot page has BootChromeScript
          const HEIGHT = 40;
          const mark = () => {
            const root = document.documentElement;
            if (!root) return false;
            root.setAttribute('data-windows-titlebar', '');
            root.style.setProperty('--dsh-windows-titlebar-height', HEIGHT + 'px');
            return true;
          };
          if (!mark()) {
            const observer = new MutationObserver(() => { if (mark()) observer.disconnect(); });
            observer.observe(document, { childList: true });
          }
          const post = (act) => { try { window.chrome.webview.postMessage(JSON.stringify({ source: 'linkbot-cs-caption', act })); } catch {} };
          const isControl = (el) => !!(el && el.closest && el.closest('button, a, input, select, textarea, [role="button"], [contenteditable]'));
          const add = () => {
            if (!document.body || document.getElementById('linkbot-cs-caption')) return;
            const style = document.createElement('style');
            style.setAttribute('data-linkbot-cs-caption', '');
            style.textContent = '#linkbot-cs-caption{position:fixed;top:0;right:0;height:40px;display:flex;z-index:2147483647;}'
              + '#linkbot-cs-caption button{width:46px;height:40px;border:0;margin:0;padding:0;background:transparent;'
              + 'color:var(--dsw-alias-label-primary,#5a5a5a);font:16px/1 "Segoe UI",sans-serif;cursor:default;}'
              + '#linkbot-cs-caption button:hover{background:rgba(128,128,128,.18);}'
              + '#linkbot-cs-caption button[data-act="close"]:hover{background:#e81123;color:#fff;}';
            (document.head || document.documentElement).appendChild(style);
            const box = document.createElement('div');
            box.id = 'linkbot-cs-caption';
            box.innerHTML = '<button data-act="min" title="最小化">&#x2212;</button>'
              + '<button data-act="max" title="最大化">&#x25A1;</button>'
              + '<button data-act="close" title="关闭">&#x2715;</button>';
            box.addEventListener('click', (e) => {
              const b = e.target.closest && e.target.closest('button[data-act]');
              if (b) post(b.getAttribute('data-act'));
            });
            document.body.appendChild(box);
          };
          if (document.readyState === 'loading') document.addEventListener('DOMContentLoaded', add, { once: true });
          add();
          document.addEventListener('mousedown', (e) => {
            if (e.button !== 0 || e.clientY > HEIGHT) return;
            if (isControl(e.target)) return;
            post('drag');
          });
          document.addEventListener('dblclick', (e) => {
            if (e.clientY > HEIGHT || isControl(e.target)) return;
            post('max');
          });
        })();
        """;

    /// <summary>
    /// The boot page's bridge: the Electron shell exposes <c>window.linkbot</c> from its preload.
    /// <c>onStatus(listener)</c> receives <c>{text}</c> progress lines and <c>{error}</c> failures,
    /// <c>retry()</c> starts the Host again, <c>openPath('logs'|'data')</c> opens a folder. Here the
    /// page's chrome.webview postMessage pair carries the same calls; MainForm answers them.
    /// A payload carrying a <c>source</c> is a shell message for the shell's own boot chrome (the
    /// DSH kernel line, BootChromeScript) and is not passed on to the page's listeners.
    /// </summary>
    public const string BootBridgeScript = """
        (() => {
          const listeners = [];
          try {
            window.chrome.webview.addEventListener('message', (event) => {
              let payload = event.data;
              if (typeof payload === 'string') { try { payload = JSON.parse(payload); } catch { return; } }
              if (payload && typeof payload === 'object' && payload.source) return;
              for (const listener of listeners.slice()) { try { listener(payload); } catch {} }
            });
          } catch {}
          const post = (message) => { try { window.chrome.webview.postMessage(JSON.stringify(message)); } catch {} };
          window.linkbot = {
            onStatus(listener) {
              listeners.push(listener);
              return () => { const i = listeners.indexOf(listener); if (i >= 0) listeners.splice(i, 1); };
            },
            retry() { post({ source: 'linkbot-cs-boot', cmd: 'retry' }); return Promise.resolve(); },
            openPath(what) { post({ source: 'linkbot-cs-boot', cmd: 'openPath', what }); return Promise.resolve(); },
          };
        })();
        """;

    /// <summary>
    /// The window's caption buttons and drag strip over the boot page. The Electron shell gets
    /// them from its native titleBarOverlay; here they are HTML like FrameScript's, but the boot
    /// page's CSP (style-src 'self') blocks an injected &lt;style&gt;, so the rules come from the
    /// same-origin boot-chrome.css this script links.
    /// The DSH kernel line under the progress line is added here too: the boot page itself is the
    /// Electron shell's, copied verbatim, so the shell adds its own element beside #status and fills
    /// it from the <c>{kernel}</c> message MainForm posts once it knows the runtime's version.
    /// </summary>
    public const string BootChromeScript = """
        (() => {
          if (location.hostname !== 'linkbotcs.boot') return;
          const post = (act) => { try { window.chrome.webview.postMessage(JSON.stringify({ source: 'linkbot-cs-caption', act })); } catch {} };
          const isControl = (el) => !!(el && el.closest && el.closest('button, a, input, select, textarea, [role="button"], [contenteditable]'));
          let kernel = '';
          const showKernel = () => {
            const status = document.getElementById('status');
            if (!status || !status.parentNode) return false;
            let line = document.getElementById('linkbot-cs-kernel');
            if (!line) {
              line = document.createElement('p');
              line.id = 'linkbot-cs-kernel';
              line.className = 'kernel';
              status.parentNode.insertBefore(line, status.nextSibling);
            }
            line.textContent = kernel;
            line.hidden = !kernel;
            return true;
          };
          try {
            window.chrome.webview.addEventListener('message', (event) => {
              let payload = event.data;
              if (typeof payload === 'string') { try { payload = JSON.parse(payload); } catch { return; } }
              if (!payload || payload.source !== 'linkbot-cs-kernel' || typeof payload.kernel !== 'string') return;
              kernel = payload.kernel;
              showKernel();
            });
          } catch {}
          const add = () => {
            if (!document.body || document.getElementById('linkbot-cs-caption')) return;
            const link = document.createElement('link');
            link.rel = 'stylesheet';
            link.href = '/boot-chrome.css';
            document.head.appendChild(link);
            const box = document.createElement('div');
            box.id = 'linkbot-cs-caption';
            box.innerHTML = '<button data-act="min" title="最小化">&#x2212;</button>'
              + '<button data-act="max" title="最大化">&#x25A1;</button>'
              + '<button data-act="close" title="关闭">&#x2715;</button>';
            box.addEventListener('click', (e) => {
              const b = e.target.closest && e.target.closest('button[data-act]');
              if (b) post(b.getAttribute('data-act'));
            });
            document.body.appendChild(box);
            if (kernel) showKernel();
          };
          if (document.readyState === 'loading') document.addEventListener('DOMContentLoaded', add, { once: true });
          add();
          document.addEventListener('mousedown', (e) => {
            if (e.button !== 0 || e.clientY > 40) return;
            if (isControl(e.target)) return;
            post('drag');
          });
          document.addEventListener('dblclick', (e) => {
            if (e.clientY > 40 || isControl(e.target)) return;
            post('max');
          });
        })();
        """;

    /// <summary>
    /// The page should open on the Bots view (dsh-bots #118): its client enters the view once when
    /// the layout service comes up, but if that one try runs before the Bots main panel is registered
    /// it throws and is only retried on a later panel change — so the page can stay on the default
    /// home. If the Bots entry is in the sidebar and no panel is shown after a short grace period,
    /// click that entry once, the same click the person would make. A page that already shows a
    /// panel, a person already using the page, or a profile without Bots is left alone.
    /// </summary>
    public const string BotsStartupScript = """
        (() => {
          if (location.hostname === 'linkbotcs.boot') return;
          const GRACE_MS = 1500;
          const TIMEOUT_MS = 60000;
          const startedAt = Date.now();
          let seenAt = 0;
          let done = false;
          const cancel = () => { done = true; };
          document.addEventListener('pointerdown', cancel, { capture: true, once: true });
          document.addEventListener('keydown', cancel, { capture: true, once: true });
          const tick = () => {
            if (done) return;
            if (Date.now() - startedAt > TIMEOUT_MS) { done = true; return; }
            if (document.querySelector('[data-global-panel]')) { done = true; return; }
            const nav = document.querySelector('button[aria-label="Bots"]');
            if (!nav) { setTimeout(tick, 250); return; }
            if (seenAt === 0) { seenAt = Date.now(); setTimeout(tick, 250); return; }
            if (Date.now() - seenAt < GRACE_MS) { setTimeout(tick, 250); return; }
            done = true;
            try { nav.click(); } catch {}
          };
          setTimeout(tick, 0);
        })();
        """;

    /// <summary>All the page scripts, in order.</summary>
    public static string InitScript => DesktopMarkerScript + "\n" + HideOfficialEntriesScript + "\n" + FrameScript + "\n" + BootBridgeScript + "\n" + BootChromeScript + "\n" + BotsStartupScript;
}
