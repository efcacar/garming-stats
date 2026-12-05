import { defineConfig } from 'vite'
import vue from '@vitejs/plugin-vue'
import tailwindcss from '@tailwindcss/vite'

export default defineConfig({
  plugins: [
    tailwindcss(),
    vue(),
  ],
  server: {
    port: 9000,
    // Same-origin API in dev, exactly like production (reverse proxy): cookies stay SameSite=Strict.
    proxy: { '/api': { target: process.env.API_URL ?? 'http://localhost:5080', changeOrigin: false } },
  },
  build: { chunkSizeWarningLimit: 1200 },
})
