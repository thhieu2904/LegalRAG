import { StrictMode } from 'react';
import { createRoot } from 'react-dom/client';
import '@/styles/globals.css';
import '@/styles/utilities.css';
import { TTSProvider } from '@/hooks/useTTS';
import StandaloneApp from './StandaloneApp';

createRoot(document.getElementById('root')!).render(
  <StrictMode>
    <TTSProvider>
      <StandaloneApp />
    </TTSProvider>
  </StrictMode>
);
