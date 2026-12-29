import react from '@vitejs/plugin-react';
import { defineConfig } from 'vite';

const server = 'http://127.0.0.1:5080';

// The normal build is the dashboard of the server. The demo build runs the gateway inside the page instead.
export default defineConfig({
  base: './',
  plugins: [react()],
  server: { proxy: { '/admin': server, '/v1': server } },
});
