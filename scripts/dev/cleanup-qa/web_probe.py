"""Database-backed checks for cleanup recovery, retention and row locking."""

import argparse
from datetime import datetime, timedelta
from uuid import uuid4

from browser_web import VN, admin, compose, wait_for
from browser import objects, report
from seed import DOCX_MIME, database, docx_fixture, upload


def completed_run(path, body=None):
    status, reply = admin(path, 'POST', body)
    assert status == 202
    run_id = reply['id']
    def finished():
        status, result = admin(f'/runs/{run_id}')
        assert status == 200
        return result if result['status'] == 'done' else None
    return wait_for(finished)


def chat_lock():
    label = 'cleanup-qa-lock-' + str(uuid4())
    query_id, orphan_id = uuid4(), uuid4()
    with database() as db:
        db.execute("INSERT INTO query_sessions(session_id,last_accessed) VALUES (%s,(now() AT TIME ZONE 'UTC') - interval '2 hours')", (label,))
        db.execute("INSERT INTO query_logs(id, session_id, query_text) VALUES (%s,%s,'QA lock fixture'),(%s,NULL,'QA no-session fixture')",
                   (query_id, label, orphan_id))
    with database() as locked:
        locked.execute('SELECT session_id FROM query_sessions WHERE session_id=%s FOR UPDATE', (label,)).fetchone()
        first = completed_run('/run/chat')
        assert first['summary']['queries'] >= 1
        assert locked.execute('SELECT EXISTS (SELECT FROM query_sessions WHERE session_id=%s)', (label,)).fetchone()[0]
        assert locked.execute('SELECT EXISTS (SELECT FROM query_logs WHERE id=%s)', (query_id,)).fetchone()[0]
        assert not locked.execute('SELECT EXISTS (SELECT FROM query_logs WHERE id=%s)', (orphan_id,)).fetchone()[0]
    second = completed_run('/run/chat')
    assert second['summary']['sessions'] >= 1
    with database() as db:
        assert not db.execute('SELECT EXISTS (SELECT FROM query_sessions WHERE session_id=%s)', (label,)).fetchone()[0]
        assert not db.execute('SELECT EXISTS (SELECT FROM query_logs WHERE id=%s)', (query_id,)).fetchone()[0]
    report('chat-lock-and-unattached-log', skipped_locked=True, deleted_unattached=True, removed_after_unlock=True)


def recovery():
    prefix = 'user_forms/qa-recovery'
    stay = upload(prefix, 'stays.docx', docx_fixture('QA incomplete delete'), DOCX_MIME)
    gone = prefix + '/already-gone.docx'
    run_id, old_run, stayed_log, gone_log, old_log = [str(uuid4()) for _ in range(5)]
    compose('stop', 'admin-service')
    try:
        with database() as db:
            db.execute("INSERT INTO cleanup_runs(id,block,source,status,settings_version,started_at) "
                       "VALUES (%s,'forms','admin','running',1,now())", (run_id,))
            db.execute("INSERT INTO cleanup_log(id,run_id,path,status) VALUES (%s,%s,%s,'deleting'),(%s,%s,%s,'deleting')",
                       (stayed_log, run_id, stay, gone_log, run_id, gone))
            db.execute("INSERT INTO cleanup_runs(id,block,source,status,settings_version,finished_at) "
                       "VALUES (%s,'forms','admin','done',1,now()-interval '91 days')", (old_run,))
            db.execute("INSERT INTO cleanup_log(id,run_id,status,created_at) VALUES (%s,%s,'done',now()-interval '91 days')",
                       (old_log, old_run))
    finally:
        compose('up', '-d', '--no-deps', '--no-build', '--pull', 'never', '--wait', 'admin-service')

    def reconciled():
        with database() as db:
            status = db.execute('SELECT status FROM cleanup_runs WHERE id=%s', (run_id,)).fetchone()
            return status and status[0] == 'interrupted'

    wait_for(reconciled)
    with database() as db:
        results = dict(db.execute('SELECT id,status FROM cleanup_log WHERE id = ANY(%s)', ([stayed_log,gone_log,old_log],)))
    assert results == {stayed_log: 'error', gone_log: 'deleted'}, results
    assert stay in objects('user_forms') and gone not in objects('user_forms')
    rows = admin('/logs?block=forms')[1]['items']
    assert any(row['created_at'].endswith('+00:00') or row['created_at'].endswith('Z') for row in rows)
    report('recovery-and-retention', results=results, synthetic_interruption=True, older_than_90_days_removed=True,
           timestamps_have_offset=True, survivor_untouched=True)


def external_coalescing():
    # Simulate configured slots missed while the agent was offline. Only test rows and no filesystem are touched here.
    settings = admin('/settings/external')[1]
    older_id, newer_id = [str(uuid4()) for _ in range(2)]
    now = datetime.now(VN).replace(second=0, microsecond=0)
    work = f"{settings['directory']}"
    with database() as db:
        db.execute("INSERT INTO cleanup_runs(id,block,source,settings_version,scheduled_at,created_at,work) "
                   "VALUES (%s,'external','schedule',%s,%s,now()-interval '2 minutes',jsonb_build_object('directory',%s::text,'include_subdirectories',true)),"
                   "(%s,'external','schedule',%s,%s,now(),jsonb_build_object('directory',%s::text,'include_subdirectories',true))",
                   (older_id, settings['version'], now-timedelta(minutes=2), work, newer_id, settings['version'], now-timedelta(minutes=1), work))
    from cleanup_agent_sim import api
    agent_id = str(uuid4())
    payload = {'agent_id': agent_id, 'validation': {'version': settings['version'], 'state': 'valid', 'file_count': 0}}
    status, result = api('/poll', payload)
    assert status == 200 and result['run']['id'] == newer_id
    assert api('/poll', payload)[1]['run']['id'] == newer_id
    assert api('/runs/' + newer_id + '/results', {'agent_id': agent_id, 'entries': [], 'complete': True})[0] == 200
    assert api('/poll', payload)[1]['run'] is None
    assert admin('/runs/' + older_id)[1]['status'] == 'merged'
    report('external-missed-slots', claimed=newer_id, merged=older_id, retry_same_id=True, new_claim_after_complete=False)


def clear_submission():
    key = 'user_forms/qa-api-save/qa-direct-save.docx'
    with database() as db:
        assert db.execute('SELECT count(*) FROM form_submissions WHERE output_file_path=%s', (key,)).fetchone()[0] == 1
    assert key in objects('user_forms')
    side = {prefix: objects(prefix) for prefix in ('documents', 'forms')}
    done = completed_run('/forms/delete', {'keys': [key]})
    assert done['summary'] == {'deleted': 1, 'error': 0}
    assert key not in objects('user_forms') and all(objects(prefix) == keys for prefix, keys in side.items())
    with database() as db:
        assert db.execute('SELECT count(*) FROM form_submissions WHERE output_file_path=%s', (key,)).fetchone()[0] == 0
    report('form-submission-audit', key=key, object_deleted=True, submission_deleted=True)


if __name__ == '__main__':
    probes = {'chat-lock': chat_lock, 'recovery': recovery, 'external-coalescing': external_coalescing,
              'clear-submission': clear_submission}
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument('cases', nargs='+', choices=probes)
    for name in parser.parse_args().cases:
        probes[name]()
