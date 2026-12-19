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

    /// <summary>All the page scripts, in order.</summary>
    public static string InitScript => DesktopMarkerScript + "\n" + HideOfficialEntriesScript + "\n" + FrameScript;
}
