#!/usr/bin/env node
/**
 * NovaForge HA 中转 · 轻量 Relay Agent CLI
 *
 * 适用场景：
 *   - Ubuntu 服务器 / VM / WSL2 里 HA 地址不可直接对外
 *   - 不想装 Electron 完整版，只想跑一个纯 Node.js 的 Relay Agent
 *   - 配置进 systemd / pm2 daemon 化
 *
 * 用法：
 *   node scripts/agent.js \
 *     --relay-url https://relay.novaforge.app:8801 \
 *     --ha-url http://127.0.0.1:8123 \
 *     --ha-token 'eyJ...' \
 *     --node-id 52cec69d4d4e45378f57b77132131c9d
 *
 *   # 或者用环境变量：
 *   RELAY_URL=... HA_URL=... HA_TOKEN=... NODE_ID=... node scripts/agent.js
 *
 *   # 或 .env 文件（同一目录下）
 *   cp scripts/agent.env.example .env && 编辑后 node scripts/agent.js
 *
 * 守护进程：
 *   pm2 start scripts/agent.js --name novaforge-agent
 *   systemctl enable novaforge-agent.service
 */
'use strict';

const fs = require('node:fs');
const path = require('node:path');
const os = require('node:os');

// —— 解析参数 ——
function parseArgs(argv) {
  const args = { relayUrl: '', haUrl: '', haToken: '', nodeId: '', sharedKey: '', name: '' };
  for (let i = 0; i < argv.length; i++) {
    const a = argv[i];
    if (!a.startsWith('--')) continue;
    const key = a.slice(2).replace(/-([a-z])/g, (_, c) => c.toUpperCase());
    const val = argv[i + 1];
    if (val && !val.startsWith('--')) { args[key] = val; i++; }
    else args[key] = '1';
  }
  return args;
}

// —— 尝试加载 .env ——
function tryDotenv() {
  const candidates = [
    path.join(process.cwd(), '.env'),
    path.join(__dirname, '.env'),
  ];
  for (const p of candidates) {
    try {
      if (!fs.existsSync(p)) continue;
      const content = fs.readFileSync(p, 'utf8');
      for (const line of content.split('\n')) {
        const trimmed = line.trim();
        if (!trimmed || trimmed.startsWith('#') || !trimmed.includes('=')) continue;
        const eq = trimmed.indexOf('=');
        const k = trimmed.slice(0, eq).trim();
        let v = trimmed.slice(eq + 1).trim();
        if ((v.startsWith('"') && v.endsWith('"')) || (v.startsWith("'") && v.endsWith("'"))) {
          v = v.slice(1, -1);
        }
        if (!process.env[k]) process.env[k] = v;
      }
    } catch { /* ignore */ }
  }
}

// —— 从 JWT 解 iss（nodeId）——
function decodeJwtIss(token) {
  try {
    const parts = String(token || '').trim().split('.');
    if (parts.length !== 3) return '';
    const pad = (s) => { let r = s.replace(/-/g, '+').replace(/_/g, '/'); while (r.length % 4) r += '='; return r; };
    const payload = JSON.parse(Buffer.from(pad(parts[1]), 'base64').toString('utf8'));
    return (payload && payload.iss) ? String(payload.iss) : '';
  } catch { return ''; }
}

// —— 主程序 ——
async function main() {
  tryDotenv();
  const cli = parseArgs(process.argv.slice(2));

  const config = {
    relayUrl: (cli.relayUrl || process.env.RELAY_URL || '').replace(/\/+$/, ''),
    haUrl: (cli.haUrl || process.env.HA_URL || '').replace(/\/+$/, ''),
    haToken: cli.haToken || process.env.HA_TOKEN || '',
    nodeId: cli.nodeId || process.env.NODE_ID || '',
    sharedKey: cli.sharedKey || process.env.RELAY_SHARED_KEY || '',
    name: cli.name || process.env.EDGE_NAME || ('NovaForge-Agent-' + (os.hostname() || 'local')),
    version: '1.0.0',
    // 可选：WS 代理端口（让 Relay 能把 HA /api/websocket 转发过来）
    // 0 = 不开启；>0 时监听该端口处理 upgrade 事件
    wsProxyPort: Number(cli.wsProxyPort || process.env.WS_PROXY_PORT || 18701) || 18701
  };

  // 解析 nodeId：优先参数 > 环境变量 > 从 haToken（JWT）里解
  if (!config.nodeId && config.haToken) {
    const iss = decodeJwtIss(config.haToken);
    if (iss) config.nodeId = iss;
  }

  console.log('╔══════════════════════════════════════════════════════════╗');
  console.log('║  NovaForge HA 中转 · 轻量 Relay Agent CLI               ║');
  console.log('╠══════════════════════════════════════════════════════════╣');
  console.log('║  Relay   :  ' + config.relayUrl);
  console.log('║  HA      :  ' + config.haUrl);
  console.log('║  NodeId  :  ' + config.nodeId);
  console.log('║  Name    :  ' + config.name);
  console.log('║  Version :  ' + config.version);
  console.log('╚══════════════════════════════════════════════════════════╝');

  if (!config.relayUrl) { die('缺少 relayUrl：--relay-url 或 RELAY_URL 环境变量'); }
  if (!config.haUrl) { die('缺少 haUrl：--ha-url 或 HA_URL 环境变量'); }
  if (!config.nodeId) { die('缺少 nodeId：--node-id、NODE_ID 环境变量，或提供 --ha-token（JWT）自动解析'); }

  const edge = { connected: false, lastSeenAt: 0, edgeToken: '', reconnectAttempts: 0 };
  let controller = null;

  // —— 处理 Relay 下发的 request 事件 ——
  async function handleRelayRequest(req) {
    const requestId = String(req.requestId || '');
    if (!requestId) return;

    console.log('[Relay] → 下发请求:', req.method || 'GET', req.path);

    const haHeaders = { ...(req.headers || {}) };
    if (config.haToken && !haHeaders['Authorization'] && !haHeaders['authorization']) {
      haHeaders['Authorization'] = 'Bearer ' + config.haToken;
    }

    const fullUrl = config.haUrl + (req.path.startsWith('/') ? req.path : '/' + req.path);
    const timeoutMs = Number(req.timeoutMs) || 60000;

    let status = 0;
    let bodyText = '';
    let respHeaders = {};
    let error = '';

    try {
      const ac = new AbortController();
      const timer = setTimeout(() => ac.abort(), timeoutMs);
      const resp = await fetch(fullUrl, {
        method: String(req.method || 'GET').toUpperCase(),
        headers: haHeaders,
        body: ['GET', 'HEAD'].includes(String(req.method || 'GET').toUpperCase()) ? undefined : req.body,
        signal: ac.signal
      });
      clearTimeout(timer);
      status = resp.status;
      bodyText = await resp.text();
      for (const [k, v] of resp.headers.entries()) {
        if (['content-type', 'content-length'].includes(k.toLowerCase())) respHeaders[k] = v;
      }
    } catch (err) {
      error = String(err && err.message || err);
    }

    // 回传
    const relayResUrl = config.relayUrl + '/relay/response';
    const postHeaders = { 'Content-Type': 'application/json' };
    if (edge.edgeToken) postHeaders['Authorization'] = 'Bearer ' + edge.edgeToken;

    const payload = error
      ? { requestId, error }
      : { requestId, status, headers: respHeaders, body: bodyText };

    try {
      await fetch(relayResUrl, {
        method: 'POST',
        headers: postHeaders,
        body: JSON.stringify(payload),
        signal: AbortSignal.timeout(10_000)
      });
      console.log('[Relay] ← 回传 OK  status=' + (status || 'err'));
    } catch (err) {
      console.warn('[Relay] ← 回传失败:', err && err.message);
    }
  }

  // —— WS 代理 server（可选：让 Relay 转发 HA WebSocket 请求）——
  let wsProxy = null;
  function startWsProxy() {
    if (!config.wsProxyPort) return;
    try {
      const http = require('node:http');
      wsProxy = http.createServer();
      wsProxy.on('upgrade', (req, socket, head) => {
        const targetPath = req.url || '/api/websocket';
        const targetUrl = 'ws://127.0.0.1:8123' + targetPath;
        console.log('[WS] 收到 upgrade, 代理到:', targetUrl);

        try {
          const ws = new WebSocket(targetUrl, {
            headers: Object.fromEntries(
              Object.entries(req.headers).filter(([k]) =>
                !['host', 'connection', 'upgrade', 'sec-websocket-key', 'sec-websocket-version', 'sec-websocket-extensions'].includes(k.toLowerCase())
              ).map(([k, v]) => [k, Array.isArray(v) ? v.join(',') : String(v)])
            )
          });

          ws.addEventListener('open', () => {
            // 构造 Upgrade response 给客户端
            const acceptKey = require('node:crypto').createHash('sha1')
              .update((req.headers['sec-websocket-key'] || '') + '258EAFA5-E914-47DA-95CA-C5AB0DC85B11')
              .digest('base64');
            socket.write(
              'HTTP/1.1 101 Switching Protocols\r\n' +
              'Upgrade: websocket\r\n' +
              'Connection: Upgrade\r\n' +
              'Sec-WebSocket-Accept: ' + acceptKey + '\r\n\r\n'
            );
            console.log('[WS] 101 OK, pipe 开始');
          });

          ws.addEventListener('message', (ev) => {
            try { socket.write(Buffer.isBuffer(ev.data) ? ev.data : Buffer.from(String(ev.data))); } catch {}
          });
          ws.addEventListener('close', () => { try { socket.end(); } catch {} });
          ws.addEventListener('error', (err) => { console.warn('[WS] target err:', err.message); try { socket.end(); } catch {} });

          socket.on('data', (buf) => { try { ws.send(buf); } catch {} });
          socket.on('close', () => { try { ws.close(); } catch {} });
          socket.on('error', () => { try { ws.close(); } catch {} });
        } catch (err) {
          console.warn('[WS] 代理失败:', err.message);
          try { socket.end('HTTP/1.1 502 Bad Gateway\r\n\r\n'); } catch {}
        }
      });
      wsProxy.listen(config.wsProxyPort, '127.0.0.1', () => {
        console.log('[WS] ✓ WebSocket 代理监听在 127.0.0.1:' + config.wsProxyPort);
      });
    } catch (err) {
      console.warn('[WS] 启动失败:', err.message);
      wsProxy = null;
    }
  }

  // —— SSE 连接 ——
  async function connect() {
    const nodeParam = `nodeId=${encodeURIComponent(config.nodeId)}`;
    const wsParam = config.wsProxyPort ? `&wsPort=${config.wsProxyPort}` : '';
    const url = `${config.relayUrl}/relay/connect?${nodeParam}&name=${encodeURIComponent(config.name)}&version=${encodeURIComponent(config.version)}${wsParam}`;

    const headers = {};
    if (config.sharedKey) headers['Authorization'] = `Bearer ${config.sharedKey}`;

    console.log('[Relay] 连接中...');

    controller = new AbortController();
    let response;
    try {
      response = await fetch(url, { method: 'GET', headers, signal: controller.signal });
    } catch (err) {
      if (err.name === 'AbortError') return;
      throw err;
    }

    if (!response.ok || !response.body) {
      const text = await response.text().catch(() => '');
      throw new Error(`Relay 返回 ${response.status}: ${text}`);
    }

    edge.connected = true;
    edge.lastSeenAt = Date.now();
    edge.reconnectAttempts = 0;
    console.log('[Relay] ✓ 已连接');

    const reader = response.body.getReader();
    const decoder = new TextDecoder('utf-8');
    let buffer = '';

    try {
      while (true) {
        const { value, done } = await reader.read();
        if (done) break;
        buffer += decoder.decode(value, { stream: true });
        let idx;
        while ((idx = buffer.indexOf('\n\n')) !== -1) {
          const chunk = buffer.slice(0, idx);
          buffer = buffer.slice(idx + 2);
          for (const line of chunk.split('\n').filter((l) => l.startsWith('data:'))) {
            const jsonText = line.slice(5).trim();
            if (!jsonText) continue;
            let event; try { event = JSON.parse(jsonText); } catch { continue; }
            edge.lastSeenAt = Date.now();
            const type = String(event.type || '');
            if (type === 'hello') { if (event.edgeToken) { edge.edgeToken = String(event.edgeToken); console.log('[Relay] ← hello, edgeToken 已获取'); } continue; }
            if (type === 'ping') {
              // 回 pong，让 Relay 更新 lastSeenAt
              fetch(config.relayUrl + '/relay/pong', {
                method: 'POST',
                headers: { 'Content-Type': 'application/json' },
                body: JSON.stringify({ nodeId: config.nodeId, at: Date.now() })
              }).catch(() => {});
              continue;
            }
            if (type === 'request') { void handleRelayRequest(event); continue; }
            console.warn('[Relay] 未知事件:', type);
          }
        }
      }
    } catch (err) {
      if (err.name === 'AbortError') return;
      throw err;
    } finally {
      edge.connected = false;
      console.log('[Relay] ✗ 连接关闭');
      scheduleReconnect();
    }
  }

  function scheduleReconnect() {
    const delay = Math.min(1000 * Math.pow(1.5, edge.reconnectAttempts), 60_000);
    edge.reconnectAttempts++;
    console.log(`[Relay] ${(delay / 1000).toFixed(0)}s 后第 ${edge.reconnectAttempts} 次重连...`);
    setTimeout(() => { void connect(); }, delay);
  }

  // —— 优雅退出 ——
  const shutdown = () => {
    if (controller) { try { controller.abort(); } catch {} }
    console.log('\n[Agent] 再见');
    process.exit(0);
  };
  process.on('SIGINT', shutdown);
  process.on('SIGTERM', shutdown);
  process.on('uncaughtException', (err) => { console.error('[Agent] uncaught:', err); });

  // —— 启动 ——
  startWsProxy();
  void connect();
}

function die(msg) {
  console.error('✗ ' + msg);
  console.error('');
  console.error('用法示例：');
  console.error('  node scripts/agent.js --relay-url https://relay.example.com:8801 \\');
  console.error('                       --ha-url http://127.0.0.1:8123 \\');
  console.error('                       --ha-token "eyJ..." \\');
  console.error('                       --node-id 52cec69d4d4e45378f57b77132131c9d');
  process.exit(1);
}

main().catch((err) => {
  console.error('✗ Agent 启动失败:', err);
  process.exit(1);
});
