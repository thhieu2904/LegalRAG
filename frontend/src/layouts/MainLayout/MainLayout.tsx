/**
 * MainLayout Component
 * Shared layout for the public document, services, chat and lookup pages.
 */

import { Outlet, ScrollRestoration, useLocation } from 'react-router-dom';
import { Header } from '@/components/layout/Header';
import { Footer } from '@/components/layout/Footer';
import { isDesktopMode } from '@/utils/desktopMode';
import styles from './MainLayout.module.css';

export const MainLayout = () => {
  const { search } = useLocation();
  const desktop = isDesktopMode(search);
  return (
    <div className={`${styles.mainLayout} ${desktop ? styles.desktopLayout : ''}`} data-desktop={desktop ? 'true' : undefined}>
      {/* Header */}
      {!desktop && <Header variant="chat" />}

      {/* Main Content */}
      <main className={styles.content}>
        <Outlet />
      </main>

      {/* Footer */}
      {!desktop && <Footer />}
      <ScrollRestoration />
    </div>
  );
};
