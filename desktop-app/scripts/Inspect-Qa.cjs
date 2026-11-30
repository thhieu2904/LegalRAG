// Read-only metadata from the app's explicitly enabled QA WebView2 CDP ports.
// No input values, transcript, cookies, storage, requests or credentials are read.
const fs = require('node:fs');
const path = require('node:path');
const basePort = Number(process.argv[2] || 9227);
const expression = `JSON.stringify({
  origin: location.origin,
  routeKind: location.pathname.startsWith('/forms/') ? 'forms' : location.pathname === '/chat' ? 'chat' : 'public',
  desktopLayout: Boolean(document.querySelector('[data-desktop="true"]')),
  publicNavigationCount: document.querySelectorAll('nav[aria-label="Chức năng chính"]').length,
  headerCount: document.querySelectorAll('header').length,
  footerCount: document.querySelectorAll('footer').length,
  procedureCardCount: document.querySelectorAll('a.service-card').length,
  speechRecognition: typeof (window.SpeechRecognition || window.webkitSpeechRecognition),
  cameraApi: typeof navigator.mediaDevices?.getUserMedia,
  secureContext: window.isSecureContext,
  nativeMessaging: typeof window.chrome?.webview?.postMessage
})`;
async function inspectTarget(target) {
  return new Promise((resolve, reject) => {
    const socket = new WebSocket(target.webSocketDebuggerUrl);
    const timeout = setTimeout(() => { socket.close(); reject(new Error('CDP timeout')); }, 5000);
    socket.addEventListener('open', () => socket.send(JSON.stringify({ id: 1, method: 'Runtime.evaluate',
      params: { expression, returnByValue: true } })));
    socket.addEventListener('message', (event) => {
      const message = JSON.parse(event.data);
      if (message.id !== 1) return;
      clearTimeout(timeout); socket.close();
      if (message.error || message.result?.exceptionDetails) reject(new Error('DOM inspection failed'));
      else resolve(JSON.parse(message.result.result.value));
    });
    socket.addEventListener('error', () => { clearTimeout(timeout); reject(new Error('CDP connection failed')); });
  });
}
(async () => {
  const results = [];
  for (let offset = 0; offset < 3; offset++) {
    const response = await fetch(`http://127.0.0.1:${basePort + offset}/json/list`, { signal: AbortSignal.timeout(5000) });
    const targets = (await response.json()).filter(target => target.type === 'page');
    for (const target of targets) results.push({ environment: ['internal', 'portal', 'dvc'][offset], ...await inspectTarget(target) });
  }
  const output = path.resolve(__dirname, '../artifacts/qa/dom-inspection.json');
  fs.mkdirSync(path.dirname(output), { recursive: true });
  fs.writeFileSync(output, JSON.stringify(results, null, 2));
  console.log(JSON.stringify(results, null, 2));
})().catch(error => { console.error(error.message); process.exitCode = 1; });
