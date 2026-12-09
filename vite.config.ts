import { createWriteStream, mkdirSync } from 'node:fs';
import { join } from 'node:path';
import { defineConfig, type Plugin } from 'vite';

/** Lets the simulator save recorded datasets straight into the project's `data` folder. */
function saveApi(): Plugin {
  return {
    name: 'octodrive-save',
    configureServer(server) {
      server.middlewares.use('/api/save', (req, res) => {
        const name = decodeURIComponent((req.url ?? '').replace(/^\//, ''));
        if (req.method !== 'POST' || !/^[\w-]+\.npz$/.test(name)) {
          res.statusCode = 400;
          res.end('Expected POST /api/save/<name>.npz');
          return;
        }
        mkdirSync('data', { recursive: true });
        const path = join('data', name);
        req.pipe(createWriteStream(path)).on('finish', () => {
          res.setHeader('content-type', 'application/json');
          res.end(JSON.stringify({ path }));
        });
      });
    },
  };
}

export default defineConfig({
  server: { port: 5173, strictPort: true },
  plugins: [saveApi()],
});
