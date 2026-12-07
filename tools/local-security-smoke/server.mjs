import http from 'node:http';
import { readFile } from 'node:fs/promises';
import { fileURLToPath } from 'node:url';
import path from 'node:path';

const root = path.dirname(fileURLToPath(import.meta.url));
const host = '127.0.0.1';
const port = Number(process.env.LOCAL_SECURITY_SMOKE_PORT || 4177);

const server = http.createServer(async (request, response) => {
  if (request.method !== 'GET' || !['/', '/index.html'].includes(new URL(request.url, `http://${host}`).pathname)) {
    response.writeHead(404, { 'Content-Type': 'text/plain; charset=utf-8' });
    response.end('Not found');
    return;
  }

  try {
    const html = await readFile(path.join(root, 'index.html'));
    response.writeHead(200, {
      'Content-Type': 'text/html; charset=utf-8',
      'Cache-Control': 'no-store',
      'Content-Security-Policy': "default-src 'self' 'unsafe-inline'; connect-src http://localhost:* http://127.0.0.1:*; img-src 'self' data:"
    });
    response.end(html);
  } catch {
    response.writeHead(500, { 'Content-Type': 'text/plain; charset=utf-8' });
    response.end('Could not load the local security test dashboard.');
  }
});

server.listen(port, host, () => {
  console.log(`Local security smoke dashboard: http://${host}:${port}`);
  console.log('Bound to loopback only. Stop with Ctrl+C.');
});
