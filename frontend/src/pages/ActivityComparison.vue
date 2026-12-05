<script setup lang="ts">
import { computed, ref } from 'vue'
import { storeToRefs } from 'pinia'
import { useActivityStore } from '../stores/activity'
import type { ActivitySummary } from '../types/garmin'
import { estimateTSS } from '../utils/calculations'
import { formatDate, formatDistance, formatDuration, formatPace, formatShortDate, sportIcon, sportLabel } from '../utils/formatters'

interface Metric { label: string; get: (a: ActivitySummary) => number | null; format: (v: number) => string }

const { activities, settings } = storeToRefs(useActivityStore())
const firstId = ref<number | null>(null)
const secondId = ref<number | null>(null)

const first = computed(() => activities.value.find(a => a.id === firstId.value) ?? activities.value[0])
const comparable = computed(() => (first.value ? activities.value.filter(a => a.sport === first.value.sport && a.id !== first.value.id) : []))
const second = computed(() => comparable.value.find(a => a.id === secondId.value) ?? comparable.value[0])

const optionLabel = (a: ActivitySummary) =>
  `${formatShortDate(a.startTime, true)} · ${a.title}${a.distance > 0 ? ` · ${formatDistance(a.distance, a.sport)}` : ''}`

const metrics = computed<Metric[]>(() => {
  const f = first.value, s = second.value
  if (!f || !s) return []
  const defs: Metric[] = [
    { label: 'Distancia', get: a => a.distance, format: v => formatDistance(v, f.sport) },
    { label: 'Duración', get: a => a.duration, format: formatDuration },
    { label: 'Frecuencia cardíaca media', get: a => (a.avgHR > 0 ? a.avgHR : null), format: v => `${Math.round(v)} bpm` },
    { label: 'Desnivel positivo', get: a => a.elevationGain, format: v => `${Math.round(v)} m` },
    { label: 'Calorías', get: a => (a.calories > 0 ? a.calories : null), format: v => `${Math.round(v)} kcal` },
    { label: 'Carga estimada (TSS)', get: a => estimateTSS(a, settings.value), format: v => String(Math.round(v)) },
    { label: 'Efecto aeróbico', get: a => a.aerobicTE, format: v => v.toFixed(1) },
  ]
  if (f.sport === 'running' || f.sport === 'swimming') defs.push({ label: 'Ritmo medio', get: a => a.avgPace, format: formatPace })
  if (f.sport === 'cycling') defs.push(
    { label: 'Velocidad media', get: a => a.avgSpeed, format: v => `${v.toFixed(1)} km/h` },
    { label: 'Potencia media', get: a => a.avgPower, format: v => `${Math.round(v)} W` })
  if (f.sport === 'running' || f.sport === 'cycling') defs.push({ label: 'Cadencia media', get: a => a.avgCadence, format: v => `${Math.round(v)} rpm` })
  if (f.sport === 'running') defs.push({ label: 'VO₂ máx', get: a => a.vo2max, format: v => v.toFixed(1) })
  if (f.sport === 'swimming') defs.push({ label: 'SWOLF', get: a => a.swolf ?? null, format: v => String(Math.round(v)) })
  return defs.filter(m => m.get(f) != null || m.get(s) != null)
})

function variation(a: number | null, b: number | null) {
  return a != null && b != null && a !== 0 ? `${b > a ? '+' : ''}${(((b - a) / Math.abs(a)) * 100).toFixed(1)}%` : '–'
}
</script>

<template>
  <div v-if="activities.length === 0" class="flex-1 flex items-center justify-center text-slate-500 text-sm">Aún no hay actividades para comparar.</div>
  <div v-else class="flex-1 p-6 overflow-y-auto">
    <h1 class="text-xl font-bold text-slate-100 mb-1">Comparar actividades</h1>
    <p class="text-sm text-slate-500 mb-6">Elige dos actividades del mismo deporte para comparar sus métricas.</p>

    <div class="grid grid-cols-1 md:grid-cols-2 gap-4 mb-6">
      <label class="block">
        <span class="block text-xs text-slate-500 mb-2">Actividad de referencia</span>
        <select :value="first?.id" class="w-full bg-slate-800 border border-slate-700 rounded-lg px-3 py-2.5 text-sm text-slate-200" @change="firstId = Number(($event.target as HTMLSelectElement).value)">
          <option v-for="a in activities" :key="a.id" :value="a.id">{{ optionLabel(a) }}</option>
        </select>
      </label>
      <label class="block">
        <span class="block text-xs text-slate-500 mb-2">Comparar con</span>
        <select :value="second?.id ?? ''" :disabled="comparable.length === 0" class="w-full bg-slate-800 border border-slate-700 rounded-lg px-3 py-2.5 text-sm text-slate-200 disabled:opacity-50" @change="secondId = Number(($event.target as HTMLSelectElement).value)">
          <option v-if="comparable.length === 0" value="">No hay otra actividad de {{ first ? sportLabel(first.sport) : '' }}</option>
          <option v-for="a in comparable" :key="a.id" :value="a.id">{{ optionLabel(a) }}</option>
        </select>
      </label>
    </div>

    <div v-if="first && second" class="bg-slate-800/50 border border-slate-700/40 rounded-xl overflow-hidden">
      <div class="grid grid-cols-1 sm:grid-cols-2 gap-px bg-slate-700/40">
        <router-link v-for="a in [first, second]" :key="a.id" :to="`/activity/${a.id}`" class="bg-slate-900/70 p-4 hover:bg-slate-800 transition-colors">
          <div class="text-xs text-slate-500 mb-1">{{ sportIcon(a.sport) }} {{ formatDate(a.startTime) }}</div>
          <div class="text-sm font-semibold text-slate-100 truncate">{{ a.title }}</div>
          <div class="text-xs text-primary mt-2">Ver actividad →</div>
        </router-link>
      </div>
      <div class="overflow-x-auto">
        <table class="w-full min-w-[620px] text-sm">
          <thead>
            <tr class="border-b border-slate-700/50 text-left text-xs text-slate-500 uppercase tracking-wider">
              <th class="px-4 py-3 font-medium">Métrica</th><th class="px-4 py-3 font-medium">Referencia</th>
              <th class="px-4 py-3 font-medium">Comparación</th><th class="px-4 py-3 font-medium">Variación</th>
            </tr>
          </thead>
          <tbody>
            <tr v-for="m in metrics" :key="m.label" class="border-b border-slate-700/30 last:border-0">
              <th scope="row" class="px-4 py-3 text-left font-medium text-slate-400">{{ m.label }}</th>
              <td class="px-4 py-3 text-slate-200 tabular-nums">{{ m.get(first) == null ? '–' : m.format(m.get(first)!) }}</td>
              <td class="px-4 py-3 text-slate-200 tabular-nums">{{ m.get(second) == null ? '–' : m.format(m.get(second)!) }}</td>
              <td class="px-4 py-3 text-slate-400 tabular-nums">{{ variation(m.get(first), m.get(second)) }}</td>
            </tr>
          </tbody>
        </table>
      </div>
      <p class="px-4 py-3 text-xs text-slate-600 border-t border-slate-700/40">La variación es porcentual respecto a la actividad de referencia; un valor positivo no implica necesariamente una mejora.</p>
    </div>
    <div v-else class="rounded-xl border border-slate-700/40 bg-slate-800/30 p-6 text-sm text-slate-500">
      Selecciona dos actividades de {{ first ? sportLabel(first.sport) : 'un mismo deporte' }} para ver la comparación.
    </div>
  </div>
</template>
