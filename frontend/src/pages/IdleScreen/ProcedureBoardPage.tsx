import { useEffect, useMemo } from 'react';
import { ProcedureBoard } from './ProcedureBoard';
import { selectedProcedures } from './slides';
import { usePublicConfig } from './usePublicIdle';
import styles from './IdleScreen.module.css';

export default function ProcedureBoardPage() {
  const { data, status } = usePublicConfig();
  const items = useMemo(() => selectedProcedures(data), [data]);
  useEffect(() => { document.title = 'Thủ tục niêm yết · Trung tâm HCC Long Phú'; }, []);
  return <main className={styles.root}>
    <ProcedureBoard items={items} />
    <footer className={styles.footer}>
      <span>Chọn một thủ tục để mở trên Cổng Dịch vụ công</span>
      {status === 'offline' && <span>{data ? 'Đang dùng cấu hình đã lưu' : 'Đang dùng danh mục mặc định'}</span>}
    </footer>
  </main>;
}
