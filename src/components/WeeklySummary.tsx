import { useState } from 'react'
import { useWeekComparison } from '../hooks/useWeekComparison'
import DeltaBadge from './DeltaBadge'
import type { WeekTotals } from '../hooks/useWeekComparison'

const METRICS = [
  { id: 'count', label: 'Sesiones', value: (week: WeekTotals) => week.count, format: (value: number) => String(value), unit: '' },
  { id: 'distance', label: 'Distancia', value: (week: WeekTotals) => week.distance, format: (value: number) => value.toFixed(1), unit: ' km' },
  { id: 'duration', label: 'Tiempo', value: (week: WeekTotals) => week.duration / 3600, format: (value: number) => value.toFixed(1), unit: ' h' },
  { id: 'tss', label: 'Carga (TSS)', value: (week: WeekTotals) => week.tss, format: (value: number) => String(Math.round(value)), unit: '' },
  { id: 'elevation', label: 'Desnivel', value: (week: WeekTotals) => week.elevation, format: (value: number) => String(Math.round(value)), unit: ' m' },
  { id: 'calories', label: 'Calorías', value: (week: WeekTotals) => week.calories, format: (value: number) => String(Math.round(value)), unit: ' kcal' },
  { id: 'averageHR', label: 'FC media', value: (week: WeekTotals) => week.averageHR, format: (value: number) => String(Math.round(value)), unit: ' bpm' },
] as const

type MetricId = typeof METRICS[number]['id']
const DEFAULT_METRICS: MetricId[] = ['count', 'distance', 'duration', 'tss']
const STORAGE_KEY = 'garmin-stats.weekly-summary.metrics'

function readSelectedMetrics(): MetricId[] {
  const saved = localStorage.getItem(STORAGE_KEY)
  if (!saved) return DEFAULT_METRICS

  try {
    const parsed: unknown = JSON.parse(saved)
    if (!Array.isArray(parsed)) return DEFAULT_METRICS
    const valid = [...new Set(parsed.filter((id): id is MetricId => METRICS.some(metric => metric.id === id)))]
    return valid.length > 0 ? valid : DEFAULT_METRICS
  } catch (error) {
    console.warn('[WeeklySummary] No se pudieron leer las métricas guardadas:', error)
    return DEFAULT_METRICS
  }
}

export default function WeeklySummary() {
  const { current, previous } = useWeekComparison()
  const [selectedMetrics, setSelectedMetrics] = useState<MetricId[]>(readSelectedMetrics)
  const [customizing, setCustomizing] = useState(false)

  function toggleMetric(id: MetricId) {
    const next = selectedMetrics.includes(id)
      ? selectedMetrics.filter(metric => metric !== id)
      : [...selectedMetrics, id]
    if (next.length === 0) return
    localStorage.setItem(STORAGE_KEY, JSON.stringify(next))
    setSelectedMetrics(next)
  }

  return (
    <section>
      <div className="flex items-center justify-between mb-3">
        <div>
          <div className="text-xs text-slate-500 uppercase tracking-widest">Resumen semanal</div>
          <div className="text-xs text-slate-600 mt-1">Semana actual frente a los mismos días de la anterior</div>
        </div>
        <button
          type="button"
          onClick={() => setCustomizing(open => !open)}
          aria-expanded={customizing}
          className="text-xs text-primary hover:text-primary/80"
        >
          {customizing ? 'Listo' : 'Personalizar'}
        </button>
      </div>

      {customizing && (
        <div className="flex flex-wrap gap-2 mb-3" aria-label="Métricas del resumen semanal">
          {METRICS.map(metric => {
            const selected = selectedMetrics.includes(metric.id)
            return (
              <button
                key={metric.id}
                type="button"
                aria-pressed={selected}
                onClick={() => toggleMetric(metric.id)}
                className={`px-3 py-1.5 rounded-lg border text-xs transition-colors ${
                  selected
                    ? 'border-primary/50 bg-primary/20 text-slate-100'
                    : 'border-slate-700/50 bg-slate-800/40 text-slate-400 hover:text-slate-200'
                }`}
              >
                {selected ? '✓ ' : ''}{metric.label}
              </button>
            )
          })}
        </div>
      )}

      <div className="grid grid-cols-2 sm:grid-cols-4 gap-3">
        {METRICS.filter(metric => selectedMetrics.includes(metric.id)).map(metric => {
          const value = metric.value(current)
          const previousValue = metric.value(previous)
          return (
            <div key={metric.id} className="bg-slate-800/50 border border-slate-700/40 rounded-xl p-4 hover:border-slate-600/60 transition-colors">
              <div className="text-xs text-slate-500 uppercase tracking-wider mb-2">{metric.label}</div>
              <div className="text-2xl font-bold text-slate-100 mb-1">
                {metric.format(value)}<span className="text-sm text-slate-500 ml-1">{metric.unit.trim()}</span>
              </div>
              <DeltaBadge
                value={value - previousValue}
                unit={metric.unit ? ` ${metric.unit.trim()}` : ''}
                decimals={1}
              />
            </div>
          )
        })}
      </div>
    </section>
  )
}
