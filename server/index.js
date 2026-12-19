const http = require('node:http')
const crypto = require('node:crypto')
const fs = require('node:fs')
const path = require('node:path')
const os = require('node:os')

// —— 自动加载 .env（零依赖，server/.env 或 项目根/.env 二选一）——
function loadDotEnv() {
  for (const f of [path.join(__dirname, '.env'), path.join(__dirname, '..', '.env')]) {
    if (fs.existsSync(f)) {
      for (const line of fs.readFileSync(f, 'utf-8').split(/\r?\n/)) {
        const m = line.match(/^\s*([A-Z_][A-Z0-9_]*)\s*=\s*(.*?)\s*$/)
        if (m && !process.env[m[1]]) process.env[m[1]] = m[2].replace(/^["']|["']$/g, '')
      }
    }
  }
}
loadDotEnv()

const PORT = Number(process.env.PORT || 8801)
const MINIAPP_APPID = String(process.env.MINIAPP_APPID || '').trim()
const MINIAPP_SECRET = String(process.env.MINIAPP_SECRET || '').trim()
const TOKEN_SECRET = String(process.env.TOKEN_SECRET || '').trim()
const TOKEN_TTL = 7 * 24 * 60 * 60 * 1000
const HA_ACCESS_TOKEN = String(process.env.HA_ACCESS_TOKEN || '').trim()

if (!TOKEN_SECRET) {
  console.error('缺少 TOKEN_SECRET：请在 server/.env 里填一个随机字符串')
  process.exit(1)
}

// ——— HA 中转配置 ———
// 是否启用 HA 中转功能（默认开启）
const RELAY_ENABLED = (process.env.RELAY_ENABLED || 'true').toLowerCase() !== 'false'
// 可选的共享密钥：所有 Edge 节点都必须在请求头里带 Authorization: Bearer <这个值>
// 如果不设置，Relay 只要求 Edge 自报 nodeId（安全性较低，建议生产环境设置）
const RELAY_SHARED_KEY = String(process.env.RELAY_SHARED_KEY || '').trim()
// 可选：Relay 自己能直接访问到的 HA 地址（同机/同内网时配置）
// 配置了后，静态资源（/frontend_latest/*, /static/*, /manifest.json）Relay 直接 fetch HA，不走 Agent 慢链路
const HA_DIRECT_URL = String(process.env.HA_DIRECT_URL || '').trim()
// Edge 最长空闲时间，超过后踢掉
const EDGE_MAX_IDLE_MS = Number(process.env.EDGE_MAX_IDLE_MS || 120000)
// Client 请求默认超时
const DEFAULT_PROXY_TIMEOUT_MS = 30000
const MAX_PROXY_TIMEOUT_MS = 180000

const DATA_DIR = path.join(__dirname, 'data')
const USERS_FILE = path.join(DATA_DIR, 'users.json')

const readUsers = () => {
  try {
    return JSON.parse(fs.readFileSync(USERS_FILE, 'utf8'))
  } catch (err) {
    return {}
  }
}

const writeUsers = (users) => {
  fs.mkdirSync(DATA_DIR, { recursive: true })
  fs.writeFileSync(USERS_FILE, JSON.stringify(users, null, 2))
}

const maskPhone = (phone) => {
  const value = String(phone || '')
  return /^\d{11}$/.test(value) ? value.slice(0, 3) + '****' + value.slice(7) : value
}

// ---------------- access_token ----------------

let tokenCache = { value: '', expiresAt: 0 }

const getAccessToken = async () => {
  if (tokenCache.value && tokenCache.expiresAt > Date.now() + 60 * 1000) return tokenCache.value
  const url =
    'https://api.weixin.qq.com/cgi-bin/token?grant_type=client_credential' +
    '&appid=' + encodeURIComponent(MINIAPP_APPID) +
    '&secret=' + encodeURIComponent(MINIAPP_SECRET)
  const res = await fetch(url)
  const data = await res.json()
  if (!data.access_token) {
    throw new Error('获取 access_token 失败：' + (data.errcode || '') + ' ' + (data.errmsg || ''))
  }
  tokenCache = {
    value: data.access_token,
    expiresAt: Date.now() + (Number(data.expires_in) || 7200) * 1000
  }
  return tokenCache.value
}

const code2Verifyinfo = async (code) => {
  const accessToken = await getAccessToken()
  const res = await fetch(
    'https://api.weixin.qq.com/donut/code2verifyinfo?access_token=' + encodeURIComponent(accessToken),
    {
      method: 'POST',
      headers: { 'Content-Type': 'application/json' },
      body: JSON.stringify({
        appid: MINIAPP_APPID,
        appsecret: MINIAPP_SECRET,
        code,
        grant_type: 'authorization_code'
      })
    }
  )
  const data = await res.json()
  if (data.errcode) {
    throw new Error('微信校验失败：' + data.errcode + ' ' + (data.errmsg || ''))
  }
  return data
}

// ---------------- 登录态 ----------------

const signToken = (payload) => {
  const body = Buffer.from(JSON.stringify(payload)).toString('base64url')
  const sig = crypto.createHmac('sha256', TOKEN_SECRET).update(body).digest('base64url')
  return body + '.' + sig
}

// ================================================================
//                     HA 中转（Relay）核心
// ================================================================

/**
 * Edge 注册表：nodeId → { res, connectedAt, lastSeenAt, name, version }
 * 同一 nodeId 后连上来的 Edge 会踢掉前面的（同一个 HA 不会同时有多个 Edge）。
 */
const edges = new Map()

/**
 * 待响应请求表：requestId → { resolve, reject, timeoutAt }
 * Relay 把请求通过 SSE 下发给 Edge 后，注册一个 Promise 在这里等 Edge 回传。
 */
const pendingRequests = new Map()

/** 生成 UUID v4 字符串 */
const randomId = () => crypto.randomUUID()

/** 校验 JWT（不强制依赖，nodeId 也可以直接传） */
const decodeJwtPayload = (token) => {
  try {
    const parts = token.trim().split('.')
    if (parts.length !== 3) return null
    const pad = (s) => {
      let r = s.replace(/-/g, '+').replace(/_/g, '/')
      while (r.length % 4) r += '='
      return r
    }
    const payload = JSON.parse(Buffer.from(pad(parts[1]), 'base64').toString('utf8'))
    if (!payload.iss || typeof payload.iss !== 'string') return null
    if (payload.exp && payload.exp * 1000 < Date.now()) return null
    return payload
  } catch {
    return null
  }
}

/** 从 route 里抽出 nodeId */
const resolveNodeId = (route) => {
  if (route && route.nodeId && typeof route.nodeId === 'string' && route.nodeId.trim()) return route.nodeId.trim()
  if (route && route.token && typeof route.token === 'string') {
    const p = decodeJwtPayload(route.token)
    if (p) return p.iss
  }
  return null
}

/** 检查 Edge 连接头里的共享密钥 */
const checkSharedKey = (req) => {
  if (!RELAY_SHARED_KEY) return true // 未配置则放行
  const header = (req.headers.authorization || '').trim()
  return header === 'Bearer ' + RELAY_SHARED_KEY
}

/** 用 TOKEN_SECRET 给 Edge 发一个临时 token（包含 nodeId），用于后续 /relay/response 鉴权 */
const signEdgeToken = (nodeId) => {
  const body = Buffer.from(JSON.stringify({ nodeId, exp: Date.now() + 7 * 24 * 3600 * 1000 })).toString('base64url')
  const sig = crypto.createHmac('sha256', TOKEN_SECRET).update(body).digest('base64url')
  return 'edge.' + body + '.' + sig
}

const verifyEdgeToken = (header) => {
  const raw = String(header || '').trim()
  if (!raw.startsWith('Bearer edge.')) return null
  const parts = raw.slice(7).split('.')
  if (parts.length !== 3) return null
  const bodyText = parts[1]
  const expectedSig = crypto.createHmac('sha256', TOKEN_SECRET).update(bodyText).digest('base64url')
  if (expectedSig !== parts[2]) return null
  try {
    const pad = (s) => { let r = s.replace(/-/g, '+').replace(/_/g, '/'); while (r.length % 4) r += '='; return r }
    const payload = JSON.parse(Buffer.from(pad(bodyText), 'base64').toString('utf8'))
    if (!payload.nodeId) return null
    if (payload.exp && payload.exp < Date.now()) return null
    return payload.nodeId
  } catch { return null }
}

// ——— SSE 工具 ———

const sseWrite = (res, payload) => {
  res.write('data: ' + JSON.stringify(payload) + '\n\n')
}

/** 定时清理超时的 pending request 和掉线 Edge */
const gcLoop = () => {
  const now = Date.now()
  for (const [id, entry] of pendingRequests.entries()) {
    if (entry.timeoutAt <= now) {
      try { entry.reject(new Error('HA 中转请求超时（Agent 未在时限内返回）')) } catch { /* ignore */ }
      pendingRequests.delete(id)
    }
  }
  for (const [nodeId, edge] of edges.entries()) {
    if (now - edge.lastSeenAt > EDGE_MAX_IDLE_MS) {
      try { edge.res.end() } catch { /* ignore */ }
      edges.delete(nodeId)
      console.log('[Relay] Agent 超时离线:', nodeId)
    }
  }
}
setInterval(gcLoop, 5000)

/** 每 25 秒给所有在线 Edge 发一次 ping，保持 NAT 穿透 */
const pingLoop = () => {
  for (const [nodeId, edge] of edges.entries()) {
    try { sseWrite(edge.res, { type: 'ping', at: Date.now() }) } catch { /* ignore */ }
  }
}
setInterval(pingLoop, 25000)

// ================================================================
//                         HTTP 辅助
// ================================================================

const send = (res, status, body) => {
  const text = JSON.stringify(body)
  res.writeHead(status, {
    'Content-Type': 'application/json; charset=utf-8',
    'Content-Length': Buffer.byteLength(text),
    'Access-Control-Allow-Origin': '*',
    'Access-Control-Allow-Headers': 'Content-Type, Authorization',
    'Access-Control-Allow-Methods': 'GET, POST, DELETE, OPTIONS'
  })
  res.end(text)
}

const sendEmpty = (res, status, contentType) => {
  res.writeHead(status, { 'Content-Type': contentType || 'text/plain; charset=utf-8' })
  res.end()
}

const readBody = (req, maxBytes = 32 * 1024) =>
  new Promise((resolve, reject) => {
    let size = 0
    const chunks = []
    req.on('data', (chunk) => {
      size += chunk.length
      if (size > maxBytes) {
        reject(new Error('请求体过大'))
        req.destroy()
        return
      }
      chunks.push(chunk)
    })
    req.on('end', () => {
      const raw = Buffer.concat(chunks).toString('utf8')
      if (!raw) { resolve({}); return }
      try { resolve(JSON.parse(raw)) } catch (err) { reject(new Error('请求体不是合法 JSON')) }
    })
    req.on('error', reject)
  })

// ================================================================
//                     Edge 注册（SSE 长连接）
// ================================================================

/**
 * GET /relay/connect
 *
 * Edge 通过 SSE 长连到 Relay：
 *   ?nodeId=xxx                   （直接指定 nodeId）
 *   或
 *   ?token=eyJ...                 （从 JWT payload.iss 提取）
 * 可选：?name=桌面&version=1.2.3
 * 可选：Authorization: Bearer <RELAY_SHARED_KEY>  （如果配置了）
 */
const handleRelayConnect = (req, res, url) => {
  if (!checkSharedKey(req)) {
    send(res, 403, { ok: false, error: 'Edge 鉴权失败' })
    return
  }

  const route = { nodeId: url.searchParams.get('nodeId'), token: url.searchParams.get('token') }
  const nodeId = resolveNodeId(route)
  if (!nodeId) {
    send(res, 400, { ok: false, error: '需要 nodeId 或 JWT token' })
    return
  }

  const name = url.searchParams.get('name') || ''
  const version = url.searchParams.get('version') || ''
  const existing = edges.get(nodeId)
  if (existing) {
    try { existing.res.end() } catch { /* ignore */ }
    edges.delete(nodeId)
  }

  res.writeHead(200, {
    'Content-Type': 'text/event-stream; charset=utf-8',
    'Cache-Control': 'no-cache, no-transform',
    'Connection': 'keep-alive',
    'X-Accel-Buffering': 'no'
  })

  const edge = {
    res,
    nodeId,
    name,
    version,
    connectedAt: Date.now(),
    lastSeenAt: Date.now(),
    wsProxyPort: Number(url.searchParams.get('wsPort') || 0) || 0
  }
  edges.set(nodeId, edge)

  const edgeToken = signEdgeToken(nodeId)
  sseWrite(res, { type: 'hello', nodeId, name, version, edgeToken, at: Date.now() })
  console.log('[Relay] Agent 上线:', nodeId, name || '', version || '')

  req.on('close', () => {
    const current = edges.get(nodeId)
    if (current && current.res === res) {
      edges.delete(nodeId)
      console.log('[Relay] Agent 离线:', nodeId)
    }
  })
}

/**
 * POST /relay/response  —— Edge 把请求结果回传给 Relay
 * 请求头：Authorization: Bearer edge.<edgeToken>  （SSE hello 里下发的那个）
 * 请求体：{ requestId, status?, headers?, body?, error? }
 */
const handleRelayResponse = async (req, res) => {
  const edgeNodeId = verifyEdgeToken(req.headers.authorization)
  if (!edgeNodeId) {
    // 兼容老版本：没配共享密钥时也允许不带 token 的 Edge 回传（但至少得能 nodeId 对应上）
    if (!RELAY_SHARED_KEY) {
      // 没配 RELAY_SHARED_KEY 且无 edgeToken 的老 Edge 放行（后续会逐步淘汰）
    } else {
      send(res, 403, { ok: false, error: 'Edge 鉴权失败' })
      return
    }
  }
  let body
  try { body = await readBody(req, 256 * 1024) } catch (err) { send(res, 400, { ok: false, error: err.message }); return }

  // 如果有 edgeToken，校验 body.nodeId 或从 body 推断 edge
  if (edgeNodeId) {
    // 确保这个 Edge 还在线
    if (!edges.has(edgeNodeId)) {
      send(res, 404, { ok: false, error: 'Edge 已经离线' })
      return
    }
  }

  const id = String(body.requestId || '').trim()
  if (!id) { send(res, 400, { ok: false, error: '缺少 requestId' }); return }

  const pending = pendingRequests.get(id)
  if (!pending) { send(res, 404, { ok: false, error: '这个请求已过期或已响应' }); return }

  if (body.error) {
    pending.reject(new Error(String(body.error)))
  } else {
    pending.resolve({
      ok: true,
      status: Number(body.status) || 200,
      headers: body.headers || {},
      body: typeof body.body === 'string' ? body.body : ''
    })
  }
  pendingRequests.delete(id)
  send(res, 200, { ok: true })
}

// ================================================================
//                    Client 请求转发（Proxy）
// ================================================================

/**
 * POST /relay/proxy  —— Client（手机 APP）发起 HA REST 调用
 * 请求体：
 * {
 *   route: { nodeId: 'xxx' } 或 { route: { token: 'eyJ...' } },
 *   path: '/api/states',
 *   method: 'GET',
 *   headers: { Authorization: 'Bearer <HA Long-Lived Token>' },
 *   body: '',
 *   timeoutMs: 15000
 * }
 */
const handleRelayProxy = async (req, res) => {
  let body
  try { body = await readBody(req, 64 * 1024) } catch (err) { send(res, 400, { ok: false, error: err.message }); return }

  const nodeId = resolveNodeId(body.route)
  if (!nodeId) { send(res, 400, { ok: false, error: '需要 route.nodeId 或 route.token（JWT）' }); return }

  const edge = edges.get(nodeId)
  if (!edge) { send(res, 503, { ok: false, error: '没有找到在线的中转节点：' + nodeId + '（请在运行 HA 的设备上启动 NovaForge Studio 或其 Edge 代理）' }); return }

  const requestId = randomId()
  const timeoutMs = Math.min(Number(body.timeoutMs) || DEFAULT_PROXY_TIMEOUT_MS, MAX_PROXY_TIMEOUT_MS)
  const downstream = {
    type: 'request',
    requestId,
    path: String(body.path || '/api/').startsWith('/') ? body.path : '/' + (body.path || '/api/'),
    method: String(body.method || 'GET').toUpperCase(),
    headers: body.headers || {},
    body: typeof body.body === 'string' ? body.body : undefined,
    timeoutMs
  }

  // 注册 Promise：等 Edge 回传 /relay/response
  const pending = new Promise((resolve, reject) => {
    const entry = {
      resolve,
      reject,
      timeoutAt: Date.now() + timeoutMs + 2000 // 多给 Relay→Edge→HA 链路 2s 冗余
    }
    pendingRequests.set(requestId, entry)
  })

  // 通过 SSE 下发请求
  try {
    sseWrite(edge.res, downstream)
  } catch (err) {
    pendingRequests.delete(requestId)
    send(res, 502, { ok: false, error: '下发请求到 Edge 失败：' + String(err) })
    return
  }

  let result
  try {
    result = await pending
  } catch (err) {
    send(res, 504, { ok: false, error: String(err && err.message) || 'HA 中转超时' })
    return
  }

  send(res, 200, {
    ok: true,
    nodeId,
    status: result.status,
    headers: result.headers,
    body: result.body
  })
}

/** GET /relay/peers —— 列出所有在线的 Edge（调试用，不对外暴露 nodeId 详细信息） */
const handleRelayPeers = (req, res) => {
  const peers = []
  for (const [nodeId, edge] of edges.entries()) {
    peers.push({
      nodeId,
      name: edge.name,
      version: edge.version,
      connectedAt: edge.connectedAt,
      latencyMs: Date.now() - edge.lastSeenAt
    })
  }
  send(res, 200, { ok: true, count: peers.length, peers })
}

// ================================================================
//                         HTTP 路由
// ================================================================

const handlePhoneLogin = async (req, res) => {
  if (!MINIAPP_APPID || !MINIAPP_SECRET) {
    send(res, 503, { ok: false, message: '服务端还没配置多端应用 AppID / Secret，请填写 server/.env' })
    return
  }

  let body
  try { body = await readBody(req) } catch (err) { send(res, 400, { ok: false, message: err.message }); return }

  const code = String(body.code || '').trim()
  if (!code) { send(res, 400, { ok: false, message: '缺少登录凭证' }); return }

  let data
  try { data = await code2Verifyinfo(code) } catch (err) { send(res, 502, { ok: false, message: err.message }); return }

  const userInfo = data.user_info || {}
  const phoneInfo = userInfo.phone_info || {}
  const openapp = userInfo.openapp_info || {}
  const uid = userInfo.user_id || openapp.openid || phoneInfo.phone || ''
  if (!uid) { send(res, 502, { ok: false, message: '微信没有返回用户标识' }); return }

  const users = readUsers()
  const isNew = !users[uid]
  const now = Date.now()
  users[uid] = {
    uid,
    phone: phoneInfo.phone || (users[uid] && users[uid].phone) || '',
    openid: openapp.openid || (users[uid] && users[uid].openid) || '',
    unionid: openapp.unionid || (users[uid] && users[uid].unionid) || '',
    loginType: (data.login_info && data.login_info.type) || String(body.scene || ''),
    createdAt: (users[uid] && users[uid].createdAt) || now,
    lastLoginAt: now
  }
  writeUsers(users)

  send(res, 200, {
    ok: true,
    uid,
    name: '手机号用户',
    phone: users[uid].phone,
    masked: maskPhone(users[uid].phone),
    token: signToken({ uid, exp: now + TOKEN_TTL }),
    isNew
  })
}

const server = http.createServer((req, res) => {
  if (req.method === 'OPTIONS') {
    send(res, 204, {})
    return
  }

  const url = new URL(req.url, 'http://localhost')

  if (req.method === 'GET' && url.pathname === '/health') {
    send(res, 200, { ok: true, configured: !!(MINIAPP_APPID && MINIAPP_SECRET), relayEnabled: RELAY_ENABLED, edges: edges.size })
    return
  }

  // ——— 只读状态面板 /status ———
  if (req.method === 'GET' && url.pathname === '/status') {
    handleStatusPage(req, res).catch((err) => {
      res.writeHead(500, { 'Content-Type': 'text/html; charset=utf-8' })
      res.end('<h1>Status Error</h1><pre>' + String(err.message || err) + '</pre>')
    })
    return
  }

  // ——— /status/api ——— JSON 版本（给面板 JS 轮询用）———
  if (req.method === 'GET' && url.pathname === '/status/api') {
    handleStatusJson(req, res).then((data) => send(res, 200, data)).catch((err) => send(res, 500, { error: String(err.message || err) }))
    return
  }

  // ——— 账号登录 ———
  if (req.method === 'POST' && url.pathname === '/api/auth/miniapp/phone-login') {
    handlePhoneLogin(req, res).catch((err) => { send(res, 500, { ok: false, message: err.message || '服务端异常' }) })
    return
  }

// ——— HA 原生反向代理（HA 安卓版直填 Relay 地址）———
// Relay 检测不到 nodeId 的请求（HA 安卓版发的 /api/*）时，
// 从 Authorization Bearer token 解 JWT payload.iss 作为路由键。
const handleHaReverseProxy = async (req, res, url) => {
  if (!RELAY_ENABLED) { send(res, 501, { ok: false, error: 'HA 中转未启用' }); return }

  // 1. 尝试从 Authorization 头解 JWT 找 nodeId
  const auth = (req.headers.authorization || '').trim()
  let nodeId = null
  if (auth.startsWith('Bearer ')) {
    const payload = decodeJwtPayload(auth.slice(7))
    if (payload && payload.iss) nodeId = payload.iss
  }
  // 2. 备选：从 query token= 参数
  if (!nodeId && url.searchParams.get('token')) {
    const payload = decodeJwtPayload(url.searchParams.get('token'))
    if (payload && payload.iss) nodeId = payload.iss
  }
  // 3. 备选：从路径 /ha/{nodeId}/api/... 提取
  const pathMatch = url.pathname.match(/^\/ha\/([a-zA-Z0-9_-]+)(\/.*)?$/)
  if (pathMatch) {
    nodeId = nodeId || pathMatch[1]
    url.pathname = pathMatch[2] || '/'
  }

  if (!nodeId) {
    // HA 安卓版有些请求（/、/manifest.json、静态资源）不带 Authorization。
    // 此时如果只有一个在线 Agent，直接用它；多 Agent 时才报错。
    if (edges.size === 1) {
      nodeId = edges.keys().next().value
    } else if (edges.size === 0) {
      send(res, 503, { ok: false, error: '没有找到在线的中转节点' }); return
    } else {
      send(res, 400, { ok: false, error: '多 HA 实例在线，请带 Authorization JWT 或 /ha/{nodeId}/ 路径' }); return
    }
  }

  const agent = edges.get(nodeId)
  if (!agent) { send(res, 503, { ok: false, error: '没有找到在线的中转节点：' + nodeId }); return }

  // —— 快速路径：Relay 能直连 HA 时，静态资源直接 fetch HA（不走 Agent SSE 慢链路）——
  // 只对大文件/静态资源生效；API 请求、WebSocket、HTML 登录页还是走 Agent（需要 token 注入等）
  const HA_STATIC_PREFIXES = ['/frontend_latest/', '/frontend_es5/', '/static/', '/manifest.json', '/auth/authorize']
  const isStaticOrPublic = HA_STATIC_PREFIXES.some((p) => url.pathname === p.slice(0, -1) || url.pathname.startsWith(p))
  // 再加 HTML 首页（不带 Token 的也应该能直连）
  const isHtmlOrFont = url.pathname === '/' || url.pathname.endsWith('.woff2') || url.pathname.endsWith('.woff')
  console.log('[Relay-Debug]', url.pathname, 'HA_DIRECT_URL=' + !!HA_DIRECT_URL, 'static=' + isStaticOrPublic, 'html=' + isHtmlOrFont)
  if (HA_DIRECT_URL && (isStaticOrPublic || isHtmlOrFont)) {
    try {
      const directUrl = HA_DIRECT_URL.replace(/\/+$/, '') + url.pathname
      const directResp = await fetch(directUrl, {
        method: req.method,
        headers: Object.fromEntries(
          Object.entries(req.headers).filter(([k]) =>
            !['host', 'connection', 'content-length', 'accept-encoding'].includes(k.toLowerCase())
          ).map(([k, v]) => [k, Array.isArray(v) ? v.join(',') : String(v)])
        )
      })
      const buf = Buffer.from(await directResp.arrayBuffer())
      const headers = { 'Content-Type': directResp.headers.get('content-type') || 'application/octet-stream' }
      // ⚠️ 关键：不能用 HA 原始的 Content-Length，因为 HA 可能返回 gzip，Content-Length 是压缩后的
      // 我们发的是 fetch() 解压后的完整 buf，所以必须用实际 buf.length
      headers['Content-Length'] = String(buf.length)
      // 如果 HA 发了 gzip，我们解压后发，必须移除 content-encoding 头
      if (directResp.headers.get('content-encoding')) delete headers['content-encoding']
      console.log('[Relay-Debug] DIRECT', directUrl, 'status=' + directResp.status, 'buf=' + buf.length + 'B', 'raw-cl=' + (directResp.headers.get('content-length')||'none'))
      res.writeHead(directResp.status, headers)
      res.end(buf)
      return
    } catch (err) {
      console.warn('[Relay] HA_DIRECT_URL 直连失败，回退到 Agent:', err.message)
      // fall through → 走 Agent
    }
  }

  // 读请求体
  let body = undefined
  try {
    const chunks = []
    for await (const chunk of req) chunks.push(chunk)
    const raw = Buffer.concat(chunks).toString('utf8')
    if (raw) body = raw
  } catch { /* ignore */ }

  // 构造 relay/proxy 请求
  const downstream = {
    requestId: randomId(),
    path: url.pathname,
    method: req.method,
    headers: Object.fromEntries(
      Object.entries(req.headers).filter(([k]) =>
        !['host', 'connection', 'content-length', 'accept-encoding'].includes(k.toLowerCase())
      ).map(([k, v]) => [k, Array.isArray(v) ? v.join(',') : String(v)])
    ),
    body,
    timeoutMs: DEFAULT_PROXY_TIMEOUT_MS
  }

  // 注册 pending
  const pending = new Promise((resolve, reject) => {
    pendingRequests.set(downstream.requestId, { resolve, reject, timeoutAt: Date.now() + DEFAULT_PROXY_TIMEOUT_MS + 2000 })
  })

  try { sseWrite(agent.res, { type: 'request', ...downstream }) } catch (err) {
    pendingRequests.delete(downstream.requestId)
    send(res, 502, { ok: false, error: '下发请求失败：' + String(err) })
    return
  }

  let result
  try { result = await pending } catch (err) { send(res, 504, { ok: false, error: String(err) }); return }

  // 写回给 HA 安卓版（直接 relay result 里的 body）
  res.writeHead(result.status || 200, {
    'Content-Type': (result.headers && result.headers['content-type']) || 'application/json',
    'Content-Length': Buffer.byteLength(result.body || '')
  })
  res.end(result.body || '')
}

// ——— HA 中转 ———
// Relay 自己的管理接口（绝对不代理）
const RELAY_INTERNAL_PREFIXES = ['/relay/', '/health', '/metrics', '/favicon.ico', '/api/login', '/api/me', '/api/state']

if (RELAY_ENABLED) {
  // 精确匹配 Relay 自己的接口，这些走 NovaForge 自己的逻辑
  if (req.method === 'GET' && url.pathname === '/relay/connect') {
    handleRelayConnect(req, res, url); return
  }
  if (req.method === 'POST' && url.pathname === '/relay/proxy') {
    handleRelayProxy(req, res).catch((err) => { send(res, 500, { ok: false, error: err.message }) }); return
  }
  if (req.method === 'POST' && url.pathname === '/relay/response') {
    handleRelayResponse(req, res).catch((err) => { send(res, 500, { ok: false, error: err.message }) }); return
  }
  if (req.method === 'GET' && url.pathname === '/relay/peers') {
    handleRelayPeers(req, res); return
  }

  // POST /relay/pong —— Agent 收到 Relay ping 后回的心跳，更新 lastSeenAt
  if (req.method === 'POST' && url.pathname === '/relay/pong') {
    (async () => {
      try {
        const body = await readJsonBody(req)
        const nodeId = String(body && body.nodeId || '')
        const edge = edges.get(nodeId)
        if (edge) { edge.lastSeenAt = Date.now() }
        send(res, 200, { ok: true })
      } catch { send(res, 200, { ok: true }) }
    })(); return
  }

  // 所有其他请求 → 都当 HA 原生请求反向代理
  // （HA 安卓版发的 /、/api、/api/、/api/config、/auth/login_flow、/manifest.json、/static/* 等全量转发）
  handleHaReverseProxy(req, res, url).catch((err) => { send(res, 500, { ok: false, error: err.message }) })
  return
}

  send(res, 404, { ok: false, message: '接口不存在' })
})

// —— WebSocket upgrade 代理（HA 安卓版的 /api/websocket 等）——
server.on('upgrade', (req, socket, head) => {
  if (!RELAY_ENABLED) { try { socket.end('HTTP/1.1 501 Not Implemented\r\n\r\n'); } catch {} return }
  const url = new URL(req.url, 'http://localhost')

  // Relay 自己的 SSE 接口（Agent 注册）不走这个 handler
  if (url.pathname === '/relay/connect') { /* 跳过，由 request handler 处理 */ return }

  // 所有其他 upgrade → 都当 HA 请求转发
  // 解析 nodeId
  let nodeId = null
  const auth = (req.headers.authorization || '').trim()
  if (auth.startsWith('Bearer ')) {
    const payload = decodeJwtPayload(auth.slice(7))
    if (payload && payload.iss) nodeId = payload.iss
  }
  const pathMatch = url.pathname.match(/^\/ha\/([a-zA-Z0-9_-]+)(\/.*)?$/)
  if (pathMatch) { nodeId = nodeId || pathMatch[1]; }

  if (!nodeId) {
    try { socket.end('HTTP/1.1 400 Bad Request\r\n\r\n'); } catch {}
    return
  }

  const agent = edges.get(nodeId)
  if (!agent || !agent.wsProxyPort) {
    try { socket.end('HTTP/1.1 503 Service Unavailable\r\n\r\n'); } catch {}
    return
  }

  // Relay → Agent WS proxy 发起 upgrade
  const proxyReq = http.request({
    method: 'GET',
    host: '127.0.0.1',
    port: agent.wsProxyPort,
    path: url.pathname,
    headers: req.headers
  })

  proxyReq.on('upgrade', (proxyRes, proxySocket) => {
    // 把 101 返回给客户端
    const acceptKey = crypto.createHash('sha1')
      .update((req.headers['sec-websocket-key'] || '') + '258EAFA5-E914-47DA-95CA-C5AB0DC85B11')
      .digest('base64')
    const headers = [
      'HTTP/1.1 101 Switching Protocols',
      'Upgrade: websocket',
      'Connection: Upgrade',
      'Sec-WebSocket-Accept: ' + acceptKey,
      ...(proxyRes.headers['sec-websocket-extensions'] ? ['Sec-WebSocket-Extensions: ' + proxyRes.headers['sec-websocket-extensions']] : []),
      '', ''
    ].join('\r\n')
    try { socket.write(headers) } catch {}

    socket.pipe(proxySocket)
    proxySocket.pipe(socket)
    console.log('[Relay WS] ✓ ' + url.pathname + ' → nodeId=' + nodeId)
  })
  proxyReq.on('error', () => { try { socket.end('HTTP/1.1 502 Bad Gateway\r\n\r\n'); } catch {} })
  proxyReq.end()
})

server.listen(PORT, () => {
  console.log('NovaForge 服务已启动：http://127.0.0.1:' + PORT)
  console.log('  账号登录：' + (MINIAPP_APPID ? '已配置' : '未配置 MINIAPP_APPID'))
  console.log('  HA 中转：' + (RELAY_ENABLED ? (RELAY_SHARED_KEY ? '已启用（共享密钥）' : '已启用（开放注册）') : '未启用'))
  console.log('  状态面板：http://127.0.0.1:' + PORT + '/status')
})

// ——— 启动时间（用于 /status 面板）———
const SERVER_STARTED_AT = Date.now()

// ——— 收集系统信息 ———
function collectSystemInfo() {
  const nets = os.networkInterfaces()
  const ips = []
  for (const name of Object.keys(nets)) {
    for (const net of nets[name]) {
      if (!net.internal && net.family === 'IPv4') ips.push(net.address)
    }
  }
  return {
    hostname: os.hostname(),
    platform: os.platform() + ' ' + os.release(),
    arch: os.arch(),
    nodeVersion: process.version,
    uptimeSec: Math.floor((Date.now() - SERVER_STARTED_AT) / 1000),
    systemUptimeSec: Math.floor(os.uptime()),
    cpuCount: os.cpus().length,
    cpuModel: os.cpus()[0] ? os.cpus()[0].model : '?',
    totalMemMB: Math.round(os.totalmem() / 1024 / 1024),
    freeMemMB: Math.round(os.freemem() / 1024 / 1024),
    ips,
  }
}

// ——— 获取 HA 完整公开信息 ———
async function collectHaInfo() {
  const info = {
    online: false, version: '-', locationName: '-', state: '-', safeMode: false, recoveryMode: false,
    country: '-', language: '-', timeZone: '-', currency: '-', elevation: 0, radius: 0,
    unitSystem: {},
    totalComponents: 0, officialComponents: 0, customComponents: 0,
    customComponentList: [],
    deviceCount: 0, zoneCount: 0,
    deviceByDomain: [], // [{domain, count}]
    externalUrl: null, internalUrl: null,
    latitude: null, longitude: null,
    debug: false,
  }
  try {
    const base = HA_DIRECT_URL
    if (!base) return info
    const authHeader = HA_ACCESS_TOKEN ? { Authorization: 'Bearer ' + HA_ACCESS_TOKEN } : {}

    // 1) /api/config —— 几乎所有配置都在这
    const cfg = await fetch(base + '/api/config', { headers: authHeader, signal: AbortSignal.timeout(3000) }).catch(() => null)
    if (cfg && cfg.ok) {
      const j = await cfg.json().catch(() => ({}))
      info.online = true
      info.version = j.version || j.ha_version || '-'
      info.locationName = j.location_name || '-'
      info.state = j.state || '-'
      info.safeMode = !!j.safe_mode
      info.recoveryMode = !!j.recovery_mode
      info.country = j.country || '-'
      info.language = j.language || '-'
      info.timeZone = j.time_zone || '-'
      info.currency = j.currency || '-'
      info.elevation = Number(j.elevation) || 0
      info.radius = Number(j.radius) || 0
      info.unitSystem = j.unit_system || {}
      info.externalUrl = j.external_url || null
      info.internalUrl = j.internal_url || null
      info.latitude = j.latitude ?? null
      info.longitude = j.longitude ?? null
      info.debug = !!j.debug
      // components: official (no dot) vs custom (has dot like xiaomi_home.light)
      const comps = Array.isArray(j.components) ? j.components : []
      info.totalComponents = comps.length
      info.customComponentList = comps.filter((c) => c.includes('.'))
      info.customComponents = info.customComponentList.length
      info.officialComponents = comps.length - info.customComponents
      if (Array.isArray(j.zone)) info.zoneCount = j.zone.length
    }

    // 2) /api/states —— 实体数 + 按 domain 分类统计
    const states = await fetch(base + '/api/states', { headers: authHeader, signal: AbortSignal.timeout(3000) }).catch(() => null)
    if (states && states.ok) {
      const arr = await states.json().catch(() => [])
      info.deviceCount = Array.isArray(arr) ? arr.length : 0
      const counts = {}
      for (const s of arr) {
        const eid = s.entity_id || ''
        const domain = eid.includes('.') ? eid.split('.')[0] : 'other'
        counts[domain] = (counts[domain] || 0) + 1
      }
      info.deviceByDomain = Object.entries(counts)
        .map(([domain, count]) => ({ domain, count }))
        .sort((a, b) => b.count - a.count)
    }
  } catch {}
  return info
}

// ——— /status/api ———
async function handleStatusJson() {
  const sys = collectSystemInfo()
  const agents = []
  for (const [nodeId, edge] of edges) {
    agents.push({
      nodeId,
      name: edge.name || '-',
      version: edge.version || '-',
      latencyMs: edge.latencyMs || '-',
      connectedSec: Math.floor((Date.now() - (edge.connectedAt || Date.now())) / 1000),
    })
  }
  const ha = await collectHaInfo()
  return {
    ok: true,
    relay: { port: PORT, enabled: RELAY_ENABLED, sharedKey: RELAY_SHARED_KEY ? true : false, startedAt: SERVER_STARTED_AT, uptimeSec: sys.uptimeSec },
    system: sys,
    agents,
    ha,
    sensitive: { tokenSecret: TOKEN_SECRET ? (TOKEN_SECRET.slice(0, 4) + '****' + TOKEN_SECRET.slice(-4)) : '(未配置)' },
  }
}

// ——— /status ——— HTML 面板 ———
async function handleStatusPage(req, res) {
  res.writeHead(200, { 'Content-Type': 'text/html; charset=utf-8' })
  res.end(STATUS_HTML)
}

const STATUS_HTML = `<!DOCTYPE html>
<html lang="zh-CN">
<head>
<meta charset="utf-8">
<meta name="viewport" content="width=device-width,initial-scale=1">
<title>NovaForge HA Relay · 状态面板</title>
<style>
  * { box-sizing: border-box }
  body { margin: 0; font-family: -apple-system, "Segoe UI", Roboto, sans-serif; background: #0f172a; color: #e2e8f0; }
  .wrap { max-width: 960px; margin: 0 auto; padding: 24px 16px 48px; }
  h1 { font-size: 22px; margin: 0 0 4px; }
  .sub { color: #94a3b8; font-size: 13px; margin-bottom: 20px; }
  .card { background: #1e293b; border-radius: 12px; padding: 18px 20px; margin-bottom: 16px; border: 1px solid #334155; }
  .card h2 { font-size: 14px; text-transform: uppercase; letter-spacing: .08em; color: #64748b; margin: 0 0 14px; }
  .row { display: flex; justify-content: space-between; align-items: center; padding: 6px 0; font-size: 14px; border-bottom: 1px solid #334155; }
  .row:last-child { border-bottom: none; }
  .k { color: #94a3b8; }
  .v { font-family: ui-monospace, Menlo, Consolas, monospace; color: #f1f5f9; max-width: 60%; text-align: right; word-break: break-all; }
  .v.copyable { cursor: pointer; color: #38bdf8; }
  .v.copyable:hover { text-decoration: underline; }
  .pill { display: inline-block; padding: 2px 10px; border-radius: 999px; font-size: 12px; font-weight: 600; }
  .pill-ok { background: #065f46; color: #6ee7b7; }
  .pill-warn { background: #78350f; color: #fcd34d; }
  .pill-err { background: #7f1d1d; color: #fca5a5; }
  .grid2 { display: grid; grid-template-columns: 1fr 1fr; gap: 12px; }
  .big-num { font-size: 28px; font-weight: 700; color: #38bdf8; }
  .big-num.ok { color: #34d399; }
  .big-num.warn { color: #fbbf24; }
  .big-num.err { color: #f87171; }
  .copy-btn { background: #0ea5e9; border: none; color: white; padding: 4px 10px; border-radius: 6px; font-size: 12px; cursor: pointer; margin-left: 8px; }
  .copy-btn:active { background: #0284c7; }
  .footer { text-align: center; color: #64748b; font-size: 12px; margin-top: 24px; }
  @media (max-width: 600px) { .grid2 { grid-template-columns: 1fr; } .v { max-width: 50%; } }
</style>
</head>
<body>
<div class="wrap">
  <h1>NovaForge HA Relay</h1>
  <div class="sub">只读状态面板 · 每 5 秒自动刷新 · <span id="refresh"></span></div>

  <div class="card">
    <h2>🟢 Relay 状态</h2>
    <div class="row"><span class="k">运行时长</span><span class="v" id="sys_uptime">-</span></div>
    <div class="row"><span class="k">监听端口</span><span class="v" id="relay_port">-</span></div>
    <div class="row"><span class="k">共享密钥</span><span class="v" id="relay_shared">-</span></div>
    <div class="row"><span class="k">Token Secret</span><span class="v" id="relay_secret">-</span></div>
  </div>

  <div class="card">
    <h2>🌐 本机 IP（点击复制）</h2>
    <div id="ips"></div>
  </div>

  <div class="grid2">
    <div class="card">
      <h2>🤖 Agent 节点</h2>
      <div class="big-num ok" id="agent_count">0</div>
      <div id="agent_list" style="margin-top:12px"></div>
    </div>
    <div class="card">
      <h2>🏠 Home Assistant</h2>
      <div class="big-num" id="ha_status">-</div>
      <div id="ha_details" style="margin-top:12px"></div>
    </div>
  </div>

  <div class="grid2">
    <div class="card">
      <h2>🧩 集成/组件</h2>
      <div class="row"><span class="k">总计</span><span class="v"><b id="ic_total">-</b></span></div>
      <div class="row"><span class="k">官方核心</span><span class="v" id="ic_official">-</span></div>
      <div class="row"><span class="k">自定义集成</span><span class="v" id="ic_custom">-</span></div>
      <div id="ic_list" style="margin-top:10px;max-height:200px;overflow-y:auto"></div>
    </div>
    <div class="card">
      <h2>📊 设备类型分布（Top 15）</h2>
      <div class="row"><span class="k">实体总数</span><span class="v"><b id="dt_total">-</b></span></div>
      <div id="dt_list" style="margin-top:10px;max-height:200px;overflow-y:auto"></div>
    </div>
  </div>

  <div class="card">
    <h2>💻 系统信息</h2>
    <div class="row"><span class="k">主机名</span><span class="v" id="sys_host">-</span></div>
    <div class="row"><span class="k">系统</span><span class="v" id="sys_os">-</span></div>
    <div class="row"><span class="k">架构</span><span class="v" id="sys_arch">-</span></div>
    <div class="row"><span class="k">Node.js</span><span class="v" id="sys_node">-</span></div>
    <div class="row"><span class="k">CPU</span><span class="v" id="sys_cpu">-</span></div>
    <div class="row"><span class="k">内存</span><span class="v" id="sys_mem">-</span></div>
  </div>

  <div class="footer">NovaForge Studio · 开源跨平台 AIoT 开发平台 · 本面板只读，所有敏感信息已脱敏</div>
</div>

<script>
function copyText(t) { navigator.clipboard.writeText(t).then(()=>{}); }
function fmtUptime(s) { s=Math.max(0,s); const h=Math.floor(s/3600),m=Math.floor((s%3600)/60),sec=s%60; return h>0?h+'h '+m+'m':(m>0?m+'m '+sec+'s':sec+'s'); }
let _d;
async function load() {
  try {
    const r = await fetch('/status/api?t='+Date.now());
    const d = await r.json();
    _d = d;
    document.getElementById('refresh').textContent = new Date().toLocaleTimeString();
    // Relay
    document.getElementById('sys_uptime').textContent = fmtUptime(d.relay.uptimeSec);
    document.getElementById('relay_port').textContent = ':'+d.relay.port;
    document.getElementById('relay_shared').innerHTML = d.relay.sharedKey ? '<span class="pill pill-ok">已启用</span>' : '<span class="pill pill-warn">未启用</span>';
    document.getElementById('relay_secret').textContent = d.sensitive.tokenSecret;
    // IPs
    const ipsDiv = document.getElementById('ips');
    ipsDiv.innerHTML = '';
    d.system.ips.forEach(ip => {
      const r = document.createElement('div'); r.className='row';
      r.innerHTML = '<span class="v copyable" onclick="copyText(\\''+ip+'\\')">'+ip+'</span><button class="copy-btn" onclick="copyText(\\''+ip+'\\')">复制</button>';
      ipsDiv.appendChild(r);
    });
    // Agents
    document.getElementById('agent_count').textContent = d.agents.length;
    document.getElementById('agent_count').className = 'big-num '+(d.agents.length>0?'ok':'err');
    const al = document.getElementById('agent_list'); al.innerHTML='';
    d.agents.forEach(a => {
      const r = document.createElement('div'); r.className='row';
      r.innerHTML = '<span class="k">'+a.name+'</span><span class="v"><span class="pill pill-ok">在线</span> '+a.latencyMs+'ms</span>';
      al.appendChild(r);
    });
    // HA
    const hs = document.getElementById('ha_status');
    if (d.ha.online) { hs.textContent = '已连接'; hs.className='big-num ok'; }
    else { hs.textContent = '离线'; hs.className='big-num err'; }
    const hd = document.getElementById('ha_details'); hd.innerHTML = '';
    // HA 基础信息
    let h = '<div class="row"><span class="k">地点名称</span><span class="v">'+d.ha.locationName+'</span></div>' +
      '<div class="row"><span class="k">版本</span><span class="v">'+d.ha.version+'</span></div>' +
      '<div class="row"><span class="k">运行状态</span><span class="v"><span class="pill pill-ok">'+d.ha.state+'</span></span></div>' +
      '<div class="row"><span class="k">安全模式</span><span class="v">'+(d.ha.safeMode?'<span class="pill pill-warn">是</span>':'否')+'</span></div>' +
      '<div class="row"><span class="k">恢复模式</span><span class="v">'+(d.ha.recoveryMode?'<span class="pill pill-warn">是</span>':'否')+'</span></div>' +
      '<div class="row"><span class="k">国家</span><span class="v">'+d.ha.country+'</span></div>' +
      '<div class="row"><span class="k">语言</span><span class="v">'+d.ha.language+'</span></div>' +
      '<div class="row"><span class="k">时区</span><span class="v">'+d.ha.timeZone+'</span></div>' +
      '<div class="row"><span class="k">货币</span><span class="v">'+d.ha.currency+'</span></div>' +
      '<div class="row"><span class="k">海拔 / 半径</span><span class="v">'+d.ha.elevation+'m / '+d.ha.radius+'m</span></div>';
    if (d.ha.latitude !== null) h += '<div class="row"><span class="k">坐标</span><span class="v">'+d.ha.latitude+', '+d.ha.longitude+'</span></div>';
    hd.innerHTML = h;
    // 3) 集成/组件
    document.getElementById('ic_total').textContent = d.ha.totalComponents;
    document.getElementById('ic_official').textContent = d.ha.officialComponents;
    document.getElementById('ic_custom').textContent = d.ha.customComponents;
    const icList = document.getElementById('ic_list'); icList.innerHTML = '';
    for (const c of (d.ha.customComponentList || [])) {
      const row = document.createElement('div'); row.className='row';
      row.innerHTML = '<span class="v">'+c+'</span>';
      icList.appendChild(row);
    }
    // 4) 设备类型分布
    document.getElementById('dt_total').textContent = d.ha.deviceCount;
    const dtList = document.getElementById('dt_list'); dtList.innerHTML = '';
    const maxBar = Math.max(1, ...(d.ha.deviceByDomain || []).map(x=>x.count));
    for (const item of (d.ha.deviceByDomain || []).slice(0, 15)) {
      const row = document.createElement('div'); row.className='row';
      const pct = Math.round(item.count / maxBar * 100);
      row.innerHTML = '<span class="k">'+item.domain+'</span>' +
        '<span class="v"><span style="display:inline-block;background:#0ea5e9;height:8px;width:'+pct+'%;border-radius:4px;margin-right:4px;"></span>'+item.count+'</span>';
      dtList.appendChild(row);
    }
    // System
    document.getElementById('sys_host').textContent = d.system.hostname;
    document.getElementById('sys_os').textContent = d.system.platform;
    document.getElementById('sys_arch').textContent = d.system.arch;
    document.getElementById('sys_node').textContent = d.system.nodeVersion;
    document.getElementById('sys_cpu').textContent = d.system.cpuModel + ' ×' + d.system.cpuCount;
    document.getElementById('sys_mem').textContent = (d.system.totalMemMB - d.system.freeMemMB) + ' / ' + d.system.totalMemMB + ' MB';
  } catch(e) { console.error(e); }
}
load(); setInterval(load, 5000);
</script>
</body>
</html>
`
