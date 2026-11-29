# Garmin Stats

Panel personal para ver tus estadísticas de entrenamiento de Garmin Connect: actividades, mapas, zonas de FC, fitness (CTL/ATL/TSB), récords y más. Incluye comparación entre actividades del mismo deporte y un resumen semanal con métricas personalizables.

Los datos se descargan de tu cuenta de Garmin a archivos locales en tu ordenador. La app los lee desde ahí; no hay servidor en la nube ni base de datos.

---

## Qué necesitas antes de empezar

Instala estas dos cosas si no las tienes ya:


| Programa                      | Para qué sirve            | Cómo comprobarlo                             |
| ----------------------------- | ------------------------- | -------------------------------------------- |
| **Node.js** (v18 o superior)  | Ejecutar la app web       | Abre una terminal y escribe `node --version` |
| **Python** (v3.10 o superior) | Descargar datos de Garmin | Escribe `python3 --version`                  |


También necesitas una **cuenta de Garmin Connect** (la misma que usas en la app del móvil o en [connect.garmin.com](https://connect.garmin.com)).

> **¿No tienes Node.js o Python?**
>
> - Node.js: [https://nodejs.org](https://nodejs.org) → descarga la versión LTS.
> - Python: [https://python.org/downloads](https://python.org/downloads) → en Mac/Linux suele venir instalado.

---

## Guía paso a paso

### 1. Descargar el proyecto

Si ya tienes la carpeta `garmin-stats` en tu ordenador, ábrela en la terminal:

```bash
cd ruta/donde/está/garmin-stats
```

(Sustituye `ruta/donde/está/garmin-stats` por la ruta real, por ejemplo `/Users/tu-usuario/Documents/garmin-stats`.)

---

### 2. Configurar tus credenciales de Garmin

La app necesita tu email y contraseña de Garmin Connect para descargar tus actividades. **Nunca subas este archivo a internet.**

1. Copia el archivo de ejemplo:
  ```bash
   cp .env.example .env
  ```
2. Abre `.env` con cualquier editor de texto y rellena tus datos:
  ```
   GARMIN_EMAIL=tu@email.com
   GARMIN_PASSWORD=tu_contraseña
  ```
   Usa el mismo email y contraseña con los que entras en Garmin Connect.

---

### 3. Crear entorno virtual e instalar dependencias de Python (sincronización)

Desde la carpeta raíz del proyecto, crea un entorno virtual y instala las librerías ahí:

```bash
python3 -m venv .venv
source .venv/bin/activate
python -m pip install -r fetch/requirements.txt
```

> En macOS con Python de Homebrew, esto evita el error de entorno gestionado externamente (PEP 668).
>
> Si arrancas con `./start.sh`, este paso es automático: el script crea `.venv` e instala las dependencias de Python si todavía no existe.

---

### 4. Descargar tus actividades de Garmin

Desde la carpeta raíz del proyecto (`garmin-stats`):

```bash
source .venv/bin/activate
python fetch/sync.py --limit N
```

**Qué hace este comando:**

- Inicia sesión en Garmin Connect con tu `.env`
- Descarga la lista de actividades y los detalles de cada una, comenzando por las más recientes. La interfaz actualiza la lista y el detalle abierto durante la sincronización, sin esperar a que termine todo el historial.
- El detalle muestra altimetría, ritmo, frecuencia cardíaca y potencia en dos columnas (una en móvil). Las gráficas comparten el tiempo de las muestras originales de Garmin: al pasar el ratón, se marca el mismo instante en todas y su posición GPS en el mapa, si existe. Los datos ausentes no se interpolan. La sincronización completa las series en actividades ya descargadas.
- El botón Play reproduce el entrenamiento sobre el mapa actual y las cuatro gráficas, con pausa, reinicio, barra de posición y velocidades de 1x a 120x (60x por defecto). Avanza según el tiempo registrado, no según el número de muestras; los puntos usan la última muestra disponible, sin inventar posiciones GPS. Al terminar se detiene y Play permite empezar de nuevo. Durante la reproducción el ratón no interrumpe el seguimiento; al pausar vuelve la exploración manual. Requiere series de muestras sincronizadas con duración positiva.
- El resumen del detalle incluye la temperatura media registrada por Garmin en °C; si no está disponible, se muestra un guion. Se consulta el resumen individual de la actividad (`summaryDTO.averageTemperature`), ya que el listado general solo proporciona mínima y máxima. La sincronización completa este dato en actividades ya descargadas y lo conserva para no repetir la consulta; `--force` lo actualiza.
- El listado conserva las temperaturas ya descargadas desde el inicio de la sincronización y guarda las nuevas conforme se consultan, sin esperar a que termine todo el historial.
- En el detalle, los parciales conservan la clasificación original de Garmin (`WARMUP`, `ACTIVE`, `REST`, `COOLDOWN`, etc.), sin deducir fases ni asumir que cada tramo sea un kilómetro o una vuelta manual. Una sincronización normal completa estas etiquetas en las actividades ya descargadas.
- La columna de elevación de los parciales muestra ascenso y descenso juntos (`+6 / −3 m`), tanto en bloques de entrenamiento como en parciales por distancia. La sincronización completa el descenso en actividades ya descargadas; si Garmin no lo proporciona, se muestra un guion en lugar de asumir cero.
- Al actualizar tras sincronizar, los JSON se vuelven a solicitar sin usar la caché del navegador; también se invalida la caché de detalles y se recarga el detalle abierto para mostrar los datos recién descargados, sin reiniciar `web`.
- Los tramos de entrenamiento se muestran como bloques desplegables utilizando la agrupación original de Garmin (`typedsplits` y `lapIndexes`). Cada bloque muestra su resumen y sus parciales por distancia, incluyendo las fracciones de kilómetro, sin fusionar bloques de la misma intensidad ni interpolar kilómetros que Garmin no proporciona. La siguiente sincronización completa estos bloques en actividades ya descargadas.
- Descarga también sueño, equipo y peso/composición corporal
- Guarda el material asociado a cada actividad para mostrarlo en su detalle, con las estadísticas acumuladas del equipo y su vida útil cuando estén disponibles.
- Guarda todo en `public/data/` (archivos JSON)

La primera vez puede tardar **varios minutos** si tienes muchas actividades. Verás el progreso en la terminal.

Los JSON se guardan mediante reemplazo atómico para evitar archivos parcialmente escritos si se interrumpe la sincronización. Si un detalle local contiene JSON dañado, se conserva una copia con sufijo `.corrupt`, se avisa en la terminal y se vuelve a descargar esa actividad en la sincronización normal, sin `--force`.

**Opciones útiles:**

```bash
# Solo las 20 actividades más recientes (para probar)
python fetch/sync.py --limit 20

# Solo actividades desde una fecha
python fetch/sync.py --since 2024-01-01

# Más rápido, sin descargar rutas GPS
python fetch/sync.py --no-gpx

# Volver a descargar los detalles de una actividad concreta sin tocar las demás
python fetch/sync.py --activity-id 123456789 --force
```

> **Importante:** vuelve a ejecutar `python fetch/sync.py` cuando quieras actualizar los datos con entrenamientos nuevos. Las actividades ya descargadas no se vuelven a pedir a Garmin, salvo para completar datos pendientes como el material asociado. Para actualizar asociaciones de material modificadas en Garmin, utiliza `--force` (puedes combinarlo con `--limit 20`).

En la cabecera del detalle de cada actividad, el botón de actualización fuerza la descarga de sus muestras, parciales, bloques, zonas de FC, recorrido y material. Conserva el resumen local y el resto del historial; no vuelve a descargar sueño, peso ni estadísticas globales.

La sincronización distingue una respuesta vacía válida de una petición fallida. Los detalles antiguos con muestras, parciales o zonas vacíos se revisan de nuevo; si Garmin falla, conserva los datos anteriores y deja pendiente un reintento. Los errores y avisos se muestran en la interfaz, sin indicar éxito completo cuando quedan peticiones de detalle fallidas. El GPX puede no existir en actividades sin recorrido GPS; en ese caso se muestra un aviso y no se borra una ruta anterior.

---

### 5. Instalar dependencias de la app web

En la carpeta raíz del proyecto:

```bash
npm install
```

Solo hace falta hacerlo **una vez** (o cuando cambien las dependencias del proyecto).

### Mapas del recorrido

El detalle utiliza Leaflet con **CARTO Voyager (Calles) por defecto**, además de relieve de OpenTopoMap, mapa oscuro de CARTO y satélite de Esri. En el tema oscuro, el fondo de Calles se atenúa para reducir el deslumbramiento, sin alterar la ruta, los marcadores ni los controles. Las capas CARTO requieren una clave de **Basemaps**; Relieve y Satélite no utilizan esa clave. Las capas se descargan de sus proveedores y muestran sus atribuciones; su uso está sujeto a las condiciones y límites de cada proveedor.

Obtén una clave en [CARTO Basemaps](https://carto.com/basemaps/apikey/), eligiendo el plan gratuito para proyectos personales según sus condiciones vigentes. Añade a `.env.local` en la raíz:

```dotenv
VITE_CARTO_API_KEY=tu_clave_de_basemaps
```

Reinicia `npm run dev` (o vuelve a compilar si utilizas una versión publicada). Es una clave para mapas en el navegador y será visible en las peticiones: no uses una credencial privada de tu cuenta CARTO ni la subas al repositorio. Sin clave se muestra un aviso y no se solicitan las capas CARTO; puedes seleccionar Relieve o Satélite. No hace falta activar Google Cloud ni su facturación.

Se mantienen el recorrido, los puntos de inicio/final y el seguimiento Play/Pausa sincronizado con las gráficas a partir de las coordenadas de Garmin. La aplicación ya no carga Google Maps ni utiliza `VITE_GOOGLE_MAPS_API_KEY`; puedes eliminar esa variable de tu configuración local y desactivar la clave en Google Cloud si no la usas en otros proyectos.

---

### 6. Abrir la app

```bash
npm run dev
```

Verás algo como:

```
  ➜  Local:   http://localhost:5173/
```

Abre ese enlace en el navegador (Chrome, Firefox, Safari…).

Para **cerrar** la app, vuelve a la terminal y pulsa `Ctrl + C`.

---

## Resumen rápido (cuando ya lo hayas hecho una vez)

Cada vez que quieras sincronizar los datos y arrancar la app, ejecuta desde la raíz del proyecto:

```bash
./start.sh
```

El script sincroniza Garmin y, si la sincronización termina correctamente, arranca el frontend. Puedes pasarle las opciones de `sync.py`:

```bash
# Sincroniza como máximo 20 actividades
./start.sh --limit 20

# Vuelve a descargar las actividades guardadas
./start.sh --force

# Combina ambas opciones
./start.sh --limit 20 --force
```

Sin `--limit`, sincroniza todas las actividades. Consulta `./start.sh --help` para ver ejemplos. Luego abre [http://localhost:5173](http://localhost:5173) en el navegador.

---

## Ajustes dentro de la app

En el menú lateral, entra en **Ajustes** para configurar:

- FC máxima
- FTP (ciclismo)
- FC y ritmo en umbral (running)

Estos valores se guardan en tu navegador y afectan a los cálculos de zonas, TSS y fitness.

---

## Problemas frecuentes

### Solo aparece el resumen, sin mapa, parciales o material

El listado y los detalles se descargan por separado: el resumen puede estar disponible aunque la descarga de detalles falle o se interrumpa. Antes, algunas respuestas fallidas dejaban listas vacías en la caché que no se reintentaban. La sincronización normal ahora revisa esos datos pendientes; también puedes forzar una actividad desde su cabecera.

En la Raspberry, tras actualizar el código, reinicia el servicio web:

```bash
docker compose restart web
docker compose logs -f web
```

Pulsa sincronizar o actualiza una actividad concreta y revisa los avisos. El progreso y los errores de Python también aparecen en los logs de Docker. La API web rechaza una segunda sincronización mientras haya otra en curso. Si has cambiado la configuración de Docker, utiliza `docker compose up -d --force-recreate web` en lugar de reiniciar.

### "No module named 'dotenv'" al sincronizar desde Docker

El servicio `web` instala las dependencias en el Python del contenedor y utiliza `GARMIN_PYTHON=/usr/bin/python3` para los botones de sincronización e importación de ajustes. Así no utiliza por error el entorno `.venv` del equipo anfitrión montado en `/app`.

Después de actualizar `docker-compose.yml`, recrea el servicio para aplicar la configuración:

```bash
docker compose up -d --force-recreate web
docker compose logs -f web
```

Espera a que termine la instalación y arranque Vite. Puedes comprobar las dependencias sin iniciar una sincronización:

```bash
docker compose exec web /usr/bin/python3 -c "import dotenv, garminconnect; print('Dependencias disponibles')"
```

### "ERROR: Set GARMIN_EMAIL and GARMIN_PASSWORD in .env"

No existe el archivo `.env` o está vacío. Repite el **paso 2**.

### "Authentication failed" al sincronizar

- Comprueba que el email y la contraseña en `.env` son correctos.
- Si tienes verificación en dos pasos (2FA) en Garmin, puede que falle el login automático. Prueba a desactivarla temporalmente o revisa la documentación de la librería `garminconnect`.

### "No se encontró /data/activities.json" en la app

Aún no has sincronizado datos. Ejecuta primero:

```bash
source .venv/bin/activate
python fetch/sync.py
```

### La terminal dice que `node` o `npm` no existen

Instala Node.js desde [nodejs.org](https://nodejs.org) y vuelve a abrir la terminal.

### La sincronización va muy lenta

Es normal: hay una pausa entre peticiones para no saturar la API de Garmin. Para una prueba rápida usa `--limit 20` o `--no-gpx`.

### Puerto 5173 ya en uso

Cierra otras ventanas de terminal donde tengas `npm run dev` corriendo, o Vite te propondrá otro puerto (por ejemplo 5174).

---

## Comandos extra (opcional)


| Comando           | Descripción                                                |
| ----------------- | ---------------------------------------------------------- |
| `npm run build`   | Genera una versión optimizada en la carpeta `dist/`        |
| `npm run preview` | Previsualiza la versión de producción (después de `build`) |
| `npm run lint`    | Revisa el código con el linter                             |


---

## Estructura del proyecto (referencia)

```
garmin-stats/
├── .env                 ← Tus credenciales (no compartir)
├── fetch/
│   ├── sync.py          ← Script que descarga datos de Garmin
│   └── requirements.txt ← Dependencias de Python
├── public/data/         ← Datos descargados (JSON: actividades, sueño, equipo, peso...)
└── src/                 ← Código de la app web (React)
```

---

## Privacidad y qué NO subir a GitHub

Estos archivos contienen datos personales o credenciales. El `.gitignore` ya los excluye, pero conviene conocerlos:

| Archivo / carpeta | Qué contiene | Riesgo |
|-------------------|--------------|--------|
| `.env` | Email y contraseña de Garmin Connect | Acceso total a tu cuenta |
| `public/data/` | Actividades, estadísticas y rutas GPS | Ubicación exacta, salud, hábitos |
| `dist/data/` | Copia de los datos al hacer `npm run build` | Igual que arriba |
| `~/.garth/` (en tu home) | Tokens de sesión de Garmin | Acceso a la API sin contraseña |

**Datos sensibles dentro de los JSON:**
- Coordenadas GPS de cada entrenamiento (pueden revelar dónde vives o entrenas)
- Ciudades en los títulos de actividades
- FC, VO2max, calorías, ritmos y patrones horarios

**Seguro para publicar:**
- `.env.example` (solo tiene placeholders)
- Todo el código en `src/` y `fetch/`

**Antes de hacer `git push`**, comprueba que no se cuelen datos:

```bash
git status
```

No deberían aparecer `.env` ni archivos dentro de `public/data/`. Si alguna vez los añadiste por error:

```bash
git rm -r --cached public/data/
git rm --cached .env
```

Luego haz commit de la eliminación. Si ya los subiste a GitHub, **cambia tu contraseña de Garmin** y considera borrar el historial del repositorio.
