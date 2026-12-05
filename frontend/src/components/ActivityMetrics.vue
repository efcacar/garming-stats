<script setup lang="ts">
import type { ActivitySummary } from '../types/garmin'
import { formatDistance, formatDuration, formatPace } from '../utils/formatters'
import MetricCard from './MetricCard.vue'

defineProps<{ activity: ActivitySummary }>()
</script>

<template>
  <div class="grid grid-cols-2 sm:grid-cols-4 xl:grid-cols-5 auto-rows-fr gap-2">
    <MetricCard compact label="Distancia" :value="formatDistance(activity.distance, activity.sport)" />
    <MetricCard compact label="Duración" :value="formatDuration(activity.duration)" />
    <MetricCard v-if="activity.sport === 'running' && activity.avgPace" compact color="#3b82f6" label="Ritmo medio" :value="formatPace(activity.avgPace)" />
    <MetricCard v-else-if="activity.sport === 'cycling' && activity.avgSpeed" compact label="Velocidad" :value="activity.avgSpeed" unit="km/h" />
    <MetricCard v-else compact label="Calorías" :value="activity.calories" unit="kcal" />
    <MetricCard compact :color="activity.avgHR > 0 ? '#ef4444' : undefined" label="FC Media" :value="activity.avgHR > 0 ? activity.avgHR : '–'" :unit="activity.avgHR > 0 ? 'bpm' : ''" />
    <MetricCard compact :color="activity.maxHR > 0 ? '#ef4444' : undefined" label="FC Máxima" :value="activity.maxHR > 0 ? activity.maxHR : '–'" :unit="activity.maxHR > 0 ? 'bpm' : ''" />
    <MetricCard compact color="#22c55e" label="Elevación +" :value="activity.elevationGain" unit="m" />
    <MetricCard compact color="#22c55e" label="Descenso" :value="activity.elevationLoss" unit="m" />
    <MetricCard compact :color="activity.maxElevation != null ? '#22c55e' : undefined" label="Altitud máx." :value="activity.maxElevation ?? '–'" :unit="activity.maxElevation != null ? 'm' : ''" />
    <MetricCard compact label="Temperatura media" :value="activity.avgTemperature != null ? activity.avgTemperature.toLocaleString('es-ES', { maximumFractionDigits: 1 }) : '–'" :unit="activity.avgTemperature != null ? '°C' : ''" />
    <MetricCard v-if="activity.tss != null" compact label="TSS" :value="Math.round(activity.tss)" />
    <MetricCard v-if="activity.sport === 'cycling' && activity.avgPower" compact color="#a78bfa" label="Potencia media" :value="activity.avgPower" unit="W" />
    <MetricCard v-else-if="activity.sport === 'cycling' && activity.normalizedPower" compact color="#a78bfa" label="Potencia NP" :value="activity.normalizedPower" unit="W" />
    <MetricCard v-else-if="activity.sport === 'running' && activity.avgCadence" compact label="Cadencia" :value="activity.avgCadence" unit="spm" />
  </div>
</template>
