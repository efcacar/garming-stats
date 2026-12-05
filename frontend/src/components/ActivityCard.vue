<script setup lang="ts">
import { t } from '../i18n'
import { computed } from 'vue'
import type { ActivitySummary } from '../types/garmin'
import { formatPace, formatDuration, formatDistance, formatDate, sportLabel, sportColor, sportIcon } from '../utils/formatters'
import ActivityMetrics from './ActivityMetrics.vue'

const props = defineProps<{ activity: ActivitySummary; compact?: boolean }>()
const color = computed(() => sportColor(props.activity.sport))
const third = computed(() => {
  const a = props.activity
  if (a.sport === 'running' && a.avgPace) return { label: t('m.pace'), value: formatPace(a.avgPace) }
  if (a.sport === 'cycling' && a.avgSpeed) return { label: t('m.speed'), value: `${a.avgSpeed} km/h` }
  if (a.sport === 'swimming' && a.swolf) return { label: 'SWOLF', value: String(Math.round(a.swolf)) }
  return { label: t('m.avgHr'), value: a.avgHR > 0 ? `${a.avgHR} bpm` : '–' }
})
</script>

<template>
  <router-link
    :to="`/activity/${activity.id}`"
    class="block bg-slate-800/60 border border-slate-700/50 rounded-xl p-4 hover:border-slate-500/70 hover:bg-slate-800 transition-colors"
  >
    <div class="flex items-center gap-2 mb-2">
      <span class="text-xl">{{ sportIcon(activity.sport) }}</span>
      <div class="flex-1 min-w-0">
        <div class="text-sm font-medium text-slate-200 truncate">{{ activity.title }}</div>
        <div class="text-xs text-slate-500">{{ formatDate(activity.startTime) }} · {{ sportLabel(activity.sport) }}</div>
      </div>
      <div v-if="activity.aerobicTE != null" class="text-xs px-2 py-0.5 rounded-full border" :style="{ color, borderColor: color + '40', background: color + '15' }">
        TE {{ activity.aerobicTE.toFixed(1) }}
      </div>
    </div>

    <div v-if="compact" class="grid grid-cols-3 gap-2 mt-3">
      <div><div class="text-xs text-slate-500">{{ t('m.distance') }}</div><div class="text-sm font-medium text-slate-200">{{ formatDistance(activity.distance, activity.sport) }}</div></div>
      <div><div class="text-xs text-slate-500">{{ t('m.duration') }}</div><div class="text-sm font-medium text-slate-200">{{ formatDuration(activity.duration) }}</div></div>
      <div><div class="text-xs text-slate-500">{{ third.label }}</div><div class="text-sm font-medium text-slate-200">{{ third.value }}</div></div>
    </div>
    <div v-else class="mt-3"><ActivityMetrics :activity="activity" /></div>
  </router-link>
</template>
