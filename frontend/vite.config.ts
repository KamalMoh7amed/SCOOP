/// <reference types="vitest/config" />
import { defineConfig } from 'vite'
import react from '@vitejs/plugin-react'

export default defineConfig({
  plugins: [react()],
  build: { rollupOptions: { output: { manualChunks: (id: string) => id.includes('node_modules/react') || id.includes('node_modules/scheduler') ? 'vendor' : undefined } } },
  server: { proxy: { '/api': 'http://localhost:5000' } },
  test: { environment: 'jsdom', setupFiles: './src/setupTests.ts', globals: true },
})
