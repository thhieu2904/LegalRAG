import { useEffect, useRef, useState, useCallback } from 'react';
import { Mic, StopCircle } from 'lucide-react';
import styles from './VoiceInput.module.css';
import type { VoiceInputProps } from './VoiceInput.types';
import { browserRecognition } from '@/pages/FormFillPage/speech';
import { createChatVoiceSession } from './chatVoiceSession';

const getVoiceSettings = () => {
  try {
    const raw = localStorage.getItem('voiceSettings');
    if (!raw || raw === 'undefined' || raw === 'null')
      return { language: 'vi-VN', isAutoSendEnabled: false };
    const parsed = JSON.parse(raw);
    return {
      language: parsed.language || 'vi-VN',
      isAutoSendEnabled: Boolean(parsed.isAutoSendEnabled),
    };
  } catch {
    return { language: 'vi-VN', isAutoSendEnabled: false };
  }
};

export const VoiceInput = ({
  onTranscriptChange,
  onFinalTranscript,
  onAutoSend,
  disabled,
}: VoiceInputProps) => {
  const [listening, setListening] = useState(false);
  const [supported, setSupported] = useState(true);

  const sessionRef = useRef<ReturnType<typeof createChatVoiceSession> | null>(null);
  // A session outlives renders: always call the latest handlers.
  const handlersRef = useRef({ onTranscriptChange, onFinalTranscript, onAutoSend });
  useEffect(() => {
    handlersRef.current = { onTranscriptChange, onFinalTranscript, onAutoSend };
  });

  const drop = useCallback(() => {
    if (!sessionRef.current) return;
    sessionRef.current.dispose();
    sessionRef.current = null;
    setListening(false);
    handlersRef.current.onTranscriptChange?.('');
  }, []);

  const start = useCallback(() => {
    const Recognition = browserRecognition();
    if (!Recognition || disabled) return;
    drop();

    const settings = getVoiceSettings();
    const session = createChatVoiceSession(Recognition, settings.language, {
      onInterim: (text) => handlersRef.current.onTranscriptChange?.(text),
      onFinal: (phrase) => handlersRef.current.onFinalTranscript?.(phrase),
      onEnd: (text) => {
        sessionRef.current = null;
        setListening(false);
        if (settings.isAutoSendEnabled && text) void handlersRef.current.onAutoSend?.(text);
      },
    });
    sessionRef.current = session;
    try {
      session.start();
      setListening(true);
    } catch (err) {
      console.error('Failed to start recognition:', err);
      drop();
    }
  }, [disabled, drop]);

  const toggle = useCallback(() => {
    if (sessionRef.current) sessionRef.current.stop();
    else start();
  }, [start]);

  // Check support on mount
  useEffect(() => {
    setSupported(Boolean(browserRecognition()));
  }, []);

  // A question was sent: late words must not land in the emptied box.
  useEffect(() => {
    if (disabled) drop();
  }, [disabled, drop]);

  // Cleanup on unmount
  useEffect(() => () => sessionRef.current?.dispose(), []);

  if (!supported) {
    return null;
  }

  return (
    <div
      className={styles.voiceStatus}
      title={listening ? 'Đang ghi âm... Nhấn để dừng' : 'Nhấn để ghi âm'}
    >
      <button
        type="button"
        onClick={toggle}
        className={`${styles.voiceButton} ${listening ? styles.listening : ''}`}
        disabled={disabled}
        aria-pressed={listening}
      >
        {listening ? <StopCircle size={18} /> : <Mic size={18} />}
      </button>
      {listening && <div className={styles.pulse} aria-hidden />}
    </div>
  );
};
