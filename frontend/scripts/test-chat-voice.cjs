// Chat microphone: phrases must reach the box exactly once. Fake recognition and clock; no mic or network.
const fs = require('node:fs');
const path = require('node:path');
const assert = require('node:assert/strict');
const { test } = require('node:test');
const ts = require('typescript');

const file = path.resolve(__dirname, '../src/components/chat/VoiceInput/chatVoiceSession.ts');
const compiled = ts.transpileModule(fs.readFileSync(file, 'utf8'), {
  compilerOptions: { module: ts.ModuleKind.CommonJS, target: ts.ScriptTarget.ES2022 },
}).outputText;
const mod = { exports: {} };
new Function('module', 'exports', 'require', compiled)(mod, mod.exports, require);
const { createChatVoiceSession, joinPhrases, SILENCE_TIMEOUT, END_TIMEOUT } = mod.exports;

function setup() {
  const state = { box: '', interim: '', ended: [], calls: [] };
  let now = 0;
  let id = 0;
  const tasks = new Map();
  const timers = {
    setTimeout: (fn, delay) => { tasks.set(++id, { fn, at: now + delay }); return id; },
    clearTimeout: (key) => tasks.delete(key),
  };
  let recognition;
  class Fake {
    constructor() { recognition = this; }
    start() { state.calls.push('start'); }
    stop() { state.calls.push('stop'); }
    abort() { state.calls.push('abort'); }
  }
  const session = createChatVoiceSession(Fake, 'vi-VN', {
    onInterim: (text) => { state.interim = text; },
    onFinal: (phrase) => { state.box = joinPhrases(state.box, phrase); },
    onEnd: (text) => state.ended.push(text),
  }, timers);
  session.start();
  return {
    state, session,
    result: (...items) => recognition.onresult?.({ results: items.map(([transcript, isFinal]) => ({ isFinal, 0: { transcript } })) }),
    end: () => recognition.onend?.(),
    error: (error) => recognition.onerror?.({ error }),
    advance(ms) {
      now += ms;
      for (const [key, task] of [...tasks]) if (task.at <= now && tasks.delete(key)) task.fn();
    },
  };
}
const A = ['Tôi muốn làm khai sinh,', true];
const B = [' cần giấy tờ gì,', true];

test('several phrases are added once, without the added commas', () => {
  const t = setup();
  t.result(A); t.result(A, [' cần giấy', false]);
  assert.equal(t.state.interim, 'cần giấy');
  t.result(A, B); t.result(A, B);
  assert.equal(t.state.box, 'Tôi muốn làm khai sinh cần giấy tờ gì');
  assert.equal(t.state.interim, '');
});

test('the result that arrives after the silence stop is not added again', () => {
  const t = setup();
  t.result(A);
  t.advance(SILENCE_TIMEOUT);
  assert.deepEqual(t.state.calls, ['start', 'stop']);
  t.result(A); t.result(A, B); t.end(); t.end();
  assert.equal(t.state.box, 'Tôi muốn làm khai sinh cần giấy tờ gì');
  assert.deepEqual(t.state.ended, ['Tôi muốn làm khai sinh cần giấy tờ gì']);
});

test('a phrase that is only punctuation adds nothing; commas and numbers inside stay', () => {
  const t = setup();
  t.result([',', true], ['phí 1.000 đồng, nộp ở đâu?', true], [' . ', true]);
  assert.equal(t.state.box, 'phí 1.000 đồng, nộp ở đâu?');
});

test('words the user really says twice are kept', () => {
  const t = setup();
  t.result(['khai sinh', true], [' khai sinh', true]);
  assert.equal(t.state.box, 'khai sinh khai sinh');
});

test('words never marked final are kept when the browser does not finish', () => {
  const t = setup();
  t.result(['đăng ký kết hôn', false]);
  t.advance(SILENCE_TIMEOUT); t.advance(END_TIMEOUT);
  assert.equal(t.state.box, 'đăng ký kết hôn');
  assert.deepEqual(t.state.ended, ['đăng ký kết hôn']);
  assert.equal(t.state.calls.at(-1), 'abort');
});

test('nothing more is reported after dispose, and an error ends the session once', () => {
  const t = setup();
  t.result(A); t.session.dispose();
  t.result(A, B); t.end();
  assert.equal(t.state.box, 'Tôi muốn làm khai sinh');
  assert.deepEqual(t.state.ended, []);
  const e = setup();
  e.error('no-speech'); e.end();
  assert.deepEqual(e.state.ended, ['']);
});
