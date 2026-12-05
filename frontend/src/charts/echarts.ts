import { use } from 'echarts/core'
import { CanvasRenderer } from 'echarts/renderers'
import { BarChart, LineChart, PieChart, RadarChart, ScatterChart } from 'echarts/charts'
import { GridComponent, LegendComponent, MarkAreaComponent, MarkLineComponent, MarkPointComponent, TooltipComponent, DataZoomComponent, AxisPointerComponent, RadarComponent } from 'echarts/components'

// Tree-shaken ECharts: only what the app uses.
use([CanvasRenderer, BarChart, LineChart, PieChart, RadarChart, ScatterChart, GridComponent, LegendComponent, MarkAreaComponent, MarkLineComponent, MarkPointComponent, TooltipComponent, DataZoomComponent, AxisPointerComponent, RadarComponent])

export const AXIS = '#64748b'
export const GRID_LINE = '#1e293b'
export const GRID_LINE_STRONG = '#334155'

export const tooltipStyle = {
  backgroundColor: '#1e293b',
  borderColor: '#334155',
  borderWidth: 1,
  padding: [4, 10],
  textStyle: { color: '#cbd5e1', fontSize: 11 },
}

/** Shared axis styling that matches the previous Recharts look. */
export const axisBase = {
  axisLine: { show: false },
  axisTick: { show: false },
  axisLabel: { color: AXIS, fontSize: 10 },
}

export const valueAxis = (extra: Record<string, unknown> = {}) => ({
  type: 'value' as const,
  ...axisBase,
  splitLine: { lineStyle: { color: GRID_LINE, type: 'dashed' as const } },
  ...extra,
})

export const categoryAxis = (data: (string | number)[], extra: Record<string, unknown> = {}) => ({
  type: 'category' as const,
  data,
  ...axisBase,
  splitLine: { show: false },
  ...extra,
})

export const baseGrid = { top: 8, right: 12, bottom: 4, left: 4, containLabel: true }

/** Resolves a CSS variable (e.g. --color-primary) to a concrete colour ECharts' canvas can use. */
export function cssColor(name = '--color-primary', fallback = '#3b82f6') {
  return getComputedStyle(document.documentElement).getPropertyValue(name).trim() || fallback
}
