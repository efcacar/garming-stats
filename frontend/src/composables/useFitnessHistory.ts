import { computed } from 'vue'
import { storeToRefs } from 'pinia'
import { useActivityStore } from '../stores/activity'
import { calculateFitnessHistory } from '../utils/calculations'

export function useFitnessHistory() {
  const { activities, settings } = storeToRefs(useActivityStore())
  const history = computed(() => calculateFitnessHistory(activities.value, settings.value))
  const current = computed(() => (history.value.length > 0 ? history.value[history.value.length - 1] : null))
  const sparkPoints = computed(() =>
    history.value.slice(-60).map(p => ({ date: p.date.slice(5), ctl: Math.round(p.ctl), atl: Math.round(p.atl), tsb: Math.round(p.tsb) })),
  )
  return { history, current, sparkPoints }
}
