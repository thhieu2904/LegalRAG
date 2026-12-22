/**
 * ChatInput Component
 * Simple text input for legal Q&A
 */

import { useState, useRef, useEffect } from 'react';
import type { KeyboardEvent } from 'react';
import { Send, Loader2 } from 'lucide-react';
import { VoiceInput } from '../VoiceInput';
import { joinPhrases } from '../VoiceInput/chatVoiceSession';
import type { FilterOptions } from '@/types/common.types';
import styles from './ChatInput.module.css';
import type { ChatInputProps } from './ChatInput.types';

export const ChatInput = ({ onSend, disabled = false }: ChatInputProps) => {
  const [input, setInput] = useState('');
  const [interimTranscript, setInterimTranscript] = useState('');
  // What the box shows: the text so far plus the words still being recognized.
  const text = joinPhrases(input, interimTranscript);
  const [filters] = useState<FilterOptions>({});
  const textareaRef = useRef<HTMLTextAreaElement>(null);

  // Auto-resize textarea
  useEffect(() => {
    if (textareaRef.current) {
      textareaRef.current.style.height = 'auto';
      textareaRef.current.style.height = `${Math.min(textareaRef.current.scrollHeight, 120)}px`;
    }
  }, [text]);

  const handleSubmit = async (e: React.FormEvent) => {
    e.preventDefault();
    if (!text.trim() || disabled) return;

    await onSend(text.trim(), filters);
    setInput('');
    // Reset textarea height
    if (textareaRef.current) {
      textareaRef.current.style.height = 'auto';
    }
  };

  const handleKeyDown = (e: KeyboardEvent<HTMLTextAreaElement>) => {
    if (e.key === 'Enter' && !e.shiftKey) {
      e.preventDefault();
      handleSubmit(e);
    }
  };

  const maxLength = 1000;
  const charCount = text.length;
  const isNearLimit = charCount > maxLength * 0.8;

  // Voice input handlers
  const handleTranscriptChange = (transcript: string) => {
    // Show interim transcript in realtime
    setInterimTranscript(transcript);
  };

  const handleFinalTranscript = (transcript: string) => {
    // Append final transcript to input
    setInput((prev) => joinPhrases(prev.trimEnd(), transcript));
  };

  const handleAutoSend = async (transcript: string) => {
    // Auto-send when recording stops (if enabled in settings)
    if (!disabled) {
      await onSend(transcript.trim(), filters);
      setInput('');
    }
  };

  return (
    <div className={styles.chatInput}>
      <form onSubmit={handleSubmit} className={styles.form}>
        {/* Input form */}
        <div className={styles.inputArea}>
          <div className={styles.editorRow}>
            <textarea
              ref={textareaRef}
              value={text}
              readOnly={Boolean(interimTranscript)}
              onChange={(e) => {
                setInput(e.target.value);
              }}
              onKeyDown={handleKeyDown}
              placeholder="Nhập câu hỏi về pháp luật..."
              className={styles.textarea}
              rows={1}
              maxLength={maxLength}
              disabled={disabled}
            />

            <div className={styles.buttonGroup}>
              <VoiceInput
                onTranscriptChange={handleTranscriptChange}
                onFinalTranscript={handleFinalTranscript}
                onAutoSend={handleAutoSend}
                disabled={disabled}
              />
              <button
                type="submit"
                disabled={!text.trim() || disabled}
                className={styles.sendButton}
                title="Gửi tin nhắn (Enter)"
              >
                {disabled ? <Loader2 size={20} className={styles.spinner} /> : <Send size={20} />}
              </button>
            </div>
          </div>
          <div className={styles.footer}>
            <span className={styles.hint}>Enter để gửi • Shift+Enter để xuống dòng</span>
            <span className={`${styles.counter} ${isNearLimit ? styles.counterWarning : ''}`}>
              {charCount}/{maxLength}
            </span>
          </div>
        </div>
      </form>
    </div>
  );
};
