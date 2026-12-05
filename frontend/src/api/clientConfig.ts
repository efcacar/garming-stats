import { ref } from 'vue'
import { api } from './http'

/** Runtime settings the deployment provides through the API (so changing them never requires rebuilding the frontend). */
export const cartoKey = ref<string | null>(null)
export const clientConfigLoaded = ref(false)
let pending: Promise<void> | null = null

export function loadClientConfig(): Promise<void> {
  pending ??= api.get<{ cartoKey: string | null }>('/api/auth/client-config')
    .then(c => { cartoKey.value = c.cartoKey })
    .catch(() => { pending = null }) // retried on the next call
    .finally(() => { clientConfigLoaded.value = true })
  return pending
}
