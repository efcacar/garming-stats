import { computed } from 'vue'
import { storeToRefs } from 'pinia'
import { useActivityStore } from '../stores/activity'

export function useTrainingStreak() {
  const { activities } = storeToRefs(useActivityStore())
  return computed(() => {
    const activeDays = new Set(activities.value.map(a => a.startTime.slice(0, 10)))
    const candidate = new Date()
    let iso = candidate.toISOString().slice(0, 10)
    // Allow the streak to start from yesterday if today has no activity yet
    if (!activeDays.has(iso)) {
      candidate.setDate(candidate.getDate() - 1)
      iso = candidate.toISOString().slice(0, 10)
      if (!activeDays.has(iso)) return 0
    }
    let streak = 0
    while (activeDays.has(iso)) {
      streak++
      candidate.setDate(candidate.getDate() - 1)
      iso = candidate.toISOString().slice(0, 10)
    }
    return streak
  })
}
