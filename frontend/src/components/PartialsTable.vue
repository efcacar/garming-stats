<script setup lang="ts">
import { t, dateTag } from '../i18n'
import { computed } from 'vue'
import type { Lap, Sport } from '../types/garmin'
import { formatDuration, formatPace } from '../utils/formatters'

const props = defineProps<{ laps: Lap[]; sport: Sport }>()
const hasPower = computed(() => props.laps.some(l => l.avgPower != null))
const label = (d: number) => (props.sport === 'swimming' ? `${Math.round(d * 1000)} m` : `${d.toLocaleString(dateTag(), { maximumFractionDigits: 3 })} km`)

const rows = computed(() => {
  let distance = 0
  return props.laps.map(lap => {
    const start = distance
    distance += lap.distance
    return { lap, start, end: distance }
  })
})
</script>

<template>
  <div class="overflow-x-auto">
    <table class="w-full text-xs text-left whitespace-nowrap">
      <thead class="text-slate-500">
        <tr>
          <th class="pb-2 pr-4 font-medium">{{ t('pt.cumulative') }}</th>
          <th class="pb-2 pr-4 font-medium">{{ t('pt.partial') }}</th>
          <th class="pb-2 pr-4 font-medium">{{ t('rec.time') }}</th>
          <th v-if="sport === 'running'" class="pb-2 pr-4 font-medium">{{ t('m.pace') }}</th>
          <th v-if="sport === 'cycling'" class="pb-2 pr-4 font-medium">{{ t('m.speed') }}</th>
          <th class="pb-2 pr-4 font-medium">{{ t('m.hr') }}</th>
          <th v-if="hasPower" class="pb-2 pr-4 font-medium">{{ t('m.power') }}</th>
          <th class="pb-2 font-medium">{{ t('pt.elev') }}</th>
        </tr>
      </thead>
      <tbody>
        <tr v-for="{ lap, start, end } in rows" :key="lap.index" class="border-t border-slate-700/30 text-slate-300 tabular-nums">
          <td class="py-2 pr-4">{{ label(start) }} – {{ label(end) }}</td>
          <td class="py-2 pr-4">{{ label(lap.distance) }}</td>
          <td class="py-2 pr-4">{{ formatDuration(lap.duration) }}</td>
          <td v-if="sport === 'running'" class="py-2 pr-4">{{ formatPace(lap.avgPace) }}</td>
          <td v-if="sport === 'cycling'" class="py-2 pr-4">{{ lap.avgSpeed != null ? `${lap.avgSpeed} km/h` : '–' }}</td>
          <td class="py-2 pr-4">{{ lap.avgHR != null ? `${lap.avgHR} bpm` : '–' }}</td>
          <td v-if="hasPower" class="py-2 pr-4">{{ lap.avgPower != null ? `${lap.avgPower} W` : '–' }}</td>
          <td class="py-2">+{{ lap.elevationGain }} / {{ lap.elevationLoss != null ? `−${lap.elevationLoss}` : '–' }} m</td>
        </tr>
      </tbody>
    </table>
  </div>
</template>
