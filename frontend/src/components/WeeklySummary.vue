<script setup lang="ts">
import { t } from '../i18n'
import { computed, ref } from 'vue'
import { useWeekComparison, type WeekTotals } from '../composables/useWeekComparison'
import { useActivityStore } from '../stores/activity'
import DeltaBadge from './DeltaBadge.vue'

const METRICS = [
  { id: 'count', label: t('m.sessions'), value: (w: WeekTotals) => w.count, format: (v: number) => String(v), unit: '' },
  { id: 'distance', label: t('m.distance'), value: (w: WeekTotals) => w.distance, format: (v: number) => v.toFixed(1), unit: ' km' },
  { id: 'duration', label: t('rec.time'), value: (w: WeekTotals) => w.duration / 3600, format: (v: number) => v.toFixed(1), unit: ' h' },
  { id: 'tss', label: t('m.tssLoad'), value: (w: WeekTotals) => w.tss, format: (v: number) => String(Math.round(v)), unit: '' },
  { id: 'elevation', label: t('m.elevation'), value: (w: WeekTotals) => w.elevation, format: (v: number) => String(Math.round(v)), unit: ' m' },
  { id: 'calories', label: t('m.calories'), value: (w: WeekTotals) => w.calories, format: (v: number) => String(Math.round(v)), unit: ' kcal' },
  { id: 'averageHR', label: t('m.avgHR'), value: (w: WeekTotals) => w.averageHR, format: (v: number) => String(Math.round(v)), unit: ' bpm' },
] as const
type MetricId = typeof METRICS[number]['id']
const DEFAULTS: MetricId[] = ['count', 'distance', 'duration', 'tss']
const PREF_KEY = 'weeklySummaryMetrics'

const store = useActivityStore()
const { current, previous } = useWeekComparison()
const customizing = ref(false)

// Stored with the user's settings in the database (no localStorage), so it follows the account across devices.
const selected = computed<MetricId[]>(() => {
  const saved = store.uiPreferences[PREF_KEY]
  if (!Array.isArray(saved)) return DEFAULTS
  const valid = [...new Set(saved.filter((id): id is MetricId => METRICS.some(m => m.id === id)))]
  return valid.length > 0 ? valid : DEFAULTS
})
const visible = computed(() => METRICS.filter(m => selected.value.includes(m.id)))

function toggle(id: MetricId) {
  const next = selected.value.includes(id) ? selected.value.filter(m => m !== id) : [...selected.value, id]
  if (next.length === 0) return
  store.setUiPreference(PREF_KEY, next)
}
</script>

<template>
  <section>
    <div class="flex items-center justify-between mb-3">
      <div>
        <div class="text-xs text-slate-500 uppercase tracking-widest">{{ t('ws.title') }}</div>
        <div class="text-xs text-slate-600 mt-1">{{ t('ws.subtitle') }}</div>
      </div>
      <button type="button" :aria-expanded="customizing" class="text-xs text-primary hover:text-primary/80" @click="customizing = !customizing">
        {{ customizing ? t('ws.done') : t('ws.customize') }}
      </button>
    </div>

    <div v-if="customizing" class="flex flex-wrap gap-2 mb-3" :aria-label="t('ws.aria')">
      <button
        v-for="m in METRICS" :key="m.id" type="button" :aria-pressed="selected.includes(m.id)"
        class="px-3 py-1.5 rounded-lg border text-xs transition-colors"
        :class="selected.includes(m.id) ? 'border-primary/50 bg-primary/20 text-slate-100' : 'border-slate-700/50 bg-slate-800/40 text-slate-400 hover:text-slate-200'"
        @click="toggle(m.id)"
      >{{ selected.includes(m.id) ? '✓ ' : '' }}{{ m.label }}</button>
    </div>

    <div class="grid grid-cols-2 sm:grid-cols-4 gap-3">
      <div v-for="m in visible" :key="m.id" class="bg-slate-800/50 border border-slate-700/40 rounded-xl p-4 hover:border-slate-600/60 transition-colors">
        <div class="text-xs text-slate-500 uppercase tracking-wider mb-2">{{ m.label }}</div>
        <div class="text-2xl font-bold text-slate-100 mb-1">{{ m.format(m.value(current)) }}<span class="text-sm text-slate-500 ml-1">{{ m.unit.trim() }}</span></div>
        <DeltaBadge :value="m.value(current) - m.value(previous)" :unit="m.unit ? ` ${m.unit.trim()}` : ''" :decimals="1" />
      </div>
    </div>
  </section>
</template>
