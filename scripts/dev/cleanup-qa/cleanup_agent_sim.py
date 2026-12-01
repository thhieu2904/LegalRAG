"""One-shot Windows simulator. Only its private .runtime fixture can be deleted."""

import argparse
from contextlib import contextmanager
import ctypes
from ctypes import wintypes
import json
import os
from pathlib import Path, PureWindowsPath
import stat
import subprocess
import tempfile
import time
from uuid import uuid4

from seed import request


RUNTIME = Path(__file__).resolve().parent / '.runtime'
STATE = RUNTIME / 'cleanup-agent-state.json'
VIRTUAL_DIRECTORY = PureWindowsPath(r'C:\Users\CleanupQA\Documents\Scans')
RUN_PREFIX = 'cleanup-agent-files-'
KEY = 'qa-agent-local-only'
INVALID_HANDLE = ctypes.c_void_p(-1).value


def api(path, payload, key=KEY):
    headers = {'Content-Type': 'application/json'}
    if key is not None:
        headers['X-Cleanup-Agent-Key'] = key
    status, _, raw = request(19001, '/cleanup-agent' + path, method='POST',
                             body=json.dumps(payload).encode(), headers=headers)
    return status, json.loads(raw)


def save(state):
    with tempfile.NamedTemporaryFile(mode='w', encoding='utf-8', dir=RUNTIME, delete=False) as file:
        json.dump(state, file, ensure_ascii=False)
        file.flush()
        os.fsync(file.fileno())
    os.replace(file.name, STATE)


@contextmanager
def windows_file(path, access):
    kernel = ctypes.WinDLL('kernel32', use_last_error=True)
    create = kernel.CreateFileW
    create.argtypes = [wintypes.LPCWSTR, wintypes.DWORD, wintypes.DWORD, wintypes.LPVOID,
                       wintypes.DWORD, wintypes.DWORD, wintypes.HANDLE]
    create.restype = wintypes.HANDLE
    close = kernel.CloseHandle
    close.argtypes = [wintypes.HANDLE]
    handle = create(str(path), access, 0, None, 3, 0x00200000, None)
    if handle == INVALID_HANDLE:
        raise ctypes.WinError(ctypes.get_last_error())
    try:
        yield kernel, handle
    finally:
        close(handle)


def make_old(path):
    ticks = int((time.time() - 7200 + 11644473600) * 10_000_000)
    stamp = wintypes.FILETIME(ticks & 0xFFFFFFFF, ticks >> 32)
    with windows_file(path, 0x0100) as (kernel, handle):
        kernel.SetFileTime.argtypes = [wintypes.HANDLE] + [ctypes.POINTER(wintypes.FILETIME)] * 3
        if not kernel.SetFileTime(handle, ctypes.byref(stamp), ctypes.byref(stamp), ctypes.byref(stamp)):
            raise ctypes.WinError(ctypes.get_last_error())


def prepare():
    RUNTIME.mkdir(parents=True, exist_ok=True)
    root = Path(tempfile.mkdtemp(prefix=RUN_PREFIX, dir=RUNTIME))
    outside = Path(tempfile.mkdtemp(prefix='cleanup-agent-outside-', dir=RUNTIME))
    (outside / 'must-stay.txt').write_text('QA sentinel', encoding='utf-8')
    (root / 'sub').mkdir()
    for name in ['ordinary.txt', 'readonly.txt', 'locked.txt', 'desktop.ini', 'Thumbs.db', 'new.txt', 'sub/inside.txt']:
        file = root / name
        file.write_text('Synthetic cleanup QA', encoding='utf-8')
        if name != 'new.txt':
            make_old(file)
    (root / 'readonly.txt').chmod(stat.S_IREAD)
    subprocess.run(['cmd.exe', '/d', '/c', 'mklink', '/J', str(root / 'junction'), str(outside)], check=True)
    state = {'root': str(root), 'outside': str(outside), 'agent_id': str(uuid4()), 'job': None}
    save(state)
    return state


def reparse(info):
    return bool(info.st_file_attributes & stat.FILE_ATTRIBUTE_REPARSE_POINT)


def checked_root(state):
    root = Path(state['root'])
    if root.parent.resolve() != RUNTIME.resolve() or not root.name.startswith(RUN_PREFIX) or reparse(root.lstat()):
        raise RuntimeError('Refusing any path outside the simulator fixture')
    return root.resolve(strict=True)


def candidates(root, include_subdirectories):
    for item in sorted(root.iterdir()):
        info = item.lstat()
        if reparse(info) or not stat.S_ISDIR(info.st_mode):
            yield item
        elif include_subdirectories:
            yield from candidates(item, True)


def remove_fixture_file(item, root):
    info = item.lstat()
    if reparse(info):
        return 'skipped', 'Symlink hoặc junction.'
    if not stat.S_ISREG(info.st_mode) or not item.resolve(strict=True).is_relative_to(root):
        return 'skipped', 'Không phải tệp thường trong thư mục QA.'
    if item.name.casefold() in {'desktop.ini', 'thumbs.db'}:
        return 'skipped', 'Tệp hệ thống.'
    if time.time() - max(info.st_mtime, info.st_birthtime) < 600:
        return 'skipped', 'Tệp tạo hoặc sửa dưới 10 phút.'
    try:
        with windows_file(item, 0x80000000):
            pass
    except OSError as error:
        if error.winerror in {32, 33}:
            return 'skipped', 'Tệp đang mở.'
        return 'error', f'Không mở được tệp ({error.winerror}).'
    if not info.st_mode & stat.S_IWRITE:
        item.chmod(stat.S_IWRITE)
    item.unlink()
    return 'deleted', None


def complete_local(state, root):
    job = state['job']
    if job['local_finished']:
        return
    entries = job['entries']
    attempted = set()
    for entry in entries:
        relative = PureWindowsPath(entry['path']).relative_to(VIRTUAL_DIRECTORY)
        attempted.add(relative)
        if entry['status'] == 'deleting':
            item = root.joinpath(*relative.parts)
            if os.path.lexists(item):
                entry.update(status='error', reason='App dừng trước khi xác nhận xóa. Tệp vẫn còn.')
            else:
                entry.update(status='deleted', reason='Đã đối chiếu khi mở lại app.')
            save(state)
    with windows_file(root / 'locked.txt', 0x80000000):
        for item in candidates(root, job['run']['include_subdirectories']):
            relative = PureWindowsPath(item.relative_to(root))
            if relative in attempted:
                continue
            entry = {'id': str(uuid4()), 'path': str(VIRTUAL_DIRECTORY / relative), 'status': 'deleting', 'reason': None}
            entries.append(entry)
            save(state)
            try:
                status, reason = remove_fixture_file(item, root)
            except OSError as error:
                status, reason = 'error', f'Không xóa được ({error.winerror}).'
            entry.update(status=status, reason=reason)
            save(state)
    job['local_finished'] = True
    save(state)


def run(hold, repeat):
    state = json.loads(STATE.read_text(encoding='utf-8')) if STATE.exists() else prepare()
    root = checked_root(state)
    agent_id = state['agent_id']
    if state['job'] is None or not state['job']['local_finished']:
        status, probe = api('/poll', {'agent_id': agent_id})
        assert status == 200, probe
        settings = probe['settings']
        matches = settings['directory'] == str(VIRTUAL_DIRECTORY)
        status, reply = api('/poll', {'agent_id': agent_id, 'validation': {
            'version': settings['version'], 'state': 'valid' if matches else 'invalid',
            'file_count': sum(stat.S_ISREG(item.lstat().st_mode) for item in candidates(root, settings['include_subdirectories'])) if matches else None,
            'reason': None if matches else 'Simulator chỉ nhận thư mục ảo của fixture QA.',
        }})
        assert status == 200, reply
        existing_job = state['job']
        if existing_job and (reply['run'] is None or reply['run']['id'] != existing_job['run']['id']):
            raise RuntimeError('App không còn được giao lượt đang dở. Giữ nhật ký và dừng thao tác tệp.')
        if reply['run'] is None:
            print(json.dumps({'run': None}, ensure_ascii=False))
            return
        assert matches and reply['run']['directory'] == str(VIRTUAL_DIRECTORY)
        if existing_job is None:
            state['job'] = {'run': reply['run'], 'entries': [], 'local_finished': False}
            save(state)
    complete_local(state, root)
    job = state['job']
    if hold:
        print(json.dumps({'pending_delivery': job['run']['id'], 'entries': job['entries']}, ensure_ascii=False))
        return
    route = f"/runs/{job['run']['id']}/results"
    payload = {'agent_id': agent_id, 'entries': job['entries'], 'complete': True}
    status, result = api(route, payload)
    assert status == 200 and result['complete'], (status, result)
    if repeat:
        assert api(route, payload) == (status, result)
    outside = Path(state['outside'])
    assert outside.parent == RUNTIME and (outside / 'must-stay.txt').read_text(encoding='utf-8') == 'QA sentinel'
    print(json.dumps({'run': job['run']['id'], 'entries': job['entries'], 'reply': result,
                      'repeated': repeat, 'outside_sentinel': True}, ensure_ascii=False))
    state['job'] = None
    save(state)


if __name__ == '__main__':
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument('--hold-results', action='store_true')
    parser.add_argument('--repeat-results', action='store_true')
    arguments = parser.parse_args()
    run(arguments.hold_results, arguments.repeat_results)
