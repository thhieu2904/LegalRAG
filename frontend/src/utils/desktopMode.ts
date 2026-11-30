// Explicit opt-in for the native app. sessionStorage belongs to this WebView/tab,
// so SPA navigation and a reload of /forms retain the mode without changing routes.
const desktopSessionKey = 'hcc.desktop-mode';
let inMemoryDesktop = false;

export function isDesktopMode(search: string): boolean {
  const value = new URLSearchParams(search).get('desktop');
  if (value === '1' || value === '0') {
    inMemoryDesktop = value === '1';
    try {
      if (inMemoryDesktop) sessionStorage.setItem(desktopSessionKey, '1');
      else sessionStorage.removeItem(desktopSessionKey);
    } catch { /* Session-only fallback when browser storage is unavailable. */ }
    return inMemoryDesktop;
  }
  try { return sessionStorage.getItem(desktopSessionKey) === '1' || inMemoryDesktop; }
  catch { return inMemoryDesktop; }
}
