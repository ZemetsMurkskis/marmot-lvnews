from fastapi import FastAPI
from pydantic import BaseModel
from sentence_transformers import SentenceTransformer

app = FastAPI()

_TASK = "Retrieve news articles covering the same event"
_model: SentenceTransformer | None = None


def _get_model() -> SentenceTransformer:
    global _model
    if _model is None:
        _model = SentenceTransformer("intfloat/multilingual-e5-large-instruct")
    return _model


class EmbedRequest(BaseModel):
    texts: list[str]


class EmbedResponse(BaseModel):
    vectors: list[list[float]]


@app.post("/embed", response_model=EmbedResponse)
def embed(req: EmbedRequest) -> EmbedResponse:
    prompts = [f"Instruct: {_TASK}\nQuery: {t}" for t in req.texts]
    vecs = _get_model().encode(prompts, normalize_embeddings=True)
    return EmbedResponse(vectors=vecs.tolist())
