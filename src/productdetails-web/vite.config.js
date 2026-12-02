import { defineConfig } from 'vite'
import react from '@vitejs/plugin-react'
import tailwindcss from '@tailwindcss/vite'

// https://vitejs.dev/config/
export default defineConfig({
  plugins: [react(), tailwindcss()],
  server: {
    // The AppHost assigns the port via PORT; 3000 is the standalone default.
    port: Number(process.env.PORT) || 3000
  }
})
