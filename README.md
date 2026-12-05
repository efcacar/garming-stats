# Garmin Stats

Panel de estadísticas de entrenamiento de Garmin Connect, multiusuario: actividades con mapa y gráficas sincronizadas, zonas de FC, fitness (CTL/ATL/TSB), récords, sueño, peso, comparación de actividades y resumen semanal.

Cada usuario inicia sesión, conecta **su** cuenta de Garmin desde **Ajustes** y sus datos se guardan en PostgreSQL, separados por usuario. No se escribe nada en ficheros.

| Pieza | Tecnología |
| --- | --- |
| `frontend/` | Vue 3 + Quasar + Pinia + Tailwind v4 + ECharts + Leaflet |
| `backend/` | ASP.NET Core (.NET 10, minimal APIs) + EF Core + PostgreSQL + ASP.NET Identity |
| `garmin-auth/` | Microservicio interno (Python/FastAPI + `garminconnect`) **solo para el login de Garmin** |
| PostgreSQL 17 | Usuarios, ajustes, tokens cifrados, actividades, sueño, peso, material, récords |

> ¿Por qué un microservicio Python? El login de Garmin está protegido por Cloudflare/WAF y exige imitar la huella TLS de un cliente móvil; en .NET no hay forma fiable de hacerlo. Ese servicio **solo** hace el login (y el MFA) y devuelve los tokens: toda la sincronización posterior va directa desde .NET contra la API de Garmin con el token.

---

## Arranque con Docker

```bash
cp .env.example .env
# rellena las 3 claves (los comandos están en el propio .env.example)
docker compose up -d --build
```

Abre <http://localhost:8080>. La **primera cuenta** que se crea es la de administrador; a partir de ahí **el registro es solo por invitación** (ver abajo). Ve a **Ajustes → Cuenta de Garmin** y conecta.

Solo se publica el contenedor `web` (en `127.0.0.1`). La base de datos y el servicio de login de Garmin viven en una red interna sin puertos expuestos. **Para uso real pon delante un proxy con TLS** (Caddy, Traefik, nginx…): la cookie de sesión de producción es `Secure` + `__Host-` y los navegadores solo la aceptan por HTTPS (o `http://localhost`). Ajusta `PUBLIC_ORIGIN` a la URL pública.

## Desarrollo

```bash
# 1. PostgreSQL de desarrollo (puerto 55432 para no chocar con otros)
docker run -d --name garminstats-pg -p 55432:5432 -e POSTGRES_USER=garmin -e POSTGRES_PASSWORD=garmin_dev -e POSTGRES_DB=garminstats postgres:17-alpine

# 2. Servicio de login de Garmin
cd garmin-auth && python3 -m venv .venv && . .venv/bin/activate && pip install -r requirements.txt
GARMIN_AUTH_SECRET=dev-only-shared-secret-change-me-0123456789 uvicorn main:app --port 8001

# 3. API (aplica las migraciones al arrancar)
cd backend && dotnet run --project src/GarminStats.Api --urls http://localhost:5080

# 4. Frontend (proxy de /api → :5080)
cd frontend && npm install && npm run dev      # http://localhost:9000
```

Tests del backend (usan una BD temporal por test y un Garmin simulado): `cd backend && dotnet test`.
Frontend: `npm run typecheck` · `npm run build`.

## Acceso: invitaciones y sesión

- **Registro solo por invitación.** El administrador crea invitaciones en **Ajustes → Invitaciones** y comparte el enlace. Cada invitación es de **un solo uso**, está **ligada al email** indicado y **caduca a los 7 días**; en la BD solo se guarda su hash y el enlace se muestra una vez. Sin invitación válida el registro devuelve 403.
- **No tienes que iniciar sesión cada vez.** La sesión usa dos cookies `HttpOnly` + `SameSite=Strict`: una de acceso de **15 minutos** y un **refresh token** de 30 días que se renueva solo y en silencio al caducar la de acceso. El refresh token **rota** en cada uso (si se reutiliza uno ya usado, se asume robo y se revoca toda la sesión), caduca a los 30 días sin uso y como máximo a los 90 días desde el login, solo viaja a `/api/auth`, y en la BD únicamente se guarda su hash. Al cerrar sesión o cambiar la contraseña se revocan. Ningún token es accesible desde JavaScript.

## Cómo se sincroniza

- **Sincronizar** (Ajustes o botón del menú): descarga lo nuevo — actividades, detalle (muestras, vueltas, zonas, ruta, material), sueño, peso, material, récords y umbrales.
- **Refresco individual**: botón ↻ en la página de una actividad; vuelve a descargar solo esa actividad.
- **Refresco desde fuera**: en Ajustes → *Refresco desde fuera* genera un token personal y llama desde un cron, un atajo, etc.:

  ```bash
  curl -X POST https://tu-dominio/api/external/sync -H "Authorization: Bearer gs_xxxxxxxx"
  ```

  Solo trae las actividades que **aún no están** en el sistema (y completa detalles pendientes). El token se muestra una vez, en la base de datos solo se guarda su hash SHA-256, y se puede revocar.

Las sincronizaciones se serializan por usuario (bloqueo atómico en BD), se espacian con pausas de cortesía y respetan el límite de Garmin (429).

## Seguridad

- **La contraseña de Garmin no se guarda nunca.** Se usa una vez para el login y se descarta; solo se conservan los tokens de sesión.
- Los tokens de Garmin se cifran con **AES-256-GCM** (clave en `GARMIN_TOKEN_ENCRYPTION_KEY`, fuera de la BD, con *key id* para rotarla y el id de usuario como dato autenticado). Un volcado de la BD no sirve sin esa clave.
- Las claves de la cookie de sesión (Data Protection) también viven en la BD, cifradas con la misma clave: no hay ficheros ni claves legibles en un volcado.
- Contraseñas con PBKDF2 (Identity), mínimo 12 caracteres, bloqueo tras 5 intentos fallidos (15 min).
- Cookie `HttpOnly`, `SameSite=Strict`, `Secure`, prefijo `__Host-`; protección CSRF (cabecera `X-Requested-With` + comprobación de `Origin`); limitación de ritmo por IP/usuario en login, conexión Garmin, sincronización y refresco externo.
- Cabeceras de seguridad y CSP estricta (solo se permiten los tiles de mapa), contenedores sin privilegios, sistema de ficheros de solo lectura y `cap_drop: ALL`.
- El servicio de login de Garmin exige un secreto compartido, no guarda estado en disco y no tiene puertos publicados.
- Los datos de cada usuario se filtran siempre por su id; las sesiones MFA pendientes están ligadas al usuario que las inició.

### Rotar la clave de cifrado

Añade una clave nueva (`Security__EncryptionKeys__k2`), cambia `Security__ActiveKeyId` a `k2` y conserva `k1` mientras haya datos cifrados con ella. Si pierdes todas las claves, los usuarios solo tienen que volver a conectar su Garmin.

## Estado y límites conocidos

- El login real contra Garmin (incluido el MFA) **no se ha probado con una cuenta real**; la sincronización y el flujo completo están cubiertos por tests con un Garmin simulado. Si Garmin cambia su flujo de login, se actualiza `garmin-auth/requirements.txt` (`garminconnect`) sin tocar el resto.
- El backend usa la API no oficial de Garmin Connect, que puede cambiar sin aviso.
- La interfaz se ha comprobado con `vue-tsc`, el build de producción y peticiones a través de nginx; no hay tests automáticos de navegador.
