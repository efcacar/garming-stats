import { ref } from 'vue'
import es from './es'
import en from './en'
import ca from './ca'
import { SERVER_MESSAGES, SERVER_PATTERNS } from './server'

export type Locale = 'es' | 'en' | 'ca'

/** `tag` is the BCP-47 tag used for dates and numbers. Catalan is shown to users as "Valencià". */
export const LOCALES: { code: Locale; label: string; tag: string }[] = [
  { code: 'es', label: 'Castellano', tag: 'es-ES' },
  { code: 'en', label: 'English', tag: 'en-GB' },
  { code: 'ca', label: 'Valencià', tag: 'ca-ES-valencia' },
]

const CATALOGS: Record<Locale, Record<string, string>> = { es, en, ca }
const STORAGE_KEY = 'gs_lang'

function isLocale(v: unknown): v is Locale { return v === 'es' || v === 'en' || v === 'ca' }

function detect(): Locale {
  try {
    const saved = localStorage.getItem(STORAGE_KEY)
    if (isLocale(saved)) return saved
  } catch { /* storage unavailable */ }
  const nav = (navigator.language || 'es').toLowerCase()
  return nav.startsWith('ca') ? 'ca' : nav.startsWith('en') ? 'en' : 'es'
}

export const locale = ref<Locale>(detect())
document.documentElement.lang = locale.value === 'ca' ? 'ca-valencia' : locale.value

export function setLocale(l: Locale) {
  locale.value = l
  document.documentElement.lang = l === 'ca' ? 'ca-valencia' : l
  try { localStorage.setItem(STORAGE_KEY, l) } catch { /* ignore */ }
}

export const asLocale = (v: unknown): Locale => (isLocale(v) ? v : 'es')

/** BCP-47 tag for Intl / toLocale*String. */
export const dateTag = () => LOCALES.find(l => l.code === locale.value)!.tag

/** Translates a key (reactive: reads the current locale). `{name}` placeholders are filled from `params`. */
export function t(key: string, params?: Record<string, string | number>): string {
  let s = CATALOGS[locale.value][key] ?? es[key] ?? key
  if (params) for (const [k, v] of Object.entries(params)) s = s.replaceAll(`{${k}}`, String(v))
  return s
}

/** The API answers in English; known messages are shown in the user's language, anything else as received. */
export function serverMessage(msg: string): string {
  const key = SERVER_MESSAGES[msg]
  if (key) return t(key)
  for (const [rx, k, names] of SERVER_PATTERNS) {
    const m = rx.exec(msg)
    if (m) return t(k, Object.fromEntries(names.map((n, i) => [n, m[i + 1]])))
  }
  return msg
}

export const fmtNumber = (n: number, opts?: Intl.NumberFormatOptions) => n.toLocaleString(dateTag(), opts)
