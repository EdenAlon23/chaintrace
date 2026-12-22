from collections.abc import AsyncIterator, Callable
from contextlib import asynccontextmanager
from datetime import UTC, datetime
from typing import Annotated

import httpx
from fastapi import Depends, FastAPI, Request, status
from fastapi.responses import JSONResponse

from app.api.eth import router as eth_router
from app.chain.normalize import MalformedRecordError
from app.config import get_settings
from app.etherscan.client import EtherscanClient, EtherscanError, EtherscanUnavailableError
from app.etherscan.rate_limit import TokenBucket
from app.security import require_internal_token


def build_etherscan(
    transport: httpx.AsyncBaseTransport | None = None,
    now: Callable[[], datetime] | None = None,
) -> tuple[httpx.AsyncClient, EtherscanClient | None]:
    """One HTTP client and one token bucket per process: every request shares the 3 calls/s budget."""
    settings = get_settings()
    http = httpx.AsyncClient(timeout=settings.etherscan_timeout_seconds, transport=transport)
    key = settings.etherscan_api_key.get_secret_value() if settings.etherscan_api_key else ""
    if not key:
        return http, None
    client = EtherscanClient(
        http,
        api_key=key,
        bucket=TokenBucket(settings.etherscan_calls_per_second),
        base_url=settings.etherscan_base_url,
        max_attempts=settings.etherscan_max_attempts,
        now=now or (lambda: datetime.now(UTC)),
    )
    return http, client


@asynccontextmanager
async def lifespan(app: FastAPI) -> AsyncIterator[None]:
    get_settings()  # fail fast at start-up if the internal token is missing
    # Tests replace the network and the clock (cassette replay); production uses neither hook.
    http, client = build_etherscan(
        getattr(app.state, "etherscan_transport", None), getattr(app.state, "etherscan_clock", None)
    )
    app.state.etherscan = client
    try:
        yield
    finally:
        await http.aclose()


# Internal service: no public docs UI, so nothing about the API surface is exposed by default.
app = FastAPI(
    title="ChainTrace Analytics", docs_url=None, redoc_url=None, openapi_url=None, lifespan=lifespan
)
app.include_router(eth_router)


# Upstream problems map to gateway statuses, with short messages that never echo request URLs.
@app.exception_handler(EtherscanUnavailableError)
async def upstream_unavailable(_: Request, error: EtherscanUnavailableError) -> JSONResponse:
    return JSONResponse({"detail": str(error)}, status_code=status.HTTP_503_SERVICE_UNAVAILABLE)


@app.exception_handler(EtherscanError)
async def upstream_refused(_: Request, error: EtherscanError) -> JSONResponse:
    return JSONResponse({"detail": str(error)}, status_code=status.HTTP_502_BAD_GATEWAY)


@app.exception_handler(MalformedRecordError)
async def upstream_malformed(_: Request, error: MalformedRecordError) -> JSONResponse:
    return JSONResponse(
        {"detail": f"Unexpected data from Etherscan: {error}"}, status_code=status.HTTP_502_BAD_GATEWAY
    )


@app.get("/internal/v1/health")
def health() -> dict[str, str]:
    """Liveness probe for Docker Compose. Unauthenticated and reveals nothing."""
    return {"status": "ok"}


@app.get("/internal/v1/whoami")
def whoami(_: Annotated[None, Depends(require_internal_token)]) -> dict[str, str]:
    """Authenticated probe so tests and the API can verify the shared token end to end."""
    return {"caller": "chaintrace-api"}
