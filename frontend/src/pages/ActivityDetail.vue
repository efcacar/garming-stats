<script setup lang="ts">
import { computed, ref, watch } from 'vue'
import { useRoute } from 'vue-router'
import { storeToRefs } from 'pinia'
import type { ActivityDetail } from '../types/garmin'
import { useActivityStore } from '../stores/activity'
import { formatDuration, formatDate, sportLabel } from '../utils/formatters'
import { HR_ZONE_DEFS } from '../utils/calculations'
import ActivityMap from '../components/ActivityMap.vue'
import ElevationChart from '../components/ElevationChart.vue'
import ActivityCharts from '../components/ActivityCharts.vue'
import ActivityMetrics from '../components/ActivityMetrics.vue'
import GearCard from '../components/GearCard.vue'
import WorkoutBlocks from '../components/WorkoutBlocks.vue'
import useActivityPlayback from '../composables/useActivityPlayback'

const route = useRoute()
const store = useActivityStore()
const { activities, gear, syncing } = storeToRefs(store)

const id = computed(() => Number(route.params.id))
const detail = ref<ActivityDetail | null>(null)
const loading = ref(true)
const refreshing = ref(false)
const refreshError = ref<string | null>(null)
const hoveredIdx = ref<number | null>(null)
const hoveredSample = ref<number | null>(null)

const playback = useActivityPlayback(() => detail.value?.samples)
const selectedIndex = computed(() => (playback.playing.value ? playback.index.value : hoveredSample.value ?? playback.index.value))
const summary = computed(() => activities.value.find(a => a.id === id.value))
const act = computed(() => detail.value ?? summary.value)
const sample = computed(() => (selectedIndex.value != null ? detail.value?.samples?.[selectedIndex.value] : undefined))
const hoverPosition = computed<[number, number] | null>(() => {
  const s = sample.value
  return s?.latitude != null && s.longitude != null ? [s.latitude, s.longitude] : null
})
const hrTotal = computed(() => detail.value?.hrZones?.reduce((s, z) => s + z.seconds, 0) ?? 0)

let token = 0
async function load(showSpinner: boolean) {
  const mine = ++token
  if (showSpinner) loading.value = true
  hoveredSample.value = null
  hoveredIdx.value = null
  const d = await store.loadDetail(id.value)
  if (mine !== token) return
  detail.value = d
  loading.value = false
}
watch(id, () => { detail.value = null; refreshError.value = null; load(true) }, { immediate: true })

async function refresh() {
  refreshError.value = null
  refreshing.value = true
  try {
    await store.refreshActivity(id.value)
  } catch (e) {
    refreshError.value = (e as Error).message
    refreshing.value = false
  }
}
// The refresh runs in the background; reload the detail once the sync finishes.
watch(syncing, async (now, before) => {
  if (before && !now) {
    store.invalidateDetail(id.value)
    if (refreshing.value && store.syncError) refreshError.value = store.syncError
    refreshing.value = false
    await load(false)
  }
})

function onChartHover(index: number | null) { if (!playback.playing.value) hoveredSample.value = index }
function seek(e: Event) { hoveredSample.value = null; playback.seek(Number((e.target as HTMLInputElement).value)) }
</script>

<template>
  <div v-if="loading" class="flex-1 flex items-center justify-center text-slate-400 text-sm">Cargando actividad...</div>
  <div v-else-if="!act" class="flex-1 flex items-center justify-center text-slate-500 text-sm">
    Actividad no encontrada. <router-link to="/activities" class="text-primary ml-1">Volver</router-link>
  </div>

  <div v-else class="flex-1 p-6 overflow-y-auto">
    <div class="mb-5">
      <div class="flex items-start justify-between gap-3">
        <h1 class="min-w-0 break-words text-xl font-bold text-slate-100">{{ act.title }}</h1>
        <button
          type="button" :disabled="refreshing" aria-label="Forzar actualización de esta actividad"
          title="Forzar actualización de esta actividad desde Garmin"
          class="inline-flex h-9 w-9 shrink-0 items-center justify-center rounded-lg text-slate-400 hover:text-slate-100 hover:bg-slate-800 disabled:opacity-40 disabled:cursor-not-allowed"
          @click="refresh"
        >
          <svg aria-hidden="true" class="h-4 w-4" :class="{ 'animate-spin': refreshing }" viewBox="0 0 24 24" fill="none" stroke="currentColor" stroke-width="2" stroke-linecap="round" stroke-linejoin="round">
            <path d="M4 4v5h.582m15.356 2A8.001 8.001 0 004.582 9m0 0H9m11 11v-5h-.581m0 0a8.003 8.003 0 01-15.357-2m15.357 2H15" />
          </svg>
        </button>
      </div>
      <div class="text-sm text-slate-500 mt-0.5">{{ formatDate(act.startTime) }} · {{ sportLabel(act.sport) }}</div>
      <p v-if="refreshing" role="status" class="text-xs text-primary mt-2">Actualizando actividad desde Garmin...</p>
      <p v-if="refreshError" role="alert" class="text-xs text-red-400 mt-2 whitespace-pre-wrap break-words max-h-40 overflow-y-auto">{{ refreshError }}</p>
      <p v-if="!detail" role="status" class="text-sm text-amber-400 mt-2">Detalle no disponible. Pendiente de descargar desde Garmin.</p>
    </div>

    <div class="mb-3"><ActivityMetrics :activity="act" /></div>

    <section v-if="playback.available.value" aria-label="Reproducción del entrenamiento" class="flex flex-wrap items-center gap-3 bg-slate-800/60 border border-slate-700/50 rounded-xl p-3 mb-3">
      <button type="button" class="inline-flex h-9 w-9 items-center justify-center rounded-lg bg-primary text-white" :aria-label="playback.playing.value ? 'Pausar recorrido' : 'Reproducir recorrido'" @click="hoveredSample = null; playback.toggle()">
        <svg aria-hidden="true" class="h-4 w-4" viewBox="0 0 24 24" fill="currentColor">
          <path v-if="playback.playing.value" d="M6 4h4v16H6zM14 4h4v16h-4z" />
          <path v-else d="M7 4v16l14-8z" />
        </svg>
      </button>
      <button type="button" aria-label="Reiniciar recorrido" title="Reiniciar recorrido" class="inline-flex h-9 w-9 items-center justify-center rounded-lg text-slate-300 hover:bg-slate-700/50" @click="hoveredSample = null; playback.restart()">
        <svg aria-hidden="true" class="h-4 w-4" viewBox="0 0 24 24" fill="none" stroke="currentColor" stroke-width="2" stroke-linecap="round" stroke-linejoin="round"><path d="M3 4v6h6M3 10a9 9 0 1 1 2.6 8.4" /></svg>
      </button>
      <span class="text-xs text-slate-300 tabular-nums">{{ formatDuration(playback.time.value) }} / {{ formatDuration(playback.end.value) }}</span>
      <input type="range" aria-label="Posición del recorrido" :min="playback.start.value" :max="playback.end.value" step="any" :value="playback.time.value" class="min-w-32 flex-1 accent-primary" @input="seek">
      <label class="text-xs text-slate-400 flex items-center gap-2">
        Velocidad
        <select aria-label="Velocidad de reproducción" :value="playback.speed.value" class="bg-slate-800 text-slate-200 rounded p-1" @change="playback.setSpeed(Number(($event.target as HTMLSelectElement).value))">
          <option v-for="s in [1, 10, 30, 60, 120]" :key="s" :value="s">{{ s }}x</option>
        </select>
      </label>
    </section>

    <div v-if="detail?.gpxCoords?.length" class="mb-3">
      <ActivityMap :coords="detail.gpxCoords" :sport="act.sport" :height="320" :hovered-idx="hoveredIdx" :hovered-position="hoverPosition" />
    </div>

    <ActivityCharts v-if="detail?.samples?.length" :samples="detail.samples" :hovered-index="selectedIndex" @hover="onChartHover" />
    <ElevationChart v-else-if="detail?.gpxCoords?.length" :coords="detail.gpxCoords" @hover="hoveredIdx = $event" />
    <p v-if="detail && !detail.samples" class="text-xs text-slate-500 mb-4">Actualiza la actividad para cargar las gráficas de ritmo, frecuencia cardíaca y potencia.</p>

    <div class="grid grid-cols-1 lg:grid-cols-[minmax(0,3fr)_minmax(0,2fr)] gap-4 items-start">
      <div class="min-w-0">
        <WorkoutBlocks v-if="detail" :blocks="detail.workoutBlocks" :laps="detail.laps" :sport="act.sport" :samples="detail.samples" />
      </div>
      <div class="min-w-0 space-y-4">
        <section v-if="detail?.hrZones?.length" class="bg-slate-800/60 border border-slate-700/50 rounded-xl p-4">
          <h2 class="text-xs text-slate-500 uppercase tracking-wider mb-3">Zonas de frecuencia cardíaca</h2>
          <div class="space-y-2">
            <div v-for="z in detail.hrZones" :key="z.zone" class="flex items-center gap-2">
              <div class="w-14 shrink-0 text-xs text-slate-400">{{ z.name }}</div>
              <div class="flex-1 min-w-0 bg-slate-800 rounded-full h-2">
                <div class="h-2 rounded-full transition-all" :style="{ width: `${hrTotal > 0 ? (z.seconds / hrTotal) * 100 : 0}%`, background: HR_ZONE_DEFS[z.zone - 1]?.color ?? '#6b7280' }" />
              </div>
              <div class="w-12 shrink-0 text-xs text-slate-400 text-right">{{ formatDuration(z.seconds) }}</div>
              <div class="w-8 shrink-0 text-xs text-slate-500 text-right">{{ (hrTotal > 0 ? (z.seconds / hrTotal) * 100 : 0).toFixed(0) }}%</div>
            </div>
          </div>
        </section>

        <section class="bg-slate-800/60 border border-slate-700/50 rounded-xl p-4">
          <h2 class="text-xs text-slate-500 uppercase tracking-wider mb-3">Material utilizado</h2>
          <div v-if="detail?.gear?.length" class="grid grid-cols-1 gap-3">
            <GearCard v-for="item in detail.gear" :key="item.uuid" :item="gear.find(g => g.uuid === item.uuid) ?? item" />
          </div>
          <p v-else class="text-sm text-slate-500">
            {{ detail?.gear ? 'Esta actividad no tiene material asociado en Garmin Connect.' : 'Material pendiente de sincronizar. Actualiza la actividad para cargar el equipo.' }}
          </p>
        </section>
      </div>
    </div>
  </div>
</template>
