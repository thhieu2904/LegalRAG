import { useLayoutEffect, useRef, useState } from 'react';
import type { Procedure } from '@/services/idleScreenService';
import { boardLayout, isOfficialUrl } from './slides';
import { QrCode } from './QrCode';
import styles from './IdleScreen.module.css';

export function KioskBrand() {
  return <header className={styles.brand}>
    <img src="/LOGO_HCC.jpg" alt="" />
    <div>Trung tâm Phục vụ hành chính công<strong>Xã Long Phú</strong></div>
  </header>;
}

export function ProcedureBoard({ items }: { items: Procedure[] }) {
  const gridRef = useRef<HTMLDivElement>(null);
  const [box, setBox] = useState({ width: 0, height: 0, portrait: false });
  const { cols, rows, font, qr, labelHeight, gap } = boardLayout(items.length, box.width, box.height, box.portrait);

  useLayoutEffect(() => {
    const grid = gridRef.current;
    if (!grid) return;
    const orientation = matchMedia('(orientation: portrait)');
    const measure = () => setBox({ width: grid.clientWidth, height: grid.clientHeight, portrait: orientation.matches });
    const observer = new ResizeObserver(measure);
    observer.observe(grid);
    orientation.addEventListener('change', measure);
    measure();
    return () => { observer.disconnect(); orientation.removeEventListener('change', measure); };
  }, [items.length]);

  useLayoutEffect(() => {
    for (const label of gridRef.current?.querySelectorAll<HTMLElement>('h2') ?? []) {
      label.style.fontSize = font + 'px';
      for (let size = font; size > 1 && label.scrollHeight > label.clientHeight; size--) {
        label.style.fontSize = `${size - 1}px`;
      }
    }
  }, [items, box, font]);

  return <section className={styles.frame}>
    <div className={styles.boardTop}>
      <div>
        <h1>Bảng niêm yết thủ tục hành chính</h1>
        <p>Mở camera điện thoại và hướng vào mã QR để xem thủ tục.</p>
      </div>
      <span>{items.length} mã QR</span>
    </div>
    <div ref={gridRef} className={styles.grid} style={{
      gridTemplateColumns: `repeat(${cols}, minmax(0, 1fr))`, gridTemplateRows: `repeat(${rows}, minmax(0, 1fr))`, gap,
    }}>
      {items.map((item) => {
        const content = <>
          <QrCode text={item.url} maxSize={Math.max(0, qr)} label="Mã QR" />
          <h2 style={{ height: labelHeight, fontSize: font }}><span>{item.name}</span></h2>
        </>;
        // Links outside the public service portal are for scanning only.
        return isOfficialUrl(item.url)
          ? <a className={styles.card} key={item.id} href={item.url} target="_blank" rel="noopener noreferrer">{content}</a>
          : <div className={styles.card} key={item.id}>{content}</div>;
      })}
      {items.length === 0 && <p className={styles.empty}>Chưa có thủ tục niêm yết.</p>}
    </div>
  </section>;
}
