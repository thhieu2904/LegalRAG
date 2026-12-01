FROM python:3.11-slim
ENV PYTHONUNBUFFERED=1 PYTHONDONTWRITEBYTECODE=1 PIP_DISABLE_PIP_VERSION_CHECK=1
WORKDIR /app

RUN apt-get update && apt-get install -y --no-install-recommends \
    libzbar0 libzbar-dev libgl1 libglib2.0-0 libsm6 libxext6 libxrender1 curl \
    && rm -rf /var/lib/apt/lists/*

COPY form-service/requirements.txt ./
RUN pip install --no-cache-dir -r requirements.txt && useradd -m -u 1000 appuser
COPY --chown=appuser:appuser form-service/src ./src
COPY --chown=appuser:appuser form-service/main.py form-service/config.py ./
COPY --chown=appuser:appuser form-service/tests/*.py ./tests/
COPY ["thesis/refs/forms/Giấy đăng ký khai sinh.docx", "/test-templates/birth.docx"]

USER appuser
CMD ["python", "-m", "uvicorn", "main:app", "--host", "0.0.0.0", "--port", "8015"]
