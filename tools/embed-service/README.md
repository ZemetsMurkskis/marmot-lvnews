# embed-service

Local sidecar for `intfloat/multilingual-e5-large-instruct` (1024-dim).
Called by `SidecarEmbeddingProvider` via `POST /embed`.

## Run

```
cd tools/embed-service
pip install -r requirements.txt
python -m uvicorn main:app --host 0.0.0.0 --port 8000
```

Model weights (~2.2 GB) download on first start. Subsequent starts are instant.

## API

`POST /embed`  
Body: `{"texts": ["string", ...]}`  
Response: `{"vectors": [[float, ...], ...]}`
