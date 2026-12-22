import react from '@vitejs/plugin-react'
import { defineConfig } from 'vite'

// https://vite.dev/config/
export default defineConfig({
  plugins: [react()],
  server: {
    // Same-origin in development too: the SPA calls /api and Vite forwards it, as nginx does in Compose.
    // The refresh cookie is Secure, so sign-in through the dev server needs the API behind HTTPS
    // or the Compose stack (http://localhost:8080). Override with CHAINTRACE_API.
    proxy: { '/api': { target: process.env['CHAINTRACE_API'] ?? 'http://localhost:8080', changeOrigin: false } },
  },
})
