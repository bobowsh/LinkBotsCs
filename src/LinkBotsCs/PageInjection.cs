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

    /// <summary>All the page scripts, in order.</summary>
    public static string InitScript => DesktopMarkerScript + "\n" + HideOfficialEntriesScript;
}
