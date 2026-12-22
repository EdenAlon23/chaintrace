from functools import lru_cache

from pydantic import SecretStr
from pydantic_settings import BaseSettings, SettingsConfigDict


class Settings(BaseSettings):
    """Runtime configuration, read only from environment variables (never from the repo)."""

    model_config = SettingsConfigDict(env_prefix="ANALYTICS_", extra="ignore")

    # Shared secret the .NET API sends in X-Internal-Token. Required: the service refuses to start without it.
    internal_token: SecretStr
    # Optional at start-up so health checks work without it; chain endpoints answer 503 until it is set.
    etherscan_api_key: SecretStr | None = None
    etherscan_base_url: str = "https://api.etherscan.io/v2/api"
    # Free tier: 3 calls per second, 100,000 per day.
    etherscan_calls_per_second: float = 3.0
    etherscan_max_attempts: int = 5
    etherscan_timeout_seconds: float = 30.0


@lru_cache
def get_settings() -> Settings:
    return Settings()  # values come from the environment
