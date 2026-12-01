from contextlib import closing, contextmanager
from uuid import uuid4

from psycopg2.extras import Json, RealDictCursor

from .policy import PAGE_SIZE, external_run_action


SCHEMA = '''
CREATE TABLE IF NOT EXISTS cleanup_schema_version (
    id boolean PRIMARY KEY DEFAULT true CHECK (id), version integer NOT NULL
);
INSERT INTO cleanup_schema_version(version) VALUES (1) ON CONFLICT DO NOTHING;
CREATE TABLE IF NOT EXISTS cleanup_settings (
    block text PRIMARY KEY, enabled boolean NOT NULL DEFAULT false,
    times text[] NOT NULL DEFAULT '{}', directory text, include_subdirectories boolean NOT NULL DEFAULT false,
    version integer NOT NULL DEFAULT 1, updated_at timestamptz NOT NULL DEFAULT now()
);
INSERT INTO cleanup_settings(block) VALUES ('forms'), ('external'), ('chat') ON CONFLICT DO NOTHING;
CREATE TABLE IF NOT EXISTS cleanup_runs (
    id text PRIMARY KEY, block text NOT NULL REFERENCES cleanup_settings(block),
    scheduled_at timestamptz, source text NOT NULL, status text NOT NULL DEFAULT 'pending',
    settings_version integer NOT NULL, work jsonb NOT NULL DEFAULT '{}',
    created_at timestamptz NOT NULL DEFAULT now(), started_at timestamptz, finished_at timestamptz,
    claimed_by text, summary jsonb,
    UNIQUE (block, scheduled_at)
);
CREATE INDEX IF NOT EXISTS cleanup_runs_pending ON cleanup_runs (block, created_at) WHERE status = 'pending';
CREATE TABLE IF NOT EXISTS cleanup_log (
    id text PRIMARY KEY, run_id text NOT NULL REFERENCES cleanup_runs(id),
    path text, status text NOT NULL, reason text, count integer, created_at timestamptz NOT NULL DEFAULT now()
);
CREATE INDEX IF NOT EXISTS cleanup_log_created ON cleanup_log (created_at DESC, id DESC);
CREATE INDEX IF NOT EXISTS cleanup_log_run ON cleanup_log (run_id);
CREATE TABLE IF NOT EXISTS cleanup_agent (
    agent_id text PRIMARY KEY, last_seen timestamptz NOT NULL DEFAULT now(),
    settings_version integer, validation text, file_count integer, reason text
);
CREATE TABLE IF NOT EXISTS cleanup_session_mark (
    day char(8) PRIMARY KEY, highest integer NOT NULL
);
'''


class CleanupConflict(Exception):
    pass


class CleanupDatabase:
    def __init__(self, connect):
        self.connect = connect

    @contextmanager
    def transaction(self):
        with closing(self.connect()) as connection, connection:
            with connection.cursor(cursor_factory=RealDictCursor) as cursor:
                yield cursor

    @contextmanager
    def leader(self):
        # A connection-scoped lock is also released when a worker process dies.
        with closing(self.connect()) as connection:
            connection.autocommit = True
            with connection.cursor() as cursor:
                cursor.execute('SELECT pg_try_advisory_lock(746280311)')
                yield cursor.fetchone()[0]

    def initialize(self):
        with self.transaction() as cursor:
            cursor.execute('SELECT pg_advisory_xact_lock(746280312)')
            cursor.execute(SCHEMA)
            cursor.execute('SELECT version FROM cleanup_schema_version')
            if cursor.fetchone()['version'] != 1:
                raise RuntimeError('Unsupported cleanup schema version')

    def settings(self):
        with self.transaction() as cursor:
            cursor.execute('SELECT * FROM cleanup_settings')
            settings = {row['block']: dict(row) for row in cursor.fetchall()}
            cursor.execute("SELECT *, last_seen > now() - interval '90 seconds' AS online "
                           'FROM cleanup_agent ORDER BY last_seen DESC LIMIT 1')
            agent = cursor.fetchone()
            if agent and agent['settings_version'] != settings['external']['version']:
                agent.update(validation=None, file_count=None, reason=None)
            return {'settings': settings, 'agent': agent}

    def enabled_settings(self):
        with self.transaction() as cursor:
            cursor.execute('SELECT block, times, updated_at, version FROM cleanup_settings WHERE enabled')
            return cursor.fetchall()

    def update_settings(self, block, enabled, times, directory, subdirectories, version):
        with self.transaction() as cursor:
            cursor.execute('''UPDATE cleanup_settings SET enabled = %s, times = %s, directory = %s,
                              include_subdirectories = %s, version = version + 1, updated_at = clock_timestamp()
                              WHERE block = %s AND version = %s RETURNING *''',
                           (enabled, times, directory, subdirectories, block, version))
            result = cursor.fetchone()
            if result is None:
                raise CleanupConflict('Cấu hình vừa thay đổi. Hãy tải lại.')
            cursor.execute("SELECT id FROM cleanup_runs WHERE block = %s AND status = 'pending' "
                           "AND (source = 'schedule' OR block = 'external') FOR UPDATE", (block,))
            for row in cursor.fetchall():
                self.complete(cursor, row['id'], 'canceled', {}, 'Đã thay đổi cấu hình.')
            return result

    def enqueue(self, block, *, slot=None, version=None, keys=None):
        with self.transaction() as cursor:
            cursor.execute('SELECT * FROM cleanup_settings WHERE block = %s FOR UPDATE', (block,))
            settings = cursor.fetchone()
            if slot is not None and (not settings['enabled'] or settings['version'] != version):
                return None
            if block == 'external' and not settings['directory']:
                raise CleanupConflict('Hãy lưu thư mục trước khi tạo lượt xóa.')
            work = {'keys': keys} if block == 'forms' else {}
            if block == 'external':
                work = {key: settings[key] for key in ('directory', 'include_subdirectories')}
            run_id = str(uuid4())
            cursor.execute('''INSERT INTO cleanup_runs(id, block, scheduled_at, source, settings_version, work)
                              VALUES (%s,%s,%s,%s,%s,%s) ON CONFLICT (block, scheduled_at) DO NOTHING RETURNING id''',
                           (run_id, block, slot, 'schedule' if slot else 'admin', settings['version'], Json(work)))
            return run_id if cursor.fetchone() else None

    def claim_internal(self):
        with self.transaction() as cursor:
            cursor.execute('''UPDATE cleanup_runs SET status = 'running', started_at = now()
                              WHERE id = (SELECT id FROM cleanup_runs WHERE block <> 'external'
                              AND status = 'pending' ORDER BY created_at, id LIMIT 1 FOR UPDATE SKIP LOCKED)
                              RETURNING *''')
            return cursor.fetchone()

    def run(self, run_id):
        with self.transaction() as cursor:
            cursor.execute('''SELECT id, block, source, status, scheduled_at, started_at, finished_at, summary
                              FROM cleanup_runs WHERE id = %s''', (run_id,))
            return cursor.fetchone()

    @staticmethod
    def audit(cursor, run_id, status, path=None, reason=None, count=None, entry_id=None):
        entry_id = entry_id or str(uuid4())
        # clock_timestamp keeps the summary after its entries inside one transaction.
        cursor.execute('''INSERT INTO cleanup_log(id,run_id,path,status,reason,count,created_at)
                          VALUES (%s,%s,%s,%s,%s,%s,clock_timestamp()) ON CONFLICT (id) DO NOTHING''',
                       (entry_id, run_id, path, status, reason, count))
        return entry_id

    @classmethod
    def complete(cls, cursor, run_id, status, summary, reason=None):
        cursor.execute('UPDATE cleanup_runs SET status = %s, summary = %s, finished_at = now() WHERE id = %s',
                       (status, Json(summary), run_id))
        cls.audit(cursor, run_id, status, reason=reason)

    def finish_run(self, run_id, status, summary, reason=None):
        with self.transaction() as cursor:
            self.complete(cursor, run_id, status, summary, reason)

    def postpone(self, run_id, reason):
        # Nothing was deleted yet. Moving the run to the back lets other work go first.
        with self.transaction() as cursor:
            cursor.execute('''UPDATE cleanup_runs SET status = 'pending', started_at = NULL,
                              created_at = clock_timestamp() WHERE id = %s''', (run_id,))
            self.audit(cursor, run_id, 'error', reason=reason, entry_id=f'{run_id}:wait')

    def begin_form(self, run_id, path):
        with self.transaction() as cursor:
            return self.audit(cursor, run_id, 'deleting', path)

    def finish_form(self, entry_id, status, reason=None):
        with self.transaction() as cursor:
            cursor.execute("UPDATE cleanup_log SET status = %s, reason = %s WHERE id = %s AND status = 'deleting' "
                           'RETURNING path', (status, reason, entry_id))
            entry = cursor.fetchone()
            if entry and status == 'deleted':
                cursor.execute('DELETE FROM form_submissions WHERE output_file_path = %s', (entry['path'],))

    def interrupted_forms(self):
        with self.transaction() as cursor:
            cursor.execute("SELECT id, path FROM cleanup_log WHERE status = 'deleting'")
            return cursor.fetchall()

    def finish_interrupted(self):
        with self.transaction() as cursor:
            cursor.execute('''SELECT id FROM cleanup_runs AS r WHERE status = 'running' AND block <> 'external'
                              AND NOT EXISTS (SELECT 1 FROM cleanup_log WHERE run_id = r.id AND status = 'deleting')''')
            for row in cursor.fetchall():
                self.complete(cursor, row['id'], 'interrupted', {}, 'Tiến trình đã dừng giữa lượt. Xem kết quả từng mục.')

    def logs(self, block, page):
        with self.transaction() as cursor:
            cursor.execute('''SELECT count(*) AS total FROM cleanup_log AS l JOIN cleanup_runs AS r ON r.id = l.run_id
                              WHERE r.block = %s''', (block,))
            total = cursor.fetchone()['total']
            # Late agent results stay with their run, below its closing entry.
            cursor.execute('''SELECT l.*, r.source, r.summary, (l.path IS NULL AND l.status = r.status) AS is_summary
                              FROM cleanup_log AS l JOIN cleanup_runs AS r ON r.id = l.run_id WHERE r.block = %s
                              ORDER BY r.finished_at DESC NULLS FIRST, r.id, is_summary DESC,
                              l.created_at DESC, l.id DESC LIMIT %s OFFSET %s''',
                           (block, PAGE_SIZE, (page - 1) * PAGE_SIZE))
            return {'items': cursor.fetchall(), 'total': total, 'page': page, 'page_size': PAGE_SIZE}

    def retain_logs(self):
        with self.transaction() as cursor:
            cursor.execute("DELETE FROM cleanup_log WHERE created_at < now() - interval '90 days' "
                           "AND status <> 'deleting' AND run_id IN (SELECT id FROM cleanup_runs WHERE finished_at IS NOT NULL)")
            cursor.execute("DELETE FROM cleanup_runs WHERE finished_at < now() - interval '90 days' "
                           'AND NOT EXISTS (SELECT 1 FROM cleanup_log WHERE run_id = cleanup_runs.id)')

    def chat_counts(self):
        with self.transaction() as cursor:
            cursor.execute('''SELECT (SELECT count(*) FROM query_sessions) AS sessions,
                              (SELECT count(*) FROM query_logs) AS queries''')
            return cursor.fetchone()

    def clear_chat(self, run_id):
        with self.transaction() as cursor:
            cursor.execute('''SELECT session_id FROM query_sessions WHERE last_accessed <
                              (clock_timestamp() AT TIME ZONE 'UTC') - interval '30 minutes'
                              ORDER BY session_id FOR UPDATE SKIP LOCKED''')
            sessions = [row['session_id'] for row in cursor.fetchall()]
            cursor.execute('''INSERT INTO cleanup_session_mark(day, highest)
                              SELECT left(session_id,8), max(right(session_id,4)::int)
                              FROM (SELECT session_id FROM query_sessions UNION ALL SELECT session_id FROM query_logs) ids
                              WHERE session_id ~ '^[0-9]{8}_[0-9]{4}$' GROUP BY left(session_id,8)
                              ON CONFLICT (day) DO UPDATE SET highest = greatest(cleanup_session_mark.highest, EXCLUDED.highest)''')
            cursor.execute('''WITH removed AS (DELETE FROM query_logs WHERE session_id = ANY(%s)
                              OR session_id IS NULL RETURNING session_id)
                              SELECT session_id, count(*) AS n FROM removed GROUP BY session_id''', (sessions,))
            counts = {row['session_id']: row['n'] for row in cursor.fetchall()}
            cursor.execute('DELETE FROM query_sessions WHERE session_id = ANY(%s)', (sessions,))
            for session_id in sessions:
                self.audit(cursor, run_id, 'deleted', session_id, count=counts.get(session_id, 0))
            if None in counts:
                self.audit(cursor, run_id, 'deleted', reason='Truy vấn không gắn phiên.', count=counts[None])
            self.complete(cursor, run_id, 'done', {'sessions': len(sessions), 'queries': sum(counts.values())})

    def poll_agent(self, agent_id, validation):
        with self.transaction() as cursor:
            cursor.execute("SELECT * FROM cleanup_settings WHERE block = 'external' FOR UPDATE")
            settings = cursor.fetchone()
            valid_report = validation if validation and validation['version'] == settings['version'] else None
            cursor.execute('''INSERT INTO cleanup_agent(agent_id,settings_version,validation,file_count,reason)
                              VALUES (%s,%s,%s,%s,%s) ON CONFLICT (agent_id) DO UPDATE SET last_seen = now(),
                              settings_version = coalesce(EXCLUDED.settings_version, cleanup_agent.settings_version),
                              validation = CASE WHEN EXCLUDED.settings_version IS NULL THEN cleanup_agent.validation ELSE EXCLUDED.validation END,
                              file_count = CASE WHEN EXCLUDED.settings_version IS NULL THEN cleanup_agent.file_count ELSE EXCLUDED.file_count END,
                              reason = CASE WHEN EXCLUDED.settings_version IS NULL THEN cleanup_agent.reason ELSE EXCLUDED.reason END''',
                           (agent_id, valid_report and valid_report['version'], valid_report and valid_report['state'],
                            valid_report and valid_report['file_count'], valid_report and valid_report['reason']))
            work = {key: settings[key] for key in ('version', 'directory', 'include_subdirectories')}
            if not valid_report or not work['directory']:
                return {'settings': work, 'run': None}
            cursor.execute('''SELECT r.id, r.claimed_by, r.settings_version, r.source,
                              coalesce(a.last_seen < now() - interval '10 minutes', true) AS owner_gone
                              FROM cleanup_runs AS r LEFT JOIN cleanup_agent AS a ON a.agent_id = r.claimed_by
                              WHERE r.block = 'external' AND r.status = 'running' LIMIT 1''')
            running = cursor.fetchone()
            if running:
                action = external_run_action(running['claimed_by'], running['settings_version'], agent_id,
                                             settings['version'], running['owner_gone'])
                if action == 'wait' or action == 'resume' and valid_report['state'] != 'valid':
                    return {'settings': work, 'run': None}
                if action == 'resume':
                    return {'settings': work, 'run': {'id': running['id'], **work, 'source': running['source']}}
                self.complete(cursor, running['id'], 'interrupted', {}, 'App đã ngừng lượt này. Xem kết quả từng tệp.')
            if valid_report['state'] != 'valid':
                return {'settings': work, 'run': None}
            cursor.execute("SELECT * FROM cleanup_runs WHERE block = 'external' AND status = 'pending' "
                           'AND settings_version = %s ORDER BY created_at DESC, id DESC FOR UPDATE', (settings['version'],))
            pending = cursor.fetchall()
            if not pending:
                return {'settings': work, 'run': None}
            latest = pending[0]
            for row in pending[1:]:
                self.complete(cursor, row['id'], 'merged', {}, 'Đã gộp vào lượt mới nhất.')
            cursor.execute("UPDATE cleanup_runs SET status = 'running', claimed_by = %s, started_at = now() WHERE id = %s",
                           (agent_id, latest['id']))
            return {'settings': work, 'run': {'id': latest['id'], **work, 'source': latest['source']}}

    def agent_results(self, agent_id, run_id, entries, complete, contains_file):
        with self.transaction() as cursor:
            cursor.execute("SELECT * FROM cleanup_runs WHERE id = %s AND block = 'external' FOR UPDATE", (run_id,))
            run = cursor.fetchone()
            if run is None or run['claimed_by'] != agent_id:
                return None
            directory = run['work']['directory']
            accepted = []
            for entry in entries:
                if not contains_file(directory, entry['path']):
                    raise ValueError('Kết quả có đường dẫn ngoài thư mục đã giao.')
                cursor.execute('SELECT run_id,path,status,reason FROM cleanup_log WHERE id = %s', (entry['id'],))
                previous = cursor.fetchone()
                if previous is None and run['status'] in ('running', 'interrupted'):
                    self.audit(cursor, run_id, entry['status'], entry['path'], entry['reason'], entry_id=entry['id'])
                elif previous != {'run_id': run_id, **{key: entry[key] for key in ('path', 'status', 'reason')}}:
                    raise CleanupConflict('Mã kết quả đã dùng hoặc lượt đã hoàn tất.')
                accepted.append(entry['id'])
            if complete and run['status'] == 'running':
                cursor.execute('SELECT status, count(*) AS n FROM cleanup_log WHERE run_id = %s GROUP BY status', (run_id,))
                summary = {row['status']: row['n'] for row in cursor.fetchall()}
                self.complete(cursor, run_id, 'failed' if summary.get('error') else 'done', summary)
            return {'accepted': accepted, 'complete': complete or run['status'] != 'running'}
