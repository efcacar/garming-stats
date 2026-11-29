import { useMemo, useState } from 'react'
import { Link } from 'react-router-dom'
import { useActivityStore } from '../stores/activityStore'
import type { ActivitySummary } from '../types/garmin'
import { estimateTSS } from '../utils/calculations'
import {
  formatDate,
  formatDistance,
  formatDuration,
  formatPace,
  formatShortDate,
  sportIcon,
  sportLabel,
} from '../utils/formatters'

interface Metric {
  label: string
  get: (activity: ActivitySummary) => number | null
  format: (value: number) => string
}

function activityOption(activity: ActivitySummary): string {
  const distance = activity.distance > 0 ? ` · ${formatDistance(activity.distance, activity.sport)}` : ''
  return `${formatShortDate(activity.startTime, true)} · ${activity.title}${distance}`
}

export default function ActivityComparison() {
  const activities = useActivityStore(s => s.activities)
  const settings = useActivityStore(s => s.settings)
  const [firstId, setFirstId] = useState<number | null>(null)
  const [secondId, setSecondId] = useState<number | null>(null)

  const first = activities.find(activity => activity.id === firstId) ?? activities[0]
  const comparableActivities = useMemo(
    () => first ? activities.filter(activity => activity.sport === first.sport && activity.id !== first.id) : [],
    [activities, first],
  )
  const second = comparableActivities.find(activity => activity.id === secondId) ?? comparableActivities[0]

  const metrics = useMemo(() => {
    if (!first || !second) return []

    const definitions: Metric[] = [
      { label: 'Distancia', get: activity => activity.distance, format: value => formatDistance(value, first.sport) },
      { label: 'Duración', get: activity => activity.duration, format: formatDuration },
      { label: 'Frecuencia cardíaca media', get: activity => activity.avgHR > 0 ? activity.avgHR : null, format: value => `${Math.round(value)} bpm` },
      { label: 'Desnivel positivo', get: activity => activity.elevationGain, format: value => `${Math.round(value)} m` },
      { label: 'Calorías', get: activity => activity.calories > 0 ? activity.calories : null, format: value => `${Math.round(value)} kcal` },
      { label: 'Carga estimada (TSS)', get: activity => estimateTSS(activity, settings), format: value => String(Math.round(value)) },
      { label: 'Efecto aeróbico', get: activity => activity.aerobicTE, format: value => value.toFixed(1) },
    ]

    if (first.sport === 'running' || first.sport === 'swimming') {
      definitions.push({ label: 'Ritmo medio', get: activity => activity.avgPace, format: formatPace })
    }
    if (first.sport === 'cycling') {
      definitions.push(
        { label: 'Velocidad media', get: activity => activity.avgSpeed, format: value => `${value.toFixed(1)} km/h` },
        { label: 'Potencia media', get: activity => activity.avgPower, format: value => `${Math.round(value)} W` },
      )
    }
    if (first.sport === 'running' || first.sport === 'cycling') {
      definitions.push({ label: 'Cadencia media', get: activity => activity.avgCadence, format: value => `${Math.round(value)} rpm` })
    }
    if (first.sport === 'running') {
      definitions.push({ label: 'VO₂ máx', get: activity => activity.vo2max, format: value => value.toFixed(1) })
    }
    if (first.sport === 'swimming') {
      definitions.push({ label: 'SWOLF', get: activity => activity.swolf ?? null, format: value => String(Math.round(value)) })
    }

    return definitions.filter(metric => metric.get(first) != null || metric.get(second) != null)
  }, [first, second, settings])

  if (activities.length === 0) {
    return (
      <div className="flex-1 flex items-center justify-center text-slate-500 text-sm">
        Aún no hay actividades para comparar.
      </div>
    )
  }

  return (
    <div className="flex-1 p-6 overflow-y-auto">
      <h1 className="text-xl font-bold text-slate-100 mb-1">Comparar actividades</h1>
      <p className="text-sm text-slate-500 mb-6">Elige dos actividades del mismo deporte para comparar sus métricas.</p>

      <div className="grid grid-cols-1 md:grid-cols-2 gap-4 mb-6">
        <ActivityPicker
          label="Actividad de referencia"
          activities={activities}
          value={first?.id}
          onChange={value => setFirstId(Number(value))}
        />
        <ActivityPicker
          label="Comparar con"
          activities={comparableActivities}
          value={second?.id}
          onChange={value => setSecondId(Number(value))}
          disabled={!first || comparableActivities.length === 0}
          emptyLabel={first ? `No hay otra actividad de ${sportLabel(first.sport)}` : 'Selecciona una actividad'}
        />
      </div>

      {first && second ? (
        <div className="bg-slate-800/50 border border-slate-700/40 rounded-xl overflow-hidden">
          <div className="grid grid-cols-1 sm:grid-cols-2 gap-px bg-slate-700/40">
            {[first, second].map(activity => (
              <Link
                key={activity.id}
                to={`/activity/${activity.id}`}
                className="bg-slate-900/70 p-4 hover:bg-slate-800 transition-colors"
              >
                <div className="text-xs text-slate-500 mb-1">{sportIcon(activity.sport)} {formatDate(activity.startTime)}</div>
                <div className="text-sm font-semibold text-slate-100 truncate">{activity.title}</div>
                <div className="text-xs text-primary mt-2">Ver actividad →</div>
              </Link>
            ))}
          </div>

          <div className="overflow-x-auto">
            <table className="w-full min-w-[620px] text-sm">
              <thead>
                <tr className="border-b border-slate-700/50 text-left text-xs text-slate-500 uppercase tracking-wider">
                  <th className="px-4 py-3 font-medium">Métrica</th>
                  <th className="px-4 py-3 font-medium">Referencia</th>
                  <th className="px-4 py-3 font-medium">Comparación</th>
                  <th className="px-4 py-3 font-medium">Variación</th>
                </tr>
              </thead>
              <tbody>
                {metrics.map(metric => {
                  const a = metric.get(first)
                  const b = metric.get(second)
                  const variation = a != null && b != null && a !== 0
                    ? `${b > a ? '+' : ''}${((b - a) / Math.abs(a) * 100).toFixed(1)}%`
                    : '–'
                  return (
                    <tr key={metric.label} className="border-b border-slate-700/30 last:border-0">
                      <th scope="row" className="px-4 py-3 text-left font-medium text-slate-400">{metric.label}</th>
                      <td className="px-4 py-3 text-slate-200 tabular-nums">{a == null ? '–' : metric.format(a)}</td>
                      <td className="px-4 py-3 text-slate-200 tabular-nums">{b == null ? '–' : metric.format(b)}</td>
                      <td className="px-4 py-3 text-slate-400 tabular-nums">{variation}</td>
                    </tr>
                  )
                })}
              </tbody>
            </table>
          </div>
          <p className="px-4 py-3 text-xs text-slate-600 border-t border-slate-700/40">
            La variación es porcentual respecto a la actividad de referencia; un valor positivo no implica necesariamente una mejora.
          </p>
        </div>
      ) : (
        <div className="rounded-xl border border-slate-700/40 bg-slate-800/30 p-6 text-sm text-slate-500">
          Selecciona dos actividades de {first ? sportLabel(first.sport) : 'un mismo deporte'} para ver la comparación.
        </div>
      )}
    </div>
  )
}

function ActivityPicker({
  label,
  activities,
  value,
  onChange,
  disabled = false,
  emptyLabel = 'No hay actividades disponibles',
}: {
  label: string
  activities: ActivitySummary[]
  value: number | undefined
  onChange: (value: string) => void
  disabled?: boolean
  emptyLabel?: string
}) {
  return (
    <label className="block">
      <span className="block text-xs text-slate-500 mb-2">{label}</span>
      <select
        value={value ?? ''}
        onChange={event => onChange(event.target.value)}
        disabled={disabled || activities.length === 0}
        className="w-full bg-slate-800 border border-slate-700 rounded-lg px-3 py-2.5 text-sm text-slate-200 disabled:opacity-50"
      >
        {activities.length === 0
          ? <option value="">{emptyLabel}</option>
          : activities.map(activity => (
            <option key={activity.id} value={activity.id}>{activityOption(activity)}</option>
          ))}
      </select>
    </label>
  )
}
