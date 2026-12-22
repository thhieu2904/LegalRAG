import re
from urllib.parse import urlsplit
from typing import Annotated, Literal, Union
from uuid import UUID

from pydantic import BaseModel, Field, field_validator, model_validator

TAB_NAMES = ('Văn bản thường gặp', 'Cổng Dịch vụ công', 'Chat AI', 'Tra cứu hồ sơ', 'Thủ tục niêm yết', 'Video hướng dẫn')
VIDEO_TYPES = {'video/mp4': 'mp4', 'video/webm': 'webm'}
MAX_VIDEO_BYTES = 100 * 1024 * 1024  # storage-service refuses larger files

SlideId = Annotated[str, Field(min_length=1, max_length=64, pattern=r'^[A-Za-z0-9_-]+$')]
Title = Annotated[str, Field(min_length=1, max_length=120)]
Seconds = Annotated[int, Field(ge=5, le=600)]


class QrSlide(BaseModel):
    id: SlideId
    kind: Literal['qr']
    enabled: bool = True
    title: Title
    seconds: Seconds = 30


class VideoSlide(BaseModel):
    id: SlideId
    kind: Literal['video']
    enabled: bool = True
    title: Title
    video_id: UUID | None = None
    # 0 = advance when the video ends.
    max_seconds: int = Field(default=0, ge=0, le=3600)
    sound: bool = False


class FeatureSlide(BaseModel):
    id: SlideId
    kind: Literal['feature']
    enabled: bool = True
    title: Title
    description: str = Field(default='', max_length=400)
    points: list[Annotated[str, Field(max_length=120)]] = Field(default_factory=list, max_length=5)
    tab_name: Literal[TAB_NAMES] = 'Chat AI'
    icon: Literal['chat', 'portal', 'dvc', 'lookup', 'form'] = 'chat'
    image: Literal['', 'chat', 'portal', 'portal-full'] = ''
    seconds: Seconds = 12


Slide = Annotated[Union[QrSlide, VideoSlide, FeatureSlide], Field(discriminator='kind')]


class Procedure(BaseModel):
    id: SlideId
    name: Annotated[str, Field(min_length=1, max_length=160)]
    group: Literal['civil', 'certification', 'business', 'land']
    url: Annotated[str, Field(max_length=2000)]
    selected: bool
    custom: bool

    @field_validator('name', 'url', mode='before')
    @classmethod
    def trim(cls, value):
        return value.strip() if isinstance(value, str) else value

    @field_validator('url')
    @classmethod
    def https_domain(cls, value: str) -> str:
        try:
            url = urlsplit(value)
            port = url.port
            domain = (url.hostname or '').rstrip('.').encode('idna').decode('ascii')
            labels = domain.split('.')
            if (url.scheme == 'https' and url.username is None and url.password is None
                    and len(value.encode('utf-8')) <= 2000
                    and (port is None or port > 0) and len(domain) <= 253 and len(labels) >= 2
                    and not re.search(r'[\s\x00-\x1f\x7f\\]', value)
                    and not re.fullmatch(r'(?:[0-9]+|0x[0-9a-f]+)', labels[-1])
                    and all(re.fullmatch(r'[a-z0-9](?:[a-z0-9-]{0,61}[a-z0-9])?', label) for label in labels)):
                return value
        except (ValueError, UnicodeError):
            pass
        raise ValueError('Liên kết phải dùng HTTPS, có tên miền và không chứa thông tin đăng nhập.')


class IdleConfig(BaseModel):
    enabled: bool = True
    # Admins enter minutes. The kiosk first asks "Bạn còn đang sử dụng?" for ask_seconds.
    idle_minutes: int = Field(default=2, ge=1, le=120)
    ask_seconds: int = Field(default=20, ge=10, le=120)
    procedures: list[Procedure] | None = Field(default=None, max_length=200)
    slides: list[Slide] = Field(default_factory=list, max_length=30)

    @model_validator(mode='after')
    def unique_ids(self):
        ids = [slide.id for slide in self.slides]
        if len(ids) != len(set(ids)):
            raise ValueError('Mỗi slide cần một mã riêng.')
        if self.procedures is not None and len({p.id for p in self.procedures}) != len(self.procedures):
            raise ValueError('Mỗi thủ tục cần một mã riêng.')
        return self

    def video_ids(self) -> set[str]:
        return {str(s.video_id) for s in self.slides if isinstance(s, VideoSlide) and s.video_id}


class ConfigUpdate(BaseModel):
    version: int = Field(ge=0)
    config: IdleConfig


class VideoRename(BaseModel):
    name: Annotated[str, Field(min_length=1, max_length=120)]

    @field_validator('name')
    @classmethod
    def strip(cls, value: str) -> str:
        value = value.strip()
        if not value:
            raise ValueError('Tên video không được để trống.')
        return value


DEFAULT_CONFIG = IdleConfig(slides=[
    QrSlide(id='qr', kind='qr', title='Bảng QR'),
    VideoSlide(id='video', kind='video', title='Video hướng dẫn'),
    FeatureSlide(id='feature-chat', kind='feature', title='Chat AI pháp luật', icon='chat', image='chat', tab_name='Chat AI',
                 description='Hỏi bằng lời nói hoặc gõ chữ. AI trả lời dựa trên văn bản pháp luật và chỉ rõ nguồn trích dẫn.',
                 points=['Nói tiếng Việt, AI tự đọc câu trả lời', 'Gợi ý biểu mẫu và điền sẵn từ CCCD',
                         'Xem văn bản tham khảo ngay trong câu trả lời']),
    FeatureSlide(id='feature-portal', kind='feature', title='Thủ tục thường gặp', icon='portal', image='portal',
                 tab_name='Văn bản thường gặp',
                 description='Tìm nhanh 20 thủ tục hay làm nhất tại xã, xem giấy tờ cần chuẩn bị và cách thực hiện.',
                 points=['Tìm theo tên, có dấu hoặc không dấu', 'Chia theo nhóm Hộ tịch, Chứng thực, Kinh doanh, Đất đai',
                         'Mở thẳng trang thủ tục trên Cổng Dịch vụ công']),
    FeatureSlide(id='feature-dvc', kind='feature', title='Nộp hồ sơ trực tuyến', icon='dvc', image='portal-full',
                 tab_name='Cổng Dịch vụ công',
                 description='Đăng nhập VNeID trên Cổng Dịch vụ công Quốc gia để nộp hồ sơ ngay tại kiosk.',
                 points=['Không cần xếp hàng chờ nộp giấy', 'Thông tin được xóa khi bạn rời kiosk',
                         'Tra cứu tiến độ ở tab Tra cứu hồ sơ']),
])
