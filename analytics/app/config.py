from functools import lru_cache

from pydantic import SecretStr
from pydantic_settings import BaseSettings, SettingsConfigDict


class Settings(BaseSettings):
    """Runtime configuration, read only from environment variables (never from the repo)."""

    model_config = SettingsConfigDict(env_prefix="ANALYTICS_", extra="ignore")

    # Shared secret the .NET API sends in X-Internal-Token. Required: the service refuses to start without it.
    internal_token: SecretStr
    etherscan_api_key: SecretStr | None = None
    etherscan_base_url: str = "https://api.etherscan.io/v2/api"
    etherscan_calls_per_second: float = 3.0


@lru_cache
def get_settings() -> Settings:
    return Settings()  # values come from the environment
