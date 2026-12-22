import { useEffect, useMemo } from 'react';
import { ProcedureBoard } from './ProcedureBoard';
import { isOfficialUrl, selectedProcedures } from './slides';
import { usePublicConfig } from './usePublicIdle';
import styles from './IdleScreen.module.css';

export default function ProcedureBoardPage() {
  const { data, status } = usePublicConfig();
  const items = useMemo(() => selectedProcedures(data), [data]);
  const hasExternal = items.some((item) => !isOfficialUrl(item.url));
  useEffect(() => { document.title = 'Thủ tục niêm yết · Trung tâm HCC Long Phú'; }, []);
  return <main className={styles.root}>
    <ProcedureBoard items={items} />
    <footer className={styles.footer}>
      <span>Chạm vào thủ tục để mở trên Cổng Dịch vụ công{hasExternal && '. Nếu chạm không mở, hãy quét mã QR bằng điện thoại'}</span>
      {status === 'offline' && <span>{data ? 'Đang dùng cấu hình đã lưu' : 'Đang dùng danh mục mặc định'}</span>}
    </footer>
  </main>;
}
