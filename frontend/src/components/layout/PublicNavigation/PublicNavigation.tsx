import { BookMarked, ClipboardCheck, Landmark, MessagesSquare } from 'lucide-react';
import { NavLink } from 'react-router-dom';
import { ROUTES, ROUTE_LABELS } from '@/constants/routes.constants';
import styles from './PublicNavigation.module.css';

const tabs = [
  { to: ROUTES.HOME, icon: BookMarked, description: 'Thủ tục thường dùng' },
  { to: ROUTES.PUBLIC_SERVICES, icon: Landmark, description: 'Dịch vụ trực tuyến' },
  { to: ROUTES.CHAT, icon: MessagesSquare, description: 'Hỏi đáp, hỗ trợ điền mẫu' },
  { to: ROUTES.DOSSIER_LOOKUP, icon: ClipboardCheck, description: 'Theo dõi tiến độ' },
];

export const PublicNavigation = () => (
  <nav className={styles.navigation} aria-label="Chức năng chính">
    <div className={styles.tabs}>
      {tabs.map(({ to, icon: Icon, description }) => (
        <NavLink
          key={to}
          to={to}
          end={to === ROUTES.HOME}
          aria-label={ROUTE_LABELS[to]}
          className={({ isActive }) => `${styles.tab} ${isActive ? styles.active : ''}`}
        >
          <span className={styles.icon}>
            <Icon size={21} aria-hidden="true" />
          </span>
          <span className={styles.tabText}>
            <span className={styles.tabTitle}>{ROUTE_LABELS[to]}</span>
            <span className={styles.tabDescription} aria-hidden="true">
              {description}
            </span>
          </span>
        </NavLink>
      ))}
    </div>
  </nav>
);
