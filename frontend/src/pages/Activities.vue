<script setup lang="ts">
import { t, dateTag } from '../i18n'
import { computed, ref } from 'vue'
import { storeToRefs } from 'pinia'
import { useActivityStore } from '../stores/activity'
import type { Sport } from '../types/garmin'
import { sportIcon, sportLabel } from '../utils/formatters'
import ActivityCard from '../components/ActivityCard.vue'

const sportLabelFull = (s: string) => `${sportIcon(s as Sport)} ${sportLabel(s as Sport)}`
const DISTANCE_RANGES = [
  { value: 'all', label: t('acts.anyDistance'), min: 0, max: Infinity },
  { value: '0-5', label: '< 5 km', min: 0, max: 5 },
  { value: '5-10', label: '5 – 10 km', min: 5, max: 10 },
  { value: '10-21', label: '10 – 21 km', min: 10, max: 21 },
  { value: '21-42', label: '21 – 42 km', min: 21, max: 42 },
  { value: '42+', label: '> 42 km', min: 42, max: Infinity },
]
const SORT_OPTIONS = [
  { value: 'date-desc', label: t('sort.dateDesc') }, { value: 'date-asc', label: t('sort.dateAsc') },
  { value: 'dist-desc', label: t('sort.distDesc') }, { value: 'dist-asc', label: t('sort.distAsc') },
  { value: 'dur-desc', label: t('sort.durDesc') }, { value: 'ele-desc', label: t('sort.eleDesc') },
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
    sportLabel(a).localeCompare(sportLabel(b), dateTag())))
const sportOptions = computed(() => [{ value: 'all' as const, label: t('acts.all') }, ...availableSports.value.map(s => ({ value: s, label: sportLabelFull(s) }))])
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
    <div class="flex items-center justify-between mb-4"><h1 class="text-xl font-bold text-slate-100">{{ t('nav.activities') }}</h1></div>

    <div class="flex flex-wrap items-center gap-3 mb-6">
      <div class="flex flex-wrap items-center gap-2">
        <span class="text-xs text-slate-500">{{ t('acts.sport') }}</span>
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
        <span class="text-xs text-slate-500">{{ t('acts.year') }}</span>
        <select v-model="yearFilter" :class="selectCls" @change="page = 0">
          <option v-for="y in years" :key="y" :value="y">{{ y === 'all' ? t('acts.allYears') : y }}</option>
        </select>
      </div>
      <div class="flex items-center gap-2">
        <span class="text-xs text-slate-500">{{ t('m.distance') }}</span>
        <select v-model="distFilter" :class="selectCls" @change="page = 0">
          <option v-for="r in DISTANCE_RANGES" :key="r.value" :value="r.value">{{ r.label }}</option>
        </select>
      </div>
      <div class="flex items-center gap-2">
        <span class="text-xs text-slate-500">{{ t('acts.sort') }}</span>
        <select v-model="sortBy" :class="selectCls" @change="page = 0">
          <option v-for="o in SORT_OPTIONS" :key="o.value" :value="o.value">{{ o.label }}</option>
        </select>
      </div>
      <span class="text-sm text-slate-500">{{ t('acts.count', { n: filtered.length }) }}</span>
      <button v-if="isFiltered" class="text-xs text-slate-500 hover:text-slate-300 underline" @click="resetFilters">{{ t('acts.clear') }}</button>
    </div>

    <div class="space-y-3"><ActivityCard v-for="a in paginated" :key="a.id" :activity="a" /></div>
    <button v-if="hasMore" class="mt-6 w-full py-3 rounded-xl border border-slate-700 text-slate-400 hover:text-slate-200 hover:border-slate-500 transition-colors text-sm" @click="page++">
      {{ t('acts.loadMore', { n: filtered.length - paginated.length }) }}
    </button>
    <div v-if="filtered.length === 0" class="text-center py-16 text-slate-500">{{ t('acts.none') }}</div>
  </div>
</template>
