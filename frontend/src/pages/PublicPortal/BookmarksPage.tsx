import { useEffect, useState } from 'react';
import {
  ArrowRight,
  BadgeCheck,
  ContactRound,
  ExternalLink,
  FileText,
  HeartHandshake,
  Search,
  Star,
} from 'lucide-react';
import { documentBookmarks, documentCategories, normalizeSearch, SOURCE_LINK_TARGET } from './data';
import styles from './BookmarksPage.module.css';

// Keep the previous law-bookmark key untouched when switching to OA procedures.
const STORAGE_KEY = 'legalrag-procedure-bookmarks';
const categoryIcons: Record<string, typeof FileText> = {
  'Hộ tịch': ContactRound,
  'Hôn nhân': HeartHandshake,
  'Chứng thực': BadgeCheck,
};

function readSavedBookmarks(): string[] {
  try {
    const value: unknown = JSON.parse(localStorage.getItem(STORAGE_KEY) || '[]');
    return Array.isArray(value)
      ? [
          ...new Set(
            value.filter(
              (id): id is string =>
                typeof id === 'string' && documentBookmarks.some((document) => document.id === id)
            )
          ),
        ]
      : [];
  } catch {
    return [];
  }
}

export default function BookmarksPage() {
  const [query, setQuery] = useState('');
  const [category, setCategory] = useState('Tất cả');
  const [saved, setSaved] = useState(readSavedBookmarks);
  const [savedOnly, setSavedOnly] = useState(false);

  useEffect(() => {
    try {
      localStorage.setItem(STORAGE_KEY, JSON.stringify(saved));
    } catch {
      // The link directory remains usable when browser storage is unavailable.
    }
  }, [saved]);

  const visibleDocuments = documentBookmarks.filter(
    (document) =>
      (category === 'Tất cả' || document.category === category) &&
      (!savedOnly || saved.includes(document.id)) &&
      normalizeSearch(`${document.title} ${document.number} ${document.category}`).includes(
        normalizeSearch(query.trim())
      )
  );

  const toggleSaved = (id: string) => {
    setSaved((current) =>
      current.includes(id) ? current.filter((savedId) => savedId !== id) : [...current, id]
    );
  };

  return (
    <div className={styles.page}>
      <div className={styles.pageInner}>
        <section className={styles.hero} aria-labelledby="bookmarks-title">
          <div>
            <p className={styles.eyebrow}>THỦ TỤC HÀNH CHÍNH</p>
            <h1 id="bookmarks-title">Văn bản thường gặp</h1>
            <p className={styles.description}>
              Chọn thủ tục để xem hướng dẫn, thành phần hồ sơ và cách thực hiện.
            </p>
          </div>
        </section>

        <section className={styles.directory} aria-label="Danh sách thủ tục">
          <div className={styles.toolbar}>
            <div className={styles.searchBox}>
              <Search size={20} aria-hidden="true" />
              <input
                aria-label="Tìm thủ tục"
                placeholder="Tìm tên thủ tục hoặc lĩnh vực..."
                value={query}
                onChange={(event) => setQuery(event.target.value)}
                type="search"
              />
            </div>
            <button
              className={`${styles.savedFilter} ${savedOnly ? styles.savedFilterActive : ''}`}
              aria-pressed={savedOnly}
              onClick={() => setSavedOnly((current) => !current)}
              type="button"
            >
              <Star size={18} aria-hidden="true" /> Đã đánh dấu
              <span className={styles.savedCount}>{saved.length}</span>
            </button>
          </div>
          <div className={styles.filterBar}>
            <div className={styles.filterRow} aria-label="Lọc lĩnh vực">
              {documentCategories.map((item) => (
                <button
                  key={item}
                  className={`${styles.filterButton} ${category === item ? styles.filterActive : ''}`}
                  aria-pressed={category === item}
                  onClick={() => setCategory(item)}
                  type="button"
                >
                  {item}
                </button>
              ))}
            </div>
            <span className={styles.resultCount} aria-live="polite" aria-atomic="true">
              {visibleDocuments.length} thủ tục{savedOnly ? ' đã đánh dấu' : ''}
            </span>
          </div>
          <ul className={styles.documentGrid}>
            {visibleDocuments.map((document) => {
              const Icon = categoryIcons[document.category] || FileText;
              const isSaved = saved.includes(document.id);
              return (
                <li
                  key={document.id}
                  className={styles.documentCard}
                  data-category={document.category}
                >
                  <a
                    className={styles.documentLink}
                    href={document.url}
                    target={SOURCE_LINK_TARGET}
                    rel="noopener noreferrer"
                    aria-label={`${document.title} (mở tab mới)`}
                  >
                    <span className={styles.documentIcon}>
                      <Icon size={25} aria-hidden="true" />
                    </span>
                    <div className={styles.documentText}>
                      <span className={styles.categoryTag}>{document.category}</span>
                      <h2>{document.title}</h2>
                    </div>
                    <ExternalLink className={styles.openIcon} size={18} aria-hidden="true" />
                  </a>
                  <button
                    className={`${styles.starButton} ${isSaved ? styles.starSaved : ''}`}
                    aria-label={`${isSaved ? 'Bỏ đánh dấu' : 'Đánh dấu'} ${document.title}`}
                    aria-pressed={isSaved}
                    title={isSaved ? 'Bỏ đánh dấu thủ tục' : 'Đánh dấu thủ tục'}
                    onClick={() => toggleSaved(document.id)}
                    type="button"
                  >
                    <Star size={19} fill={isSaved ? 'currentColor' : 'none'} aria-hidden="true" />
                  </button>
                </li>
              );
            })}
          </ul>
          {visibleDocuments.length === 0 && (
            <div className={styles.emptyState}>
              <Search size={30} aria-hidden="true" />
              <h2>
                {savedOnly && saved.length === 0
                  ? 'Bạn chưa đánh dấu thủ tục nào'
                  : 'Chưa có thủ tục phù hợp'}
              </h2>
              <p>
                {savedOnly && saved.length === 0
                  ? 'Bấm ngôi sao trên thẻ để lưu thủ tục thường dùng.'
                  : 'Thử từ khóa khác hoặc xem toàn bộ danh sách.'}
              </p>
              <button
                className={styles.textButton}
                type="button"
                onClick={() => {
                  setQuery('');
                  setCategory('Tất cả');
                  setSavedOnly(false);
                }}
              >
                Xem tất cả thủ tục <ArrowRight size={16} aria-hidden="true" />
              </button>
            </div>
          )}
          <p className={styles.sourceNote}>
            <ExternalLink size={16} aria-hidden="true" />
            Thông tin từ Cổng Dịch vụ công Quốc gia. Các thủ tục mở trong tab mới.
          </p>
        </section>
      </div>
    </div>
  );
}
