using System.Text.Json;

namespace HccLongPhu;

internal static class DesktopModeScript
{
    // Apply desktop defaults and styling only to the configured loopback origin.
    public static string Build(AppConfig config, string? savedVoiceSettings = null)
    {
        var origin = JsonSerializer.Serialize(config.ChatOrigin.GetLeftPart(UriPartial.Authority));
        var savedVoice = JsonSerializer.Serialize(savedVoiceSettings);
        return "(() => { const expectedOrigin = " + origin + "; const savedVoice = " + savedVoice + ";" + """
          if (location.origin !== expectedOrigin || window.top !== window) return;
          // The idle screen clears this profile between citizens; keep the kiosk's voice choice.
          try {
            if (savedVoice !== null && localStorage.getItem('voiceSettings') === null) localStorage.setItem('voiceSettings', savedVoice);
          } catch {
            // Storage can be unavailable.
          }
          const key = 'hcc.desktop-mode';
          const requested = new URLSearchParams(location.search).get('desktop');
          if (requested === '1') sessionStorage.setItem(key, '1');
          if (requested === '0') sessionStorage.removeItem(key);
          if (sessionStorage.getItem(key) !== '1') return;

          // The chat page reads voiceSettings at mount. Set the default before it loads.
          if (location.pathname === '/chat') {
            try {
              const voiceKey = 'voiceSettings';
              let settings;
              try {
                settings = JSON.parse(localStorage.getItem(voiceKey) ?? '{}');
              } catch {
                settings = {};
              }
              if (!settings || typeof settings !== 'object' || Array.isArray(settings)) {
                settings = {};
              }
              if (typeof settings.ttsEnabled !== 'boolean') {
                localStorage.setItem(voiceKey, JSON.stringify({ ...settings, ttsEnabled: true }));
              }
            } catch {
              // Storage can be unavailable. The desktop layout still needs to load.
            }
          }

          const css = `
            [class*="MainLayout-module__mainLayout___"] {height:100dvh;min-height:0;overflow:hidden;}
            [class*="MainLayout-module__mainLayout___"] > header,
            [class*="MainLayout-module__mainLayout___"] > footer {display:none !important;}
            [class*="MainLayout-module__content___"] {min-height:0;overflow:auto;background:#f6f7fa;}
            [class*="ChatPage-module__chatPage___"] {max-width:1240px;padding:0;background:#f6f7fa;}
            [class*="ChatPage-module__chatPage___"]::before {display:none;}
            [class*="ChatInput-module__chatInput___"] {border-top:0;background:transparent;padding:16px 28px 24px;}
            [class*="ChatInput-module__inputArea___"] {
              background:white;border-width:1px;border-radius:18px;padding:20px;
              box-shadow:0 6px 28px rgb(30 40 70 / 5%);
            }
          `;
          function apply() {
            // This app-only rule also applies when the frontend provides its own desktop layout.
            const chat = location.pathname === '/chat';
            const referenceStyle = document.getElementById('hcc-reference-style');
            if (chat && !referenceStyle) {
              const style = document.createElement('style');
              style.id = 'hcc-reference-style';
              style.textContent = '[class*="SourceList-module__sourceCard___"] button[title="Tải văn bản PDF"] {display:none !important;}';
              document.head.append(style);
            } else if (!chat) {
              referenceStyle?.remove();
            }

            const root = document.querySelector('[class*="MainLayout-module__mainLayout___"]');
            if (!root || root.dataset.desktop === 'true' && root.dataset.hccCompat !== 'true') return;
            if (!chat && !location.pathname.startsWith('/forms/')) {
              document.querySelector('#hcc-desktop-compat')?.remove(); return;
            }
            if (!document.querySelector('#hcc-desktop-compat')) {
              const style=document.createElement('style');style.id='hcc-desktop-compat';style.textContent=css;
              (document.head||document.documentElement).append(style);
            }
            root.dataset.desktop='true';root.dataset.hccCompat='true';
          }
          document.addEventListener('DOMContentLoaded', () => {
            apply();new MutationObserver(apply).observe(document.documentElement,{childList:true,subtree:true});
          },{once:true});
        })();
        """;
    }
}
