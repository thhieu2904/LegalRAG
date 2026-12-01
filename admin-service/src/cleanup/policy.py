import re
from datetime import datetime, time, timedelta, timezone


VIETNAM = timezone(timedelta(hours=7))
PREFIX = 'user_forms/'
PAGE_SIZE = 20
PREVIEW_LIMIT = 10 * 1024 * 1024
BLOCKS = ('forms', 'external', 'chat')
USER_ROOTS = {'desktop', 'documents', 'downloads', 'pictures', 'videos', 'music'}
BLOCKED_NAMES = {'appdata', '.git', '.ssh', '.docker'}
SYSTEM_ROOTS = {'windows', 'program files', 'program files (x86)', 'programdata',
                'legalrag', 'legalrag-source', 'legalrag-desktop', 'docker', 'dockerdesktop',
                'windows.old', '$windows.~bt', '$windows.~ws', '$recycle.bin', 'system volume information',
                'recovery', 'boot', 'perflogs', 'documents and settings'}
RESERVED = re.compile(r'^(con|prn|aux|nul|com[1-9¹²³]|lpt[1-9¹²³])(?:\.|$)', re.IGNORECASE)
CLOCK_TIME = re.compile(r'(?:[01][0-9]|2[0-3]):[0-5][0-9]')


def form_key(key: str) -> str:
    if (not key.startswith(PREFIX) or not key[len(PREFIX):] or {'.', '..'}.intersection(key.split('/'))
            or '\\' in key or '\0' in key):
        raise ValueError('Chỉ được thao tác với tệp trong user_forms/.')
    return key


def is_onedrive(name: str) -> bool:
    return name == 'onedrive' or name.startswith('onedrive - ')


def windows_directory(path: str) -> tuple[str, bool]:
    path = path.strip().replace('/', '\\')
    if not re.fullmatch(r'[A-Za-z]:\\[^\x00-\x1f<>:"|?*]+', path):
        raise ValueError('Nhập đường dẫn tuyệt đối trên ổ đĩa Windows cục bộ.')
    drive = path[:2].upper()
    parts = [part for part in path[3:].split('\\') if part]
    if not parts or any(part in {'.', '..'} or part.endswith((' ', '.')) or RESERVED.match(part)
                        or re.search(r'~[0-9]+(?:\.|$)', part) for part in parts):
        raise ValueError('Đường dẫn chứa thành phần bị chặn hoặc là gốc ổ đĩa.')
    names = [part.casefold() for part in parts]
    if names[0] in SYSTEM_ROOTS or BLOCKED_NAMES.intersection(names):
        raise ValueError('Đường dẫn thuộc thư mục hệ thống, ứng dụng hoặc dữ liệu được bảo vệ.')
    # Windows may redirect Desktop, Documents and Pictures into OneDrive.
    personal = names[2:] if names[0] == 'users' else names
    if personal and is_onedrive(personal[0]):
        personal = personal[1:]
    if not personal or len(personal) == 1 and personal[0] in USER_ROOTS:
        raise ValueError('Không được chọn thư mục người dùng hoặc thư mục cá nhân cấp cao nhất.')
    if any(name in {'docker', 'dockerdesktop', 'docker desktop', 'trung tam hcc long phu',
                   'trung tâm hcc long phú'} for name in names):
        raise ValueError('Thư mục dữ liệu Docker hoặc thư mục cài ứng dụng bị chặn.')
    return drive + '\\' + '\\'.join(parts), any(map(is_onedrive, names))


def contains_file(directory: str, file_path: str) -> bool:
    # The directory was vetted when saved. Files inside it may have any valid Windows name.
    root, path = directory + '\\', file_path.replace('/', '\\')
    relative = path[len(root):]
    return (path[:len(root)].casefold() == root.casefold() and not re.search(r'[\x00-\x1f<>:"|?*]', relative)
            and not {'', '.', '..'}.intersection(relative.split('\\')))


def external_run_action(claimed_by: str, run_version: int, agent_id: str, version: int, owner_gone: bool) -> str:
    if claimed_by == agent_id:
        return 'resume' if run_version == version else 'abandon'
    return 'abandon' if owner_gone else 'wait'


def schedule_slot(times: list[str], now: datetime, updated_at: datetime) -> datetime | None:
    local = now.astimezone(VIETNAM)
    candidates = [datetime.combine(local.date(), time.fromisoformat(value), VIETNAM) for value in times]
    latest = max((value if value <= local else value - timedelta(days=1) for value in candidates), default=None)
    if latest is not None and latest > updated_at:
        return latest.astimezone(timezone.utc)
    return None
