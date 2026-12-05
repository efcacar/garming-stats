import { createApp } from 'vue'
import { createPinia } from 'pinia'
import { Quasar, Notify, Dialog } from 'quasar'
import quasarLang from 'quasar/lang/es'
import 'leaflet/dist/leaflet.css'
import './css/index.css'
import App from './App.vue'
import { router } from './router'

const app = createApp(App)
app.use(createPinia())
app.use(Quasar, { plugins: { Notify, Dialog }, lang: quasarLang, config: { dark: true, notify: { position: 'top-right', timeout: 4000 } } })
app.use(router)
app.mount('#app')
