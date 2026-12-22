/** One microphone session for the chat box. No React, so the timing can be tested. */
import type { Recognition, RecognitionConstructor } from '@/pages/FormFillPage/speech';

export const SILENCE_TIMEOUT = 2000;
/** How long to wait for the browser's last result after stop(). */
export const END_TIMEOUT = 3000;

interface ChatVoiceCallbacks {
  /** Words still being recognized; replaces the previous interim text. */
  onInterim(text: string): void;
  /** One finished phrase, reported exactly once. */
  onFinal(phrase: string): void;
  /** The session is over; `text` is everything that was reported through onFinal. */
  onEnd(text: string): void;
}

/** The speech service adds its own comma or full stop around each phrase. */
export const cleanPhrase = (text: string) => text.replace(/^[\s,.;:…]+|[\s,.;:…]+$/g, '');

export const joinPhrases = (...parts: string[]) => parts.filter(Boolean).join(' ');

export function createChatVoiceSession(
  Constructor: RecognitionConstructor,
  language: string,
  callbacks: ChatVoiceCallbacks,
  timers: Pick<typeof globalThis, 'setTimeout' | 'clearTimeout'> = globalThis,
) {
  const recognition: Recognition = new Constructor();
  recognition.lang = language;
  recognition.continuous = true;
  recognition.interimResults = true;

  let done = false;
  let stopping = false;
  let committed = 0;
  let interim = '';
  let spoken = '';
  let timer: ReturnType<typeof setTimeout> | undefined;

  const setTimer = (callback: () => void, delay: number) => {
    if (timer !== undefined) timers.clearTimeout(timer);
    timer = timers.setTimeout(callback, delay);
  };
  const commit = (phrase: string) => {
    if (!phrase) return;
    spoken = joinPhrases(spoken, phrase);
    callbacks.onFinal(phrase);
  };
  const close = () => {
    done = true;
    if (timer !== undefined) timers.clearTimeout(timer);
    recognition.onresult = null;
    recognition.onerror = null;
    recognition.onend = null;
  };
  const abort = () => {
    try { recognition.abort(); } catch { /* already ended */ }
  };
  const finish = () => {
    if (done) return;
    close();
    // Keep words the browser showed but never marked as final.
    commit(interim);
    callbacks.onInterim('');
    callbacks.onEnd(spoken);
  };
  const stop = () => {
    if (done || stopping) return;
    stopping = true;
    // The last result arrives after stop(), so the session ends on onend.
    setTimer(() => { finish(); abort(); }, END_TIMEOUT);
    try { recognition.stop(); } catch { finish(); }
  };

  recognition.onresult = ({ results }) => {
    if (done) return;
    // `results` holds the whole session every time: only take phrases not reported yet.
    const pending = Array.from(results).slice(committed);
    while (pending[0]?.isFinal) {
      commit(cleanPhrase(pending[0][0].transcript));
      pending.shift();
      committed += 1;
    }
    interim = joinPhrases(...pending.map((result) => cleanPhrase(result[0].transcript)));
    callbacks.onInterim(interim);
    if (!stopping) setTimer(stop, SILENCE_TIMEOUT);
  };
  recognition.onerror = ({ error }) => {
    if (error !== 'no-speech' && error !== 'aborted') console.warn('Speech recognition error:', error);
    finish();
    abort();
  };
  recognition.onend = finish;

  return {
    start() {
      recognition.start();
      setTimer(stop, SILENCE_TIMEOUT);
    },
    stop,
    /** Drop the session without reporting anything more. */
    dispose() {
      if (done) return;
      close();
      abort();
    },
  };
}
