import { loadDefaults, readConfig } from './config.js';
import { IdleScreen } from './board.js';

const $ = selector => document.querySelector(selector);
const defaults = await loadDefaults();
let config = readConfig(defaults);
const fast = new URLSearchParams(location.search).get('nhanh') === '1';
const shell = $('#kiosk');
const dialog = $('#idle-dialog');
const tabs = [...document.querySelectorAll('[data-tab]')];
let currentTab = 'portal';
let state = 'initial';
let idleTimer;
let countdownTimer;
let countdownDeadline;
let lastFocus;

const icons = {
  file: '<path d="M14 2H6a2 2 0 0 0-2 2v16a2 2 0 0 0 2 2h12a2 2 0 0 0 2-2V8z"/><path d="M14 2v6h6M8 13h8m-8 4h8"/>',
  globe: '<circle cx="12" cy="12" r="10"/><path d="M2 12h20M12 2a16 16 0 0 1 0 20 16 16 0 0 1 0-20Z"/>',
  chat: '<path d="M21 11.5a9 9 0 0 1-9.5 9 10 10 0 0 1-4-.9L3 21l1.4-4.5A9 9 0 1 1 21 11.5Z"/><path d="M8 11h8m-8 4h5"/>',
  search: '<circle cx="10.5" cy="10.5" r="7"/><path d="m16 16 5 5"/>',
  back: '<path d="m12 5-7 7 7 7M5 12h14"/>',
  home: '<path d="m3 10 9-7 9 7v10h-6v-6H9v6H3Z"/>',
  refresh: '<path d="M20 7v5h-5M4 17v-5h5M5 8a8 8 0 0 1 14-2l1 6M4 12l1 6a8 8 0 0 0 14-2"/>',
  screen: '<rect x="3" y="4" width="18" height="13" rx="2"/><path d="M8 21h8m-4-4v4"/>',
  clock: '<circle cx="12" cy="12" r="9"/><path d="M12 7v5l3 2"/>',
  send: '<path d="m22 2-7 20-4-9-9-4 20-7ZM22 2 11 13"/>',
};
document.querySelectorAll('[data-icon]').forEach(el => {
  el.innerHTML = `<svg viewBox="0 0 24 24" fill="none" stroke="currentColor" stroke-width="1.8" stroke-linecap="round" stroke-linejoin="round" aria-hidden="true">${icons[el.dataset.icon]}</svg>`;
});

const board = new IdleScreen($('#sleep-board'), () => {
  shell.inert = false;
  selectTab('portal');
  shell.focus({ preventScroll: true });
  state = 'active';
  trackActivity();
});

function selectTab(name) {
  currentTab = name;
  tabs.forEach(tab => {
    const selected = tab.dataset.tab === name;
    tab.setAttribute('aria-selected', String(selected));
    $(`#panel-${tab.dataset.tab}`).hidden = !selected;
  });
}

function resetPortal() {
  const iframe = document.createElement('iframe');
  iframe.title = 'Văn bản thường gặp';
  iframe.id = 'portal-frame';
  iframe.src = './portal/?desktop=1';
  iframe.addEventListener('load', () => {
    const doc = iframe.contentDocument;
    if (!doc) return;
    attachActivity(doc);
    // Match the Windows app: procedure links open in the DVC tab of this demo.
    doc.addEventListener('click', event => {
      const link = event.target.closest('a.service-card');
      if (!link || state !== 'active') return;
      event.preventDefault();
      $('#dvc-title').textContent = link.querySelector('.card-title')?.textContent ?? 'Thông tin thủ tục hành chính';
      selectTab('dvc');
    }, true);
  });
  $('#panel-portal').replaceChildren(iframe);
}

function message(role, text) {
  const row = document.createElement('div');
  row.className = `message ${role}`;
  const avatar = document.createElement('span');
  avatar.className = 'message-avatar';
  avatar.textContent = role === 'assistant' ? 'AI' : 'Bạn';
  const bubble = document.createElement('div');
  const label = document.createElement('strong');
  label.textContent = role === 'assistant' ? 'Trợ lý Pháp luật AI' : 'Bạn';
  const content = document.createElement('p');
  content.textContent = text;
  bubble.append(label, content);
  row.append(avatar, bubble);
  $('#messages').append(row);
}

function resetChat() {
  $('#messages').replaceChildren();
  message('assistant', 'Xin chào! Tôi có thể hỗ trợ bạn tìm hiểu thông tin về các thủ tục hành chính. Bạn cần hỗ trợ thủ tục nào?');
  message('user', 'Tôi muốn tìm hiểu về thủ tục hộ tịch.');
  message('assistant', 'Bạn có thể tra cứu các thủ tục hộ tịch thường gặp tại tab Văn bản thường gặp. Hãy cho tôi biết thủ tục bạn đang quan tâm.');
  $('#chat-form').reset();
  $('#messages').scrollTop = 0;
}

function resetSession() {
  resetPortal();
  resetChat();
  $('#dvc-query').value = '';
  $('#dvc-title').textContent = 'Tìm kiếm thủ tục hành chính';
  $('#lookup-form').reset();
  $('#lookup-result').hidden = true;
  selectTab('portal');
}

function trackActivity() {
  if (state !== 'active') return;
  clearTimeout(idleTimer);
  idleTimer = setTimeout(showPrompt, fast ? 15000 : config.idleMinutes * 60000);
}

function attachActivity(target) {
  for (const type of ['pointerdown', 'pointermove', 'touchstart', 'touchmove', 'keydown', 'keyup', 'wheel', 'scroll', 'input']) {
    target.addEventListener(type, trackActivity, { capture: true, passive: true });
  }
}

function showPrompt() {
  if (state === 'prompt' || state === 'sleep') return;
  clearTimeout(idleTimer);
  lastFocus = document.activeElement;
  state = 'prompt';
  countdownDeadline = Date.now() + (fast ? 5 : config.countdownSeconds) * 1000;
  const update = () => {
    const remaining = Math.max(0, Math.ceil((countdownDeadline - Date.now()) / 1000));
    $('#countdown').textContent = remaining;
    if (remaining === 0) endSession();
  };
  dialog.showModal();
  update();
  countdownTimer = setInterval(update, 100);
}

function endSession() {
  clearInterval(countdownTimer);
  clearTimeout(idleTimer);
  if (dialog.open) dialog.close();
  state = 'sleep';
  resetSession();
  config = readConfig(defaults);
  shell.inert = true;
  board.show(config);
}

$('#continue').addEventListener('click', () => {
  clearInterval(countdownTimer);
  dialog.close();
  state = 'active';
  lastFocus?.focus({ preventScroll: true });
  trackActivity();
});
$('#end').addEventListener('click', endSession);
dialog.addEventListener('cancel', event => event.preventDefault());
$('#sleep-now').addEventListener('click', endSession);
tabs.forEach(tab => tab.addEventListener('click', () => selectTab(tab.dataset.tab)));
$('#home').addEventListener('click', () => selectTab('portal'));
$('#back').addEventListener('click', () => selectTab('portal'));
$('#reload').addEventListener('click', () => {
  if (currentTab === 'portal') resetPortal();
  if (currentTab === 'chat') resetChat();
  if (currentTab === 'lookup') { $('#lookup-form').reset(); $('#lookup-result').hidden = true; }
  if (currentTab === 'dvc') { $('#dvc-query').value = ''; $('#dvc-title').textContent = 'Tìm kiếm thủ tục hành chính'; }
});
$('#chat-form').addEventListener('submit', event => {
  event.preventDefault();
  const value = $('#chat-input').value.trim();
  if (!value) return;
  message('user', value);
  message('assistant', 'Bạn có thể xem thông tin thủ tục trong danh mục Văn bản thường gặp. Đây là câu trả lời minh họa.');
  $('#chat-form').reset();
  $('#messages').scrollTop = $('#messages').scrollHeight;
});
$('#lookup-form').addEventListener('submit', event => { event.preventDefault(); $('#lookup-result').hidden = false; });
attachActivity(document);
resetSession();
showPrompt();
