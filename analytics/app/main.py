from typing import Annotated

from fastapi import Depends, FastAPI

from app.security import require_internal_token

# Internal service: no public docs UI, so nothing about the API surface is exposed by default.
app = FastAPI(title="ChainTrace Analytics", docs_url=None, redoc_url=None, openapi_url=None)


@app.get("/internal/v1/health")
def health() -> dict[str, str]:
    """Liveness probe for Docker Compose. Unauthenticated and reveals nothing."""
    return {"status": "ok"}


@app.get("/internal/v1/whoami")
def whoami(_: Annotated[None, Depends(require_internal_token)]) -> dict[str, str]:
    """Authenticated probe so tests and the API can verify the shared token end to end."""
    return {"caller": "chaintrace-api"}
