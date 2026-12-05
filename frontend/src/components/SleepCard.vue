<script setup lang="ts">
import { t } from '../i18n'
import { computed } from 'vue'
import type { SleepEntry } from '../types/garmin'
import { sleepHrs as hrs, sleepScoreColor } from '../utils/sleep'

const props = defineProps<{ entry: SleepEntry }>()
const pct = (v: number) => (props.entry.durationSeconds > 0 ? (v / props.entry.durationSeconds) * 100 : 0)
const sc = computed(() => sleepScoreColor(props.entry.score))
</script>

<template>
  <div class="bg-slate-800/60 border border-slate-700/50 rounded-xl p-4">
    <div class="flex items-start justify-between mb-3">
      <div>
        <div class="text-sm font-medium text-slate-200">{{ entry.date }}</div>
        <div class="text-xs text-slate-500 mt-0.5">{{ hrs(entry.durationSeconds) }}</div>
      </div>
      <div v-if="entry.score != null" class="text-2xl font-black" :style="{ color: sc }">{{ entry.score }}</div>
    </div>
    <div class="flex h-2 rounded-full overflow-hidden gap-px mb-3">
      <div :style="{ width: `${pct(entry.deepSeconds)}%`, background: '#6366f1' }" :title="`Profundo: ${hrs(entry.deepSeconds)}`" />
      <div :style="{ width: `${pct(entry.remSeconds)}%`, background: '#a855f7' }" :title="`REM: ${hrs(entry.remSeconds)}`" />
      <div :style="{ width: `${pct(entry.lightSeconds)}%`, background: '#475569' }" :title="`Ligero: ${hrs(entry.lightSeconds)}`" />
      <div :style="{ width: `${pct(entry.awakeSeconds)}%`, background: '#ef444440' }" :title="`Despierto: ${hrs(entry.awakeSeconds)}`" />
    </div>
    <div class="grid grid-cols-3 gap-2 text-center">
      <div><div class="text-xs font-medium text-indigo-400">{{ hrs(entry.deepSeconds) }}</div><div class="text-xs text-slate-500">{{ t('dash.deep') }}</div></div>
      <div><div class="text-xs font-medium text-purple-400">{{ hrs(entry.remSeconds) }}</div><div class="text-xs text-slate-500">REM</div></div>
      <div><div class="text-xs font-medium text-slate-400">{{ hrs(entry.lightSeconds) }}</div><div class="text-xs text-slate-500">{{ t('dash.light') }}</div></div>
    </div>
    <div v-if="entry.avgHRV != null || entry.restingHR != null || entry.avgSpO2 != null" class="flex gap-4 mt-3 pt-3 border-t border-slate-700/50">
      <div v-if="entry.avgHRV != null" class="text-center"><div class="text-xs font-semibold text-cyan-400">{{ Math.round(entry.avgHRV) }}</div><div class="text-xs text-slate-500">HRV</div></div>
      <div v-if="entry.restingHR != null" class="text-center"><div class="text-xs font-semibold text-rose-400">{{ entry.restingHR }}</div><div class="text-xs text-slate-500">{{ t('sleep.restHr') }}</div></div>
      <div v-if="entry.avgSpO2 != null" class="text-center"><div class="text-xs font-semibold text-primary">{{ entry.avgSpO2.toFixed(1) }}%</div><div class="text-xs text-slate-500">SpO₂</div></div>
    </div>
  </div>
</template>
