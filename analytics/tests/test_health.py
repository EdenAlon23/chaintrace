from fastapi.testclient import TestClient

from tests.conftest import TEST_TOKEN


def test_health_is_public(client: TestClient) -> None:
    response = client.get("/internal/v1/health")
    assert response.status_code == 200
    assert response.json() == {"status": "ok"}


def test_protected_endpoint_rejects_missing_token(client: TestClient) -> None:
    assert client.get("/internal/v1/whoami").status_code == 401


def test_protected_endpoint_rejects_wrong_token(client: TestClient) -> None:
    response = client.get("/internal/v1/whoami", headers={"X-Internal-Token": "wrong"})
    assert response.status_code == 401


def test_protected_endpoint_accepts_correct_token(client: TestClient) -> None:
    response = client.get("/internal/v1/whoami", headers={"X-Internal-Token": TEST_TOKEN})
    assert response.status_code == 200


def test_openapi_docs_are_not_exposed(client: TestClient) -> None:
    assert client.get("/docs").status_code == 404
    assert client.get("/openapi.json").status_code == 404
