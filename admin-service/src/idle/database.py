import threading
from contextlib import closing, contextmanager

from psycopg2.extras import Json, RealDictCursor

SCHEMA = '''
CREATE TABLE IF NOT EXISTS idle_screen_settings (
    id boolean PRIMARY KEY DEFAULT true CHECK (id), version integer NOT NULL,
    config jsonb NOT NULL, updated_at timestamptz NOT NULL DEFAULT now()
);
CREATE TABLE IF NOT EXISTS idle_videos (
    id text PRIMARY KEY, name text NOT NULL, file_path text NOT NULL, size bigint NOT NULL,
    content_type text NOT NULL, created_at timestamptz NOT NULL DEFAULT now()
);
'''


class IdleConflict(Exception):
    pass


class IdleDatabase:
    """Postgres store. The settings table holds one row; version 0 means "never saved"."""

    def __init__(self, connect):
        self.connect = connect
        self._ready = False
        self._lock = threading.Lock()

    @contextmanager
    def transaction(self):
        if not self._ready:
            with self._lock:
                if not self._ready:
                    with closing(self.connect()) as connection, connection, connection.cursor() as cursor:
                        cursor.execute('SELECT pg_advisory_xact_lock(746280401)')
                        cursor.execute(SCHEMA)
                    self._ready = True
        with closing(self.connect()) as connection, connection:
            with connection.cursor(cursor_factory=RealDictCursor) as cursor:
                yield cursor

    def get_config(self):
        """Returns (version, config dict or None, updated_at)."""
        with self.transaction() as cursor:
            cursor.execute('SELECT version, config, updated_at FROM idle_screen_settings')
            row = cursor.fetchone()
            return (row['version'], row['config'], row['updated_at']) if row else (0, None, None)

    def save_config(self, version, config, video_ids=()):
        with self.transaction() as cursor:
            # Serializes with delete_video, also before the first save (no row to lock yet).
            cursor.execute('SELECT pg_advisory_xact_lock(746280402)')
            if video_ids:
                # FOR SHARE blocks a concurrent delete of a video this save starts to use.
                cursor.execute('SELECT id FROM idle_videos WHERE id = ANY(%s) FOR SHARE', (list(video_ids),))
                missing = set(video_ids) - {row['id'] for row in cursor.fetchall()}
                if missing:
                    raise LookupError('Có slide dùng video đã bị xóa. Hãy chọn video khác.')
            if version == 0:
                cursor.execute('''INSERT INTO idle_screen_settings(version, config) VALUES (1, %s)
                                  ON CONFLICT DO NOTHING RETURNING version, updated_at''', (Json(config),))
            else:
                cursor.execute('''UPDATE idle_screen_settings SET config = %s, version = version + 1,
                                  updated_at = clock_timestamp() WHERE version = %s
                                  RETURNING version, updated_at''', (Json(config), version))
            row = cursor.fetchone()
            if row is None:
                raise IdleConflict('Cấu hình vừa được người khác thay đổi. Hãy tải lại trang.')
            return row['version'], row['updated_at']

    def list_videos(self):
        with self.transaction() as cursor:
            cursor.execute('SELECT id, name, size, content_type, created_at FROM idle_videos ORDER BY created_at DESC')
            return [dict(row) for row in cursor.fetchall()]

    def get_video(self, video_id):
        with self.transaction() as cursor:
            cursor.execute('SELECT * FROM idle_videos WHERE id = %s', (video_id,))
            row = cursor.fetchone()
            return dict(row) if row else None

    def add_video(self, video):
        with self.transaction() as cursor:
            cursor.execute('''INSERT INTO idle_videos(id, name, file_path, size, content_type)
                              VALUES (%(id)s, %(name)s, %(file_path)s, %(size)s, %(content_type)s)
                              RETURNING id, name, size, content_type, created_at''', video)
            return dict(cursor.fetchone())

    def rename_video(self, video_id, name):
        with self.transaction() as cursor:
            cursor.execute('''UPDATE idle_videos SET name = %s WHERE id = %s
                              RETURNING id, name, size, content_type, created_at''', (name, video_id))
            row = cursor.fetchone()
            return dict(row) if row else None

    def delete_video(self, video_id):
        """Deletes the row unless a saved slide still uses it. Returns the row, or None if missing."""
        with self.transaction() as cursor:
            # Same lock as save_config, so a concurrent save cannot start using the video.
            cursor.execute('SELECT pg_advisory_xact_lock(746280402)')
            cursor.execute('SELECT config FROM idle_screen_settings')
            row = cursor.fetchone()
            used = row and any(slide.get('kind') == 'video' and slide.get('video_id') == video_id
                               for slide in row['config'].get('slides', []))
            if used:
                raise IdleConflict('Video đang được dùng trong một slide. Hãy bỏ khỏi slide và lưu trước khi xóa.')
            cursor.execute('DELETE FROM idle_videos WHERE id = %s RETURNING *', (video_id,))
            row = cursor.fetchone()
            return dict(row) if row else None
