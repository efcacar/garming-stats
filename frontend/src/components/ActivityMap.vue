<script setup lang="ts">
import { t } from '../i18n'
import { onBeforeUnmount, onMounted, ref, shallowRef, watch } from 'vue'
import * as L from 'leaflet'

const props = withDefaults(defineProps<{
  coords: number[][]
  sport?: string
  height?: number
  hoveredIdx?: number | null
  hoveredPosition?: [number, number] | null
}>(), { sport: 'other', height: 320, hoveredIdx: null, hoveredPosition: null })


const OFM_ATTRIBUTION = '<a href="https://openfreemap.org" target="_blank" rel="noopener">OpenFreeMap</a> &copy; <a href="https://www.openmaptiles.org/" target="_blank" rel="noopener">OpenMapTiles</a> Data from <a href="https://www.openstreetmap.org/copyright" target="_blank" rel="noopener">OpenStreetMap</a>'

// Streets and Dark are vector maps from OpenFreeMap (no API key, no account); Terrain and Satellite are raster tiles.
const TILE_LAYERS = {
  voyager: { vector: 'https://tiles.openfreemap.org/styles/liberty', title: t('map.streets'), attribution: OFM_ATTRIBUTION },
  terrain: { url: 'https://{s}.tile.opentopomap.org/{z}/{x}/{y}.png', title: t('map.terrain'), attribution: '&copy; OpenStreetMap contributors, SRTM | &copy; OpenTopoMap (CC-BY-SA)', maxZoom: 17 },
  dark: { vector: 'https://tiles.openfreemap.org/styles/dark', title: t('map.dark'), attribution: OFM_ATTRIBUTION },
  satellite: { url: 'https://server.arcgisonline.com/ArcGIS/rest/services/World_Imagery/MapServer/tile/{z}/{y}/{x}', title: t('map.satellite'), attribution: 'Tiles &copy; Esri &mdash; Source: Esri, Maxar, Earthstar Geographics, and the GIS User Community', maxZoom: 19 },
} as const
type TileKey = keyof typeof TILE_LAYERS

const SPORT_COLORS: Record<string, string> = { running: '#ef4444', cycling: '#f97316', swimming: '#3b82f6', walking: '#22c55e', other: '#8b5cf6' }

const container = ref<HTMLDivElement | null>(null)
const map = shallowRef<L.Map | null>(null)
let hoverMarker: L.CircleMarker | null = null
let tileLayer: L.Layer | null = null
let attribution = ''
let tilesToken = 0
const tileStyle = ref<TileKey>('voyager')
const tileError = ref(false)

function buildMap() {
  destroyMap()
  if (!container.value || !props.coords.length) return
  const m = L.map(container.value, { zoomControl: false, scrollWheelZoom: false })
  map.value = m
  const points: [number, number][] = props.coords.map(p => [p[0], p[1]])
  const color = SPORT_COLORS[props.sport] ?? SPORT_COLORS.other
  L.polyline(points, { color, weight: 10, opacity: 0.15 }).addTo(m)
  L.polyline(points, { color, weight: 5, opacity: 0.35 }).addTo(m)
  const route = L.polyline(points, { color, weight: 2.5 }).addTo(m)
  m.fitBounds(route.getBounds(), { padding: [28, 28] })
  setTimeout(() => m.invalidateSize(), 0)
  ;[
    { position: points[0], color: '#22c55e', title: t('map.start') },
    { position: points[points.length - 1], color: '#ef4444', title: t('map.end') },
  ].forEach(({ position, color: fill, title }) => {
    L.circleMarker(position, { radius: 6, color: '#ffffff', weight: 2, fillColor: fill, fillOpacity: 1 }).bindTooltip(title).addTo(m)
  })
  L.control.zoom({ position: 'bottomright' }).addTo(m)
  applyTiles()
}

function destroyMap() {
  hoverMarker = null
  tileLayer = null
  map.value?.remove()
  map.value = null
}

async function applyTiles() {
  const m = map.value
  if (!m) return
  const token = ++tilesToken
  tileLayer?.remove()
  tileLayer = null
  if (attribution) m.attributionControl.removeAttribution(attribution)
  attribution = ''
  tileError.value = false
  const layer = TILE_LAYERS[tileStyle.value]
  let next: L.Layer
  if ('vector' in layer) {
    let maplibreGL: typeof import('@maplibre/maplibre-gl-leaflet').maplibreGL
    try {
      // MapLibre is heavy: only load it when a vector style is chosen.
      const [plugin, ml, worker] = await Promise.all([import('@maplibre/maplibre-gl-leaflet'), import('maplibre-gl'), import('maplibre-gl/dist/maplibre-gl-worker.mjs?url'), import('maplibre-gl/dist/maplibre-gl.css')])
      // MapLibre 6 looks for its worker next to its own file, which the bundler moves: point it at the emitted copy.
      ml.setWorkerUrl(new URL(worker.default, window.location.origin).href)
      maplibreGL = plugin.maplibreGL
    } catch { if (token === tilesToken) tileError.value = true; return }
    if (token !== tilesToken || map.value !== m) return
    const vector = maplibreGL({ style: layer.vector, attributionControl: false })
    next = vector.addTo(m)
    // The inner MapLibre map only exists once the layer is on the map.
    vector.getMaplibreMap().on('error', () => { if (token === tilesToken) tileError.value = true })
  } else {
    next = L.tileLayer(layer.url, { attribution: layer.attribution, maxZoom: layer.maxZoom }).on('tileerror', () => { tileError.value = true })
  }
  if (!('vector' in layer)) next.addTo(m)
  if ('vector' in layer) { attribution = layer.attribution; m.attributionControl.addAttribution(attribution) }
  tileLayer = next
  if ('bringToBack' in next) (next as L.TileLayer).bringToBack()
}

function updateHover() {
  const m = map.value
  const position = props.hoveredPosition ?? (props.hoveredIdx != null ? props.coords[props.hoveredIdx] : null)
  if (!m || !position || !Number.isFinite(position[0]) || !Number.isFinite(position[1])) {
    hoverMarker?.remove()
    hoverMarker = null
    return
  }
  if (hoverMarker) hoverMarker.setLatLng([position[0], position[1]])
  else hoverMarker = L.circleMarker([position[0], position[1]], { radius: 7, color: '#ffffff', fillColor: getComputedStyle(document.documentElement).getPropertyValue('--color-primary').trim() || '#3b82f6', fillOpacity: 1, weight: 2, interactive: false }).addTo(m)
}

onMounted(buildMap)
onBeforeUnmount(destroyMap)
watch(() => [props.coords, props.sport], buildMap)
watch(tileStyle, applyTiles)
watch(() => [props.hoveredPosition, props.hoveredIdx], updateHover)
</script>

<template>
  <div v-if="!coords.length" :style="{ height: height + 'px' }" class="rounded-xl bg-slate-800/60 border border-slate-700/50 flex items-center justify-center text-sm text-slate-500">{{ t('map.noGps') }}</div>
  <div v-else :style="{ height: height + 'px' }" :data-map-style="tileStyle" class="activity-map relative rounded-xl overflow-hidden border border-slate-700/50">
    <div ref="container" :aria-label="t('map.aria')" class="h-full w-full" />
    <div v-if="tileError" role="alert" class="absolute bottom-8 left-3 right-3 z-[1000] rounded-lg bg-slate-900/95 p-3 text-center text-xs text-slate-300">
      {{ t('map.tileError') }}
    </div>
    <div class="absolute top-2 right-2 z-[1000] flex gap-1">
      <button
        v-for="key in (Object.keys(TILE_LAYERS) as TileKey[])" :key="key" type="button" :title="TILE_LAYERS[key].title" :aria-pressed="tileStyle === key"
        class="rounded-md border px-2 py-1 text-xs text-white" :class="tileStyle === key ? 'bg-zinc-900 border-zinc-400' : 'bg-zinc-900/80 border-zinc-600'"
        @click="tileStyle = key"
      >{{ TILE_LAYERS[key].title }}</button>
    </div>
  </div>
</template>
