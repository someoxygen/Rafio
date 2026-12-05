import { fileURLToPath, URL } from 'node:url'

import { defineConfig, loadEnv } from 'vite'
import vue from '@vitejs/plugin-vue'
//import vueDevTools from 'vite-plugin-vue-devtools'

// https://vite.dev/config/
export default defineConfig(({ command, mode }) => {
  const env = loadEnv(mode, process.cwd(), 'VITE_')
  if (command === 'build') {
    const apiUrl = env.VITE_API_URL?.trim()
    if (!apiUrl) {
      throw new Error('VITE_API_URL is required. Set it in Cloudflare Settings > Build > Build variables and secrets, then rebuild.')
    }
    let parsed: URL
    try {
      parsed = new URL(apiUrl)
    } catch {
      throw new Error('VITE_API_URL must be an absolute API URL, for example https://your-api.example.com/api.')
    }
    if (!['http:', 'https:'].includes(parsed.protocol) || parsed.username || parsed.password || parsed.search || parsed.hash || parsed.pathname.replace(/\/$/, '') !== '/api') {
      throw new Error('VITE_API_URL must be an HTTP(S) URL ending in /api, without credentials, query parameters or a fragment.')
    }
  }
  return {
    plugins: [
      vue(),
      //vueDevTools(),
    ],
    resolve: {
      alias: {
        '@': fileURLToPath(new URL('./src', import.meta.url)),
      },
    },
  }
})
