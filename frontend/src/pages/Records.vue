<script setup lang="ts">
import { t } from '../i18n'
import { computed } from 'vue'
import { storeToRefs } from 'pinia'
import { useActivityStore } from '../stores/activity'
import { formatPace, formatDuration } from '../utils/formatters'
import type { CyclingBestEffort } from '../types/garmin'

// Labels are stored by the backend in English (older rows may hold Spanish ones); show them in the UI language.
const RECORD_LABELS: Record<string, string> = {
  'Half marathon': 'rec.halfMarathon', 'Media maratón': 'rec.halfMarathon', 'Media Maratón': 'rec.halfMarathon',
  'Marathon': 'rec.marathon', 'Maratón': 'rec.marathon',
  'Longest ride': 'rec.longestRide', 'Ruta más larga': 'rec.longestRide',
  'Biggest climb': 'rec.biggestClimb', 'Mayor ascenso': 'rec.biggestClimb',
}
function recordLabel(label: string) { const k = RECORD_LABELS[label]; return k ? t(k) : label }

const { records } = storeToRefs(useActivityStore())
const best = computed(() => records.value?.bestEfforts ?? [])
const cycling = computed(() => records.value?.cyclingBestEfforts ?? [])
const isGarmin = computed(() => cycling.value.some(e => e.kind != null))
const preds = computed(() => {
  const p = records.value?.racePredictions
  if (!p) return null
  const entries = [
    { label: '5 km', value: p.time5K, km: 5 }, { label: '10 km', value: p.time10K, km: 10 },
    { label: t('rec.halfMarathon'), value: p.timeHalfMarathon, km: 21.0975 }, { label: t('rec.marathon'), value: p.timeMarathon, km: 42.195 },
  ].filter((e): e is { label: string; value: number; km: number } => e.value != null)
  return entries.length ? { date: p.calendarDate, entries } : null
})

function cyclingValue(e: CyclingBestEffort) {
  if (e.kind === 'distance') return `${(e.value! / 1000).toFixed(1)} km`
  if (e.kind === 'time') return formatDuration(e.value!)
  if (e.kind === 'elevation') return `${Math.round(e.value!)} m ↑`
  return e.speed != null ? `${e.speed.toFixed(1)} km/h · ${formatDuration(e.duration!)}` : '–'
}
</script>

<template>
  <div class="flex-1 p-6 overflow-y-auto">
    <h1 class="text-xl font-bold text-slate-100 mb-1">{{ t('rec.title') }}</h1>
    <p class="text-sm text-slate-500 mb-6">{{ t('rec.subtitle') }}</p>

    <div v-if="!records" class="text-center py-16 text-slate-500 text-sm">{{ t('rec.empty') }}</div>
    <div v-else class="space-y-4">
      <div v-if="preds" class="bg-slate-800/60 border border-slate-700/50 rounded-xl p-4">
        <h2 class="text-sm font-medium text-slate-200 mb-1">{{ t('rec.predictions') }}</h2>
        <p v-if="preds.date" class="text-xs text-slate-500 mb-4">{{ t('rec.estimateAt', { date: preds.date }) }}</p>
        <div class="grid grid-cols-2 sm:grid-cols-4 gap-3">
          <div v-for="e in preds.entries" :key="e.label" class="bg-slate-900/50 rounded-lg p-3 text-center">
            <div class="text-xs text-slate-500 mb-1">{{ e.label }}</div>
            <div class="font-mono text-slate-100 font-medium">{{ formatDuration(e.value) }}</div>
            <div class="text-xs text-slate-500 mt-0.5">{{ formatPace(Math.round(e.value / e.km)) }}</div>
          </div>
        </div>
      </div>

      <div v-if="best.length" class="bg-slate-800/60 border border-slate-700/50 rounded-xl p-4">
        <h2 class="text-sm font-medium text-slate-200 mb-4">{{ t('rec.bestEfforts') }}</h2>
        <div class="overflow-x-auto">
          <table class="w-full text-sm">
            <thead><tr class="text-left text-xs text-slate-500 border-b border-slate-700">
              <th class="pb-2 pr-4">{{ t('m.distance') }}</th><th class="pb-2 pr-4">{{ t('rec.time') }}</th><th class="pb-2 pr-4">{{ t('m.pace') }}</th><th class="pb-2 pr-4">{{ t('rec.activity') }}</th><th class="pb-2">{{ t('rec.date') }}</th>
            </tr></thead>
            <tbody>
              <tr v-for="e in best" :key="e.km" class="border-b border-slate-800/60 hover:bg-slate-800/40">
                <td class="py-2.5 pr-4 font-medium text-slate-200">{{ recordLabel(e.label) }}</td>
                <td class="py-2.5 pr-4 font-mono text-slate-200">{{ formatDuration(e.duration) }}</td>
                <td class="py-2.5 pr-4 font-mono text-slate-400">{{ formatPace(e.pace) }}</td>
                <td class="py-2.5 pr-4 text-slate-400 truncate max-w-[180px]"><router-link :to="`/activity/${e.activityId}`" class="text-primary hover:text-primary/80 hover:underline">{{ e.title }}</router-link></td>
                <td class="py-2.5 text-slate-500">{{ e.date }}</td>
              </tr>
            </tbody>
          </table>
        </div>
      </div>

      <div v-if="cycling.length" class="bg-slate-800/60 border border-slate-700/50 rounded-xl p-4">
        <h2 class="text-sm font-medium text-slate-200 mb-4">{{ t('rec.cyclingRecords') }} {{ isGarmin ? t('rec.source') : '' }}</h2>
        <div class="overflow-x-auto">
          <table class="w-full text-sm">
            <thead><tr class="text-left text-xs text-slate-500 border-b border-slate-700">
              <th class="pb-2 pr-4">{{ t('rec.type') }}</th><th class="pb-2 pr-4">{{ t('rec.value') }}</th><th class="pb-2 pr-4">{{ t('rec.activity') }}</th><th class="pb-2">{{ t('rec.date') }}</th>
            </tr></thead>
            <tbody>
              <tr v-for="(e, i) in cycling" :key="i" class="border-b border-slate-800/60 hover:bg-slate-800/40">
                <td class="py-2.5 pr-4 font-medium text-slate-200">{{ recordLabel(e.label) }}</td>
                <td class="py-2.5 pr-4 font-mono text-slate-200">{{ cyclingValue(e) }}</td>
                <td class="py-2.5 pr-4 text-slate-400 truncate max-w-[200px]">
                  <router-link :to="`/activity/${e.activityId}`" class="text-primary hover:text-primary/80 hover:underline">{{ e.title }}</router-link>
                  <span v-if="e.distance != null" class="text-slate-600"> ({{ e.distance.toFixed(1) }} km)</span>
                </td>
                <td class="py-2.5 text-slate-500">{{ e.date }}</td>
              </tr>
            </tbody>
          </table>
        </div>
      </div>
    </div>
  </div>
</template>
