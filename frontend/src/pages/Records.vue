<script setup lang="ts">
import { computed } from 'vue'
import { storeToRefs } from 'pinia'
import { useActivityStore } from '../stores/activity'
import { formatPace, formatDuration } from '../utils/formatters'
import type { CyclingBestEffort } from '../types/garmin'

const { records } = storeToRefs(useActivityStore())
const best = computed(() => records.value?.bestEfforts ?? [])
const cycling = computed(() => records.value?.cyclingBestEfforts ?? [])
const isGarmin = computed(() => cycling.value.some(e => e.kind != null))
const preds = computed(() => {
  const p = records.value?.racePredictions
  if (!p) return null
  const entries = [
    { label: '5 km', value: p.time5K, km: 5 }, { label: '10 km', value: p.time10K, km: 10 },
    { label: 'Media Maratón', value: p.timeHalfMarathon, km: 21.0975 }, { label: 'Maratón', value: p.timeMarathon, km: 42.195 },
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
    <h1 class="text-xl font-bold text-slate-100 mb-1">Récords Personales</h1>
    <p class="text-sm text-slate-500 mb-6">Datos directamente de Garmin Connect</p>

    <div v-if="!records" class="text-center py-16 text-slate-500 text-sm">No hay datos de récords. Sincroniza tu cuenta de Garmin desde Ajustes.</div>
    <div v-else class="space-y-4">
      <div v-if="preds" class="bg-slate-800/60 border border-slate-700/50 rounded-xl p-4">
        <h2 class="text-sm font-medium text-slate-200 mb-1">🎯 Predicciones Garmin</h2>
        <p v-if="preds.date" class="text-xs text-slate-500 mb-4">Estimación a {{ preds.date }}</p>
        <div class="grid grid-cols-2 sm:grid-cols-4 gap-3">
          <div v-for="e in preds.entries" :key="e.label" class="bg-slate-900/50 rounded-lg p-3 text-center">
            <div class="text-xs text-slate-500 mb-1">{{ e.label }}</div>
            <div class="font-mono text-slate-100 font-medium">{{ formatDuration(e.value) }}</div>
            <div class="text-xs text-slate-500 mt-0.5">{{ formatPace(Math.round(e.value / e.km)) }}</div>
          </div>
        </div>
      </div>

      <div v-if="best.length" class="bg-slate-800/60 border border-slate-700/50 rounded-xl p-4">
        <h2 class="text-sm font-medium text-slate-200 mb-4">🏃 Mejores esfuerzos (running)</h2>
        <div class="overflow-x-auto">
          <table class="w-full text-sm">
            <thead><tr class="text-left text-xs text-slate-500 border-b border-slate-700">
              <th class="pb-2 pr-4">Distancia</th><th class="pb-2 pr-4">Tiempo</th><th class="pb-2 pr-4">Ritmo</th><th class="pb-2 pr-4">Actividad</th><th class="pb-2">Fecha</th>
            </tr></thead>
            <tbody>
              <tr v-for="e in best" :key="e.km" class="border-b border-slate-800/60 hover:bg-slate-800/40">
                <td class="py-2.5 pr-4 font-medium text-slate-200">{{ e.label }}</td>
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
        <h2 class="text-sm font-medium text-slate-200 mb-4">🚴 Récords ciclismo {{ isGarmin ? '(Garmin Connect)' : '' }}</h2>
        <div class="overflow-x-auto">
          <table class="w-full text-sm">
            <thead><tr class="text-left text-xs text-slate-500 border-b border-slate-700">
              <th class="pb-2 pr-4">Tipo</th><th class="pb-2 pr-4">Valor</th><th class="pb-2 pr-4">Actividad</th><th class="pb-2">Fecha</th>
            </tr></thead>
            <tbody>
              <tr v-for="(e, i) in cycling" :key="i" class="border-b border-slate-800/60 hover:bg-slate-800/40">
                <td class="py-2.5 pr-4 font-medium text-slate-200">{{ e.label }}</td>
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
