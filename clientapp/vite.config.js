import { defineConfig } from 'vite'
import react from '@vitejs/plugin-react'

// Builds straight into ../wwwroot for ASP.NET; emptyOutDir=false keeps the other files there.
export default defineConfig({
  plugins: [react()],
  base: '/',
  build: {
    sourcemap: false,
    outDir: '../wwwroot',
    emptyOutDir: false,
    assetsDir: 'assets',
    rollupOptions: {
      output: {
        manualChunks(id) {
          if (id.replace(/\\/g, '/').includes('/node_modules/three/')) return 'three'
          if (id.includes('node_modules')) return 'vendor'
          if (id.includes('vinacore-ui') || id.includes('@vinacore/ui-kit')) return 'vinacore-ui'
          return undefined
        }
      }
    }
  },
  server: {
    proxy: { '/api': 'http://localhost:5080' }
  }
})
