"""
Garmin login microservice.

Does ONE thing: turn (email, password[, MFA code]) into Garmin DI OAuth tokens. The modern Garmin SSO needs
browser-like TLS impersonation (curl_cffi), which .NET cannot do, so only the login handshake lives here.

Security properties:
- Stateless on disk: never writes tokens, credentials or logs request bodies. Pending MFA sessions live in memory
  (5 min TTL) and are dropped after use.
- Not published outside the Docker network; every call needs the shared secret (constant-time compare).
- The password is only held in memory for the duration of the call and is never returned.
"""
from __future__ import annotations

import hmac
import os
import secrets
import threading
import time

from fastapi import Depends, FastAPI, Header, HTTPException
from pydantic import BaseModel, Field

import garminconnect

SECRET = os.environ.get("GARMIN_AUTH_SECRET", "")
if len(SECRET) < 32:
    raise SystemExit("GARMIN_AUTH_SECRET must be set (>= 32 chars).")

MFA_TTL_SECONDS = 300
MAX_PENDING = 50

app = FastAPI(docs_url=None, redoc_url=None, openapi_url=None)
_pending: dict[str, tuple[float, garminconnect.Garmin, object]] = {}
_lock = threading.Lock()


def require_secret(x_internal_secret: str = Header(default="")) -> None:
    if not hmac.compare_digest(x_internal_secret.encode(), SECRET.encode()):
        raise HTTPException(status_code=401, detail="unauthorized")


class LoginIn(BaseModel):
    email: str = Field(min_length=3, max_length=254)
    password: str = Field(min_length=1, max_length=256, repr=False)


class MfaIn(BaseModel):
    sessionId: str = Field(min_length=10, max_length=100)
    code: str = Field(min_length=4, max_length=12, pattern=r"^[0-9A-Za-z]+$", repr=False)


def _purge() -> None:
    now = time.time()
    for key in [k for k, (exp, _, _) in _pending.items() if exp < now]:
        _pending.pop(key, None)


def _fail(e: Exception) -> HTTPException:
    if isinstance(e, garminconnect.GarminConnectAuthenticationError):
        return HTTPException(status_code=401, detail="Credenciales de Garmin incorrectas.")
    if isinstance(e, garminconnect.GarminConnectTooManyRequestsError):
        return HTTPException(status_code=429, detail="Garmin limita los intentos. Espera unos minutos.")
    return HTTPException(status_code=502, detail="No se pudo completar el inicio de sesión con Garmin.")


@app.get("/health")
def health() -> dict:
    return {"ok": True}


@app.post("/login", dependencies=[Depends(require_secret)])
def login(body: LoginIn) -> dict:
    api = garminconnect.Garmin(body.email, body.password, return_on_mfa=True)
    try:
        status, state = api.login()
    except Exception as e:  # noqa: BLE001 - mapped to a safe public message
        raise _fail(e) from None
    if status == "needs_mfa":
        with _lock:
            _purge()
            if len(_pending) >= MAX_PENDING:
                raise HTTPException(status_code=429, detail="Demasiados inicios de sesión pendientes.")
            session_id = secrets.token_urlsafe(32)
            _pending[session_id] = (time.time() + MFA_TTL_SECONDS, api, state)
        return {"status": "mfa_required", "sessionId": session_id}
    return {"status": "ok", "tokens": api.client.dumps()}


@app.post("/mfa", dependencies=[Depends(require_secret)])
def mfa(body: MfaIn) -> dict:
    with _lock:
        _purge()
        entry = _pending.get(body.sessionId)
    if entry is None:
        raise HTTPException(status_code=410, detail="La verificación ha caducado. Inicia el proceso de nuevo.")
    _, api, state = entry
    try:
        api.resume_login(state, body.code)
    except garminconnect.GarminConnectAuthenticationError:
        # Wrong code: keep the pending session so the user can retry.
        raise HTTPException(status_code=401, detail="Código de verificación incorrecto.") from None
    except Exception as e:  # noqa: BLE001
        with _lock:
            _pending.pop(body.sessionId, None)
        raise _fail(e) from None
    with _lock:
        _pending.pop(body.sessionId, None)
    return {"status": "ok", "tokens": api.client.dumps()}
