<script setup lang="ts">
import { computed, ref } from 'vue'
import { storeToRefs } from 'pinia'
import { useActivityStore } from '../stores/activity'
import type { Sport } from '../types/garmin'
import ActivityCard from '../components/ActivityCard.vue'

const SPORT_LABELS: Record<string, string> = {
  walking: '🚶 Caminar', cycling: '🚴 Ciclismo', strength: '💪 Fuerza', swimming: '🏊 Natación',
  other: '⚡ Otro', padel: '🎾 Pádel', running: '🏃 Running',
}
const DISTANCE_RANGES = [
  { value: 'all', label: 'Cualquier distancia', min: 0, max: Infinity },
  { value: '0-5', label: '< 5 km', min: 0, max: 5 },
  { value: '5-10', label: '5 – 10 km', min: 5, max: 10 },
  { value: '10-21', label: '10 – 21 km', min: 10, max: 21 },
  { value: '21-42', label: '21 – 42 km', min: 21, max: 42 },
  { value: '42+', label: '> 42 km', min: 42, max: Infinity },
]
const SORT_OPTIONS = [
  { value: 'date-desc', label: 'Fecha (reciente)' }, { value: 'date-asc', label: 'Fecha (antigua)' },
  { value: 'dist-desc', label: 'Distancia (mayor)' }, { value: 'dist-asc', label: 'Distancia (menor)' },
  { value: 'dur-desc', label: 'Duración (mayor)' }, { value: 'ele-desc', label: 'Desnivel (mayor)' },
]
const PAGE_SIZE = 20

const { activities } = storeToRefs(useActivityStore())
const selectedSports = ref<Set<Sport>>(new Set())
const yearFilter = ref('all')
const distFilter = ref('all')
const sortBy = ref('date-desc')
const page = ref(0)

function toggleSport(sport: Sport | 'all') {
  if (sport === 'all') selectedSports.value = new Set()
  else {
    const next = new Set(selectedSports.value)
    if (next.has(sport)) next.delete(sport)
    else next.add(sport)
    selectedSports.value = next
  }
  page.value = 0
}
const isActive = (v: Sport | 'all') => (v === 'all' ? selectedSports.value.size === 0 : selectedSports.value.has(v))

const availableSports = computed(() =>
  ([...new Set(activities.value.map(a => a.sport))] as Sport[]).sort((a, b) =>
    (SPORT_LABELS[a] ?? a).replace(/^\S+\s/, '').localeCompare((SPORT_LABELS[b] ?? b).replace(/^\S+\s/, ''), 'es')))
const sportOptions = computed(() => [{ value: 'all' as const, label: 'Todos' }, ...availableSports.value.map(s => ({ value: s, label: SPORT_LABELS[s] ?? s }))])
const years = computed(() => ['all', ...Array.from(new Set(activities.value.map(a => a.startTime.slice(0, 4)))).sort().reverse()])

const filtered = computed(() => {
  const range = DISTANCE_RANGES.find(r => r.value === distFilter.value) ?? DISTANCE_RANGES[0]
  const list = activities.value.filter(a => {
    if (selectedSports.value.size > 0 && !selectedSports.value.has(a.sport)) return false
    if (yearFilter.value !== 'all' && !a.startTime.startsWith(yearFilter.value)) return false
    return a.distance >= range.min && a.distance < range.max
  })
  return [...list].sort((a, b) => {
    switch (sortBy.value) {
      case 'date-asc': return a.startTime.localeCompare(b.startTime)
      case 'dist-desc': return b.distance - a.distance
      case 'dist-asc': return a.distance - b.distance
      case 'dur-desc': return b.duration - a.duration
      case 'ele-desc': return b.elevationGain - a.elevationGain
      default: return b.startTime.localeCompare(a.startTime)
    }
  })
})
const paginated = computed(() => filtered.value.slice(0, (page.value + 1) * PAGE_SIZE))
const hasMore = computed(() => paginated.value.length < filtered.value.length)
const isFiltered = computed(() => selectedSports.value.size > 0 || yearFilter.value !== 'all' || distFilter.value !== 'all' || sortBy.value !== 'date-desc')
function resetFilters() { selectedSports.value = new Set(); yearFilter.value = 'all'; distFilter.value = 'all'; sortBy.value = 'date-desc'; page.value = 0 }
const selectCls = 'bg-slate-800 border border-slate-700 rounded-lg px-3 py-1.5 text-sm text-slate-300'
</script>

<template>
  <div class="flex-1 p-6 overflow-y-auto">
    <div class="flex items-center justify-between mb-4"><h1 class="text-xl font-bold text-slate-100">Actividades</h1></div>

    <div class="flex flex-wrap items-center gap-3 mb-6">
      <div class="flex flex-wrap items-center gap-2">
        <span class="text-xs text-slate-500">Deporte</span>
        <div class="flex flex-wrap bg-slate-800 rounded-lg p-0.5 gap-0.5">
          <button
            v-for="o in sportOptions" :key="o.value" :aria-pressed="isActive(o.value)"
            class="px-3 py-1.5 rounded-md text-sm transition-colors"
            :class="isActive(o.value) ? 'bg-primary text-white' : 'text-slate-400 hover:text-slate-200'"
            @click="toggleSport(o.value)"
          >{{ o.label }}</button>
        </div>
      </div>
      <div class="flex items-center gap-2">
        <span class="text-xs text-slate-500">Año</span>
        <select v-model="yearFilter" :class="selectCls" @change="page = 0">
          <option v-for="y in years" :key="y" :value="y">{{ y === 'all' ? 'Todos los años' : y }}</option>
        </select>
      </div>
      <div class="flex items-center gap-2">
        <span class="text-xs text-slate-500">Distancia</span>
        <select v-model="distFilter" :class="selectCls" @change="page = 0">
          <option v-for="r in DISTANCE_RANGES" :key="r.value" :value="r.value">{{ r.label }}</option>
        </select>
      </div>
      <div class="flex items-center gap-2">
        <span class="text-xs text-slate-500">Ordenar</span>
        <select v-model="sortBy" :class="selectCls" @change="page = 0">
          <option v-for="o in SORT_OPTIONS" :key="o.value" :value="o.value">{{ o.label }}</option>
        </select>
      </div>
      <span class="text-sm text-slate-500">{{ filtered.length }} actividades</span>
      <button v-if="isFiltered" class="text-xs text-slate-500 hover:text-slate-300 underline" @click="resetFilters">Limpiar filtros</button>
    </div>

    <div class="space-y-3"><ActivityCard v-for="a in paginated" :key="a.id" :activity="a" /></div>
    <button v-if="hasMore" class="mt-6 w-full py-3 rounded-xl border border-slate-700 text-slate-400 hover:text-slate-200 hover:border-slate-500 transition-colors text-sm" @click="page++">
      Cargar más ({{ filtered.length - paginated.length }} restantes)
    </button>
    <div v-if="filtered.length === 0" class="text-center py-16 text-slate-500">No hay actividades con estos filtros.</div>
  </div>
</template>
