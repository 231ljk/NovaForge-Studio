/**
 * NovaForge HA 中转协议 —— 共享类型定义
 *
 * 架构：
 *
 *  手机 APP ──HTTPS──▶ 云中转服务器(Relay) ◀──SSE/WS── Relay Agent（跑在 HA 旁边的代理节点）
 *                          │
 *                          └──▶ 本地 HA（内网/公网地址均可）
 *
 * 三种角色：
 *  - Client   手机端：发起请求，不持有 HA 的网络可达性
 *  - Agent    代理节点：持有对 HA 的网络可达性，通过 SSE 把 Relay 下发的请求代理给 HA
 *  - Relay    云中转服务器：路由 + 请求-响应匹配 + JWT 鉴权
 *
 * 两种连接：
 *  1. Agent → Relay  长连接（SSE GET /relay/connect?token=xxx），Relay 下发请求、Agent 回传响应
 *  2. Client → Relay 短连接（HTTPS POST /relay/proxy），Relay 匹配到 Agent 后转发
 */

/** JWT 载荷：标准三段，iss 是 HA 实例的稳定标识 */
export interface RelayJwtPayload {
  /** issuer：HA 实例的唯一 ID（如 52cec69d4d4e45378f57b77132131c9d） */
  iss: string
  /** 签发时间戳（秒） */
  iat?: number
  /** 过期时间戳（秒） */
  exp?: number
}

/** Agent 注册时的元信息 */
export interface AgentRegisterInfo {
  /** HA 实例 ID，必须与 JWT payload.iss 一致 */
  nodeId: string
  /** 代理节点的人类可读名称 */
  name?: string
  /** 代理节点版本号 */
  version?: string
  /** 心跳间隔（毫秒） */
  heartbeatMs?: number
}

/** Client 发起请求时的路由参数 */
export interface RelayRoute {
  /** 直接指定 nodeId（最快） */
  nodeId?: string
  /** 通过 JWT 拿到 iss 作为 nodeId（用户可以直接粘 token） */
  token?: string
}

/** Client → Relay 的请求体：任意 HA REST API 调用 */
export interface RelayProxyRequest {
  /** 目标 HA 的路由信息（nodeId 或 JWT token） */
  route: RelayRoute
  /** HA API 路径，如 /api/states */
  path: string
  /** HTTP 方法，默认 GET */
  method?: string
  /** 附加请求头（如 HA Long-Lived Token） */
  headers?: Record<string, string>
  /** 请求体 */
  body?: string
  /** 超时毫秒数，默认 15000，最大 60000 */
  timeoutMs?: number
}

/** Relay → Agent 的请求：带 requestId 用于响应匹配 */
export interface AgentDownstreamRequest {
  /** 随机 UUID，用于 Agent 回传时关联 */
  requestId: string
  /** HA 路径 */
  path: string
  /** HTTP 方法 */
  method: string
  /** 请求头 */
  headers: Record<string, string>
  /** 请求体 */
  body?: string
  /** 超时（由 Relay 倒计时） */
  timeoutMs: number
}

/** Agent → Relay 的 SSE 事件（回传响应 / 心跳 / 错误） */
export type AgentUpstreamEvent =
  | { type: 'pong'; at: number }
  | { type: 'response'; requestId: string; status: number; headers: Record<string, string>; body: string; at: number }
  | { type: 'error'; requestId: string; message: string; at: number }
  | { type: 'hello'; nodeId: string; name?: string; version?: string; edgeToken?: string; at: number }

/** Relay → Agent 的 SSE 事件（下发请求 / 心跳） */
export type RelayDownstreamEvent =
  | { type: 'ping'; at: number }
  | ({ type: 'request' } & AgentDownstreamRequest)

/** Relay → Client 的响应 */
export interface RelayProxyResponse {
  ok: boolean
  /** HA 原始 HTTP 状态码 */
  status?: number
  /** 响应头 */
  headers?: Record<string, string>
  /** 响应体字符串 */
  body?: string
  /** 错误描述（ok=false 时） */
  error?: string
  /** 命中的 nodeId */
  nodeId?: string
}

// —— SSE 封装工具 ——

export function encodeSse<T>(payload: T): string {
  return `data: ${JSON.stringify(payload)}\n\n`
}

// —— JWT 解析（无签名验证，仅提取 iss/nodeId，签名验证由 Relay 服务器做）——

/**
 * 把 JWT 字符串拆出 header / payload / signature 三段并做 base64url 解码。
 * 仅解析 payload，不做签名校验——签名由 Relay 服务器验证。
 * 失败返回 null。
 */
export function decodeJwt(token: string): RelayJwtPayload | null {
  try {
    const parts = token.trim().split('.')
    if (parts.length !== 3) return null
    const pad = (s: string): string => {
      const r = s.replace(/-/g, '+').replace(/_/g, '/')
      while (r.length % 4) r += '='
      return r
    }
    const payload = JSON.parse(Buffer.from(pad(parts[1]), 'base64').toString('utf8')) as RelayJwtPayload
    if (!payload.iss || typeof payload.iss !== 'string') return null
    return payload
  } catch {
    return null
  }
}

/** 从 RelayRoute 中解析出 nodeId：优先 nodeId 字段，其次 JWT payload.iss */
export function resolveNodeId(route: RelayRoute): string | null {
  if (route.nodeId && typeof route.nodeId === 'string' && route.nodeId.trim()) return route.nodeId.trim()
  if (route.token && typeof route.token === 'string') {
    const payload = decodeJwt(route.token)
    if (payload) return payload.iss
  }
  return null
}

/** 当前 Relay 协议版本（用于握手时协商） */
export const RELAY_PROTOCOL_VERSION = 1
