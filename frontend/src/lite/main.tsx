import { lazy, StrictMode, Suspense } from 'react';
import { createRoot } from 'react-dom/client';
import '@/styles/globals.css';
import '@/styles/utilities.css';

// The Windows app opens each page by its address; there is no navigation between them.
const pages = {
  '/niem-yet': lazy(() => import('@/pages/IdleScreen/ProcedureBoardPage')),
  '/video-huong-dan': lazy(() => import('@/pages/IdleScreen/GuideVideosPage')),
  '/man-cho': lazy(() => import('@/pages/IdleScreen/IdleScreenPage')),
  '/quan-tri': lazy(() => import('./AdminApp')),
};
const Page = pages[window.location.pathname as keyof typeof pages];

createRoot(document.getElementById('root')!).render(
  <StrictMode>
    <Suspense fallback={null}>{Page ? <Page /> : <p>Không tìm thấy trang.</p>}</Suspense>
  </StrictMode>
);
