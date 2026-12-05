<script setup lang="ts">
import { computed, onBeforeUnmount, onMounted, ref, shallowRef, watch } from 'vue'
import * as L from 'leaflet'

const props = withDefaults(defineProps<{
  coords: number[][]
  sport?: string
  height?: number
  hoveredIdx?: number | null
  hoveredPosition?: [number, number] | null
}>(), { sport: 'other', height: 320, hoveredIdx: null, hoveredPosition: null })

const CARTO_KEY = (import.meta.env.VITE_CARTO_API_KEY as string | undefined)?.trim()

const TILE_LAYERS = {
  voyager: { url: 'https://basemaps.cartocdn.com/rastertiles/voyager/{z}/{x}/{y}{r}.png', title: 'Calles', attribution: '&copy; <a href="https://www.openstreetmap.org/copyright">OpenStreetMap</a> contributors &copy; <a href="https://carto.com/attributions">CARTO</a>', maxZoom: 20 },
  terrain: { url: 'https://{s}.tile.opentopomap.org/{z}/{x}/{y}.png', title: 'Relieve', attribution: '&copy; OpenStreetMap contributors, SRTM | &copy; OpenTopoMap (CC-BY-SA)', maxZoom: 17 },
  dark: { url: 'https://basemaps.cartocdn.com/rastertiles/dark_all/{z}/{x}/{y}{r}.png', title: 'Oscuro', attribution: '&copy; OpenStreetMap contributors &copy; CARTO', maxZoom: 19 },
  satellite: { url: 'https://server.arcgisonline.com/ArcGIS/rest/services/World_Imagery/MapServer/tile/{z}/{y}/{x}', title: 'Satélite', attribution: 'Tiles &copy; Esri &mdash; Source: Esri, Maxar, Earthstar Geographics, and the GIS User Community', maxZoom: 19 },
} as const
type TileKey = keyof typeof TILE_LAYERS

const SPORT_COLORS: Record<string, string> = { running: '#ef4444', cycling: '#f97316', swimming: '#3b82f6', walking: '#22c55e', other: '#8b5cf6' }

const container = ref<HTMLDivElement | null>(null)
const map = shallowRef<L.Map | null>(null)
let hoverMarker: L.CircleMarker | null = null
let tileLayer: L.TileLayer | null = null
const tileStyle = ref<TileKey>('voyager')
const tileError = ref(false)
const needsCartoKey = computed(() => tileStyle.value === 'voyager' || tileStyle.value === 'dark')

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
    { position: points[0], color: '#22c55e', title: 'Inicio' },
    { position: points[points.length - 1], color: '#ef4444', title: 'Final' },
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

function applyTiles() {
  const m = map.value
  if (!m) return
  tileLayer?.remove()
  tileLayer = null
  tileError.value = false
  if (needsCartoKey.value && !CARTO_KEY) return
  const layer = TILE_LAYERS[tileStyle.value]
  const url = needsCartoKey.value ? `${layer.url}?key=${encodeURIComponent(CARTO_KEY ?? '')}` : layer.url
  tileLayer = L.tileLayer(url, { attribution: layer.attribution, maxZoom: layer.maxZoom }).on('tileerror', () => { tileError.value = true }).addTo(m)
  tileLayer.bringToBack()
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
  <div v-if="!coords.length" :style="{ height: height + 'px' }" class="rounded-xl bg-slate-800/60 border border-slate-700/50 flex items-center justify-center text-sm text-slate-500">Sin datos GPS</div>
  <div v-else :style="{ height: height + 'px' }" :data-map-style="tileStyle" class="activity-map relative rounded-xl overflow-hidden border border-slate-700/50">
    <div ref="container" aria-label="Mapa del recorrido" class="h-full w-full" />
    <div v-if="(needsCartoKey && !CARTO_KEY) || tileError" role="alert" class="absolute bottom-8 left-3 right-3 z-[1000] rounded-lg bg-slate-900/95 p-3 text-center text-xs text-slate-300">
      {{ needsCartoKey && !CARTO_KEY
        ? 'Configura VITE_CARTO_API_KEY en .env.local y reinicia el servidor. Puedes usar Relieve o Satélite mientras tanto.'
        : 'No se pudieron cargar algunas imágenes del mapa. Comprueba la conexión y, para CARTO, la clave y sus límites.' }}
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
