<script setup lang="ts">
import { t, dateTag } from '../i18n'
import type { ActivitySummary } from '../types/garmin'
import { formatDistance, formatDuration, formatPace } from '../utils/formatters'
import MetricCard from './MetricCard.vue'

defineProps<{ activity: ActivitySummary }>()
</script>

<template>
  <div class="grid grid-cols-2 sm:grid-cols-4 xl:grid-cols-5 auto-rows-fr gap-2">
    <MetricCard compact :label="t('m.distance')" :value="formatDistance(activity.distance, activity.sport)" />
    <MetricCard compact :label="t('m.duration')" :value="formatDuration(activity.duration)" />
    <MetricCard v-if="activity.sport === 'running' && activity.avgPace" compact color="#3b82f6" :label="t('m.avgPace')" :value="formatPace(activity.avgPace)" />
    <MetricCard v-else-if="activity.sport === 'cycling' && activity.avgSpeed" compact :label="t('m.speed')" :value="activity.avgSpeed" unit="km/h" />
    <MetricCard v-else compact :label="t('m.calories')" :value="activity.calories" unit="kcal" />
    <MetricCard compact :color="activity.avgHR > 0 ? '#ef4444' : undefined" :label="t('m.avgHr')" :value="activity.avgHR > 0 ? activity.avgHR : '–'" :unit="activity.avgHR > 0 ? 'bpm' : ''" />
    <MetricCard compact :color="activity.maxHR > 0 ? '#ef4444' : undefined" :label="t('settings.maxHr')" :value="activity.maxHR > 0 ? activity.maxHR : '–'" :unit="activity.maxHR > 0 ? 'bpm' : ''" />
    <MetricCard compact color="#22c55e" :label="t('m.elevGain')" :value="activity.elevationGain" unit="m" />
    <MetricCard compact color="#22c55e" :label="t('m.elevLoss')" :value="activity.elevationLoss" unit="m" />
    <MetricCard compact :color="activity.maxElevation != null ? '#22c55e' : undefined" :label="t('m.maxAlt')" :value="activity.maxElevation ?? '–'" :unit="activity.maxElevation != null ? 'm' : ''" />
    <MetricCard compact :label="t('m.avgTemp')" :value="activity.avgTemperature != null ? activity.avgTemperature.toLocaleString(dateTag(), { maximumFractionDigits: 1 }) : '–'" :unit="activity.avgTemperature != null ? '°C' : ''" />
    <MetricCard v-if="activity.tss != null" compact label="TSS" :value="Math.round(activity.tss)" />
    <MetricCard v-if="activity.sport === 'cycling' && activity.avgPower" compact color="#a78bfa" :label="t('m.avgPower')" :value="activity.avgPower" unit="W" />
    <MetricCard v-else-if="activity.sport === 'cycling' && activity.normalizedPower" compact color="#a78bfa" :label="t('m.np')" :value="activity.normalizedPower" unit="W" />
    <MetricCard v-else-if="activity.sport === 'running' && activity.avgCadence" compact :label="t('m.cadence')" :value="activity.avgCadence" unit="spm" />
  </div>
</template>
