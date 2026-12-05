import { app, safeStorage } from 'electron'
import fs from 'node:fs'
import http from 'node:http'
import https from 'node:https'
import os from 'node:os'
import path from 'node:path'
import { createHash, randomBytes } from 'node:crypto'
import type { AccountService } from './account'
import { maskToken, type McpAccess, type McpResult } from '../shared/mcp'

/**
 * MCP 接入服务：令牌由本机发起，签名由云端实例背书。
 *
 * 与账号体系的关系（同源绑定）：
 *  - 身份根是邮箱账号；AI 身份 `ai_xxxx` 由邮箱确定性派生，一个账号只有一个 AI 身份；
 *  - 软件内只做两件事：拿本机 deviceId 向云端 `/v1/ai/sign` 换签名，然后本地存起来；
 *  - 云端验签通过后，令牌里的 `sub`（AI 身份）与账号是同一张表里登记的绑定关系，
 *    所以「谁在用这个 AI」由服务端判定，不看客户端自称；
 *  - 令牌落盘用 safeStorage（Windows DPAPI）加密，明文只在内存与界面展示。
 *
 * 服务地址与令牌是客户端唯一需要填的两样东西；工作区、技能、配额都在云端实例里。
 */

const MCP_FILE = 'mcp.json'
/** 默认云端实例：Cloudflare Workers 部署的远程 MCP */
const DEFAULT_SERVER = 'https://novaforge-mcp.novaforge-mcp.workers.dev'
/** 剩余有效期不足该值时，自动向云端换一次新签名 */
const REFRESH_AHEAD_MS = 7 * 24 * 3600 * 1000
const SIGN_TIMEOUT_MS = 15000

/** 把用户填的地址规范化成「实例根地址」，兼容带 /mcp 的粘贴 */
export function normalizeServerUrl(input: string): string {
  let url = String(input || '').trim()
  if (!url) return DEFAULT_SERVER
  if (!/^https?:\/\//i.test(url)) url = `https://${url}`
  url = url.replace(/\/+$/, '').replace(/\/mcp$/i, '')
  return url.replace(/\/+$/, '')
}

interface TokenRecord {
  accountId: string
  email: string
  aiId: string
  /** safeStorage 加密后的令牌（base64） */
  tokenEnc: string
  issuedAt: number
  rotatedAt: number
  /** 云端给出的到期时间（毫秒时间戳） */
  expiresAt: number
  /** kv = 服务端已登记绑定；stateless = 仅签名校验 */
  binding: string
  device: string
}

interface Store {
  deviceId: string
  serverUrl: string
  tokens: TokenRecord[]
}

interface SignResult {
  token: string
  aiId: string
  expiresAt: number
  binding: string
}

function dataPath(): string {
  return path.join(app.getPath('userData'), MCP_FILE)
}

function emptyStore(): Store {
  return { deviceId: '', serverUrl: DEFAULT_SERVER, tokens: [] }
}

function readStore(): Store {
  try {
    const raw = JSON.parse(fs.readFileSync(dataPath(), 'utf8')) as Partial<Store>
    return {
      deviceId: typeof raw.deviceId === 'string' ? raw.deviceId : '',
      serverUrl: typeof raw.serverUrl === 'string' ? raw.serverUrl : DEFAULT_SERVER,
      tokens: Array.isArray(raw.tokens) ? (raw.tokens as TokenRecord[]) : [],
    }
  } catch {
    return emptyStore()
  }
}

function writeStore(store: Store): void {
  try {
    fs.mkdirSync(path.dirname(dataPath()), { recursive: true })
    fs.writeFileSync(dataPath(), JSON.stringify(store, null, 2), 'utf8')
  } catch {
    /* ignore */
  }
}

function encrypt(value: string): string {
  const buf = safeStorage.isEncryptionAvailable()
    ? safeStorage.encryptString(value)
    : Buffer.from(value, 'utf8')
  return buf.toString('base64')
}

function decrypt(value: string): string {
  try {
    const buf = Buffer.from(value, 'base64')
    return safeStorage.isEncryptionAvailable() ? safeStorage.decryptString(buf) : buf.toString('utf8')
  } catch {
    return ''
  }
}

/** 一个账号一个 AI 身份：由邮箱派生，跨设备稳定（与服务端规则完全一致） */
function deriveAiId(email: string): string {
  return `ai_${createHash('sha256').update(`${email.trim().toLowerCase()}|novaforge-ai`).digest('hex').slice(0, 16)}`
}

function deviceName(): string {
  try {
    return os.hostname() || '本机'
  } catch {
    return '本机'
  }
}

/** 向云端实例发起 POST，返回解析后的 JSON（失败抛 Error，信息可直接展示给用户） */
function postJson(
  base: string,
  endpoint: string,
  body: unknown,
  extraHeaders: Record<string, string> = {},
): Promise<Record<string, unknown>> {
  return new Promise((resolve, reject) => {
    let url: URL
    try {
      url = new URL(base + endpoint)
    } catch {
      reject(new Error('云端实例地址不合法'))
      return
    }
    const lib = url.protocol === 'http:' ? http : https
    const data = JSON.stringify(body ?? {})
    const req = lib.request(
      {
        protocol: url.protocol,
        hostname: url.hostname,
        port: url.port || (url.protocol === 'http:' ? 80 : 443),
        path: url.pathname + url.search,
        method: 'POST',
        headers: {
          'Content-Type': 'application/json',
          Accept: 'application/json',
          'Content-Length': Buffer.byteLength(data),
          ...extraHeaders,
        },
      },
      (res) => {
        const chunks: Buffer[] = []
        res.on('data', (c: Buffer) => chunks.push(c))
        res.on('end', () => {
          const text = Buffer.concat(chunks).toString('utf8')
          let parsed: Record<string, unknown> | null = null
          try {
            parsed = text ? (JSON.parse(text) as Record<string, unknown>) : null
          } catch {
            parsed = null
          }
          const status = res.statusCode ?? 0
          if (status < 200 || status >= 300) {
            const msg =
              (parsed && (parsed.message as string)) ||
              (parsed && (parsed.error as string)) ||
              `HTTP ${status}`
            reject(new Error(String(msg)))
            return
          }
          if (!parsed) {
            reject(new Error('云端返回内容无法解析'))
            return
          }
          resolve(parsed)
        })
      },
    )
    req.setTimeout(SIGN_TIMEOUT_MS, () => req.destroy(new Error('连接云端实例超时')))
    req.on('error', (e: Error) => reject(e))
    req.write(data)
    req.end()
  })
}

/** 用「邮箱 + 本机 deviceId」向云端换签名，返回可直接使用的令牌 */
async function signWithCloud(
  serverUrl: string,
  email: string,
  aiId: string,
  deviceId: string,
): Promise<SignResult> {
  const data = await postJson(serverUrl, '/v1/ai/sign', {
    email,
    aiId,
    deviceId,
    deviceName: deviceName(),
  })
  if (!data.ok) throw new Error(String(data.message || data.error || '云端拒绝签发'))
  const token = String(data.token || '')
  if (!token.startsWith('nf1.')) throw new Error('云端返回的令牌格式不正确')
  return {
    token,
    aiId: String(data.aiId || aiId),
    expiresAt: Number(data.expiresAt || 0),
    binding: String(data.binding || 'stateless'),
  }
}

export class McpService {
  private build(
    email: string,
    record: TokenRecord,
    token: string,
    serverUrl: string,
    error?: string,
  ): McpAccess {
    return {
      signedIn: true,
      email,
      aiId: record.aiId,
      serverUrl,
      token,
      tokenPreview: maskToken(token),
      issuedAt: record.issuedAt,
      rotatedAt: record.rotatedAt,
      expiresAt: record.expiresAt,
      binding: record.binding,
      device: record.device || deviceName(),
      error,
    }
  }

  private blank(error?: string, serverUrl?: string): McpAccess {
    return {
      signedIn: false,
      email: null,
      aiId: null,
      serverUrl: serverUrl ?? readStore().serverUrl,
      token: '',
      tokenPreview: '',
      issuedAt: 0,
      rotatedAt: 0,
      expiresAt: 0,
      binding: '',
      device: deviceName(),
      error,
    }
  }

  /**
   * 读取当前账号的接入信息。
   * issue=false 只读本地缓存；issue=true 时缓存不存在或临近过期就向云端换签名。
   */
  async access(accounts: AccountService, issue = true): Promise<McpAccess> {
    const state = accounts.status()
    if (state.phase !== 'signedIn' || !state.account) {
      return this.blank('请先在软件里登录邮箱账号，再获取令牌')
    }
    const account = state.account
    const aiId = deriveAiId(account.email)
    const store = readStore()
    let dirty = false
    if (!store.deviceId) {
      store.deviceId = randomBytes(8).toString('hex')
      dirty = true
    }
    const server = normalizeServerUrl(store.serverUrl)
    if (server !== store.serverUrl) {
      store.serverUrl = server
      dirty = true
    }
    if (dirty) writeStore(store)

    const idx = store.tokens.findIndex((t) => t.accountId === account.id)
    const cached = idx >= 0 ? store.tokens[idx] : null
    const now = Date.now()

    if (cached) {
      const token = decrypt(cached.tokenEnc)
      const fresh = !!token && (!cached.expiresAt || cached.expiresAt - now > REFRESH_AHEAD_MS)
      if (fresh) return this.build(account.email, cached, token, server)
      if (!issue && token) {
        const near = cached.expiresAt && cached.expiresAt <= now
        return this.build(
          account.email,
          cached,
          token,
          server,
          near ? '令牌已过期，请点「重置令牌」重新获取' : undefined,
        )
      }
    }

    try {
      const signed = await signWithCloud(server, account.email, aiId, store.deviceId)
      const record: TokenRecord = {
        accountId: account.id,
        email: account.email,
        aiId: signed.aiId || aiId,
        tokenEnc: encrypt(signed.token),
        issuedAt: cached ? cached.issuedAt : now,
        rotatedAt: cached ? cached.rotatedAt : 0,
        expiresAt: signed.expiresAt,
        binding: signed.binding,
        device: deviceName(),
      }
      if (idx >= 0) store.tokens[idx] = record
      else store.tokens.push(record)
      writeStore(store)
      return this.build(account.email, record, signed.token, server)
    } catch (e) {
      const msg = e instanceof Error ? e.message : String(e)
      if (cached) {
        const token = decrypt(cached.tokenEnc)
        if (token && (!cached.expiresAt || cached.expiresAt > now)) {
          return this.build(
            account.email,
            cached,
            token,
            server,
            `未能向云端换取新签名（${msg}），当前显示的是尚未过期的旧令牌`,
          )
        }
      }
      const access = this.blank(`无法从云端实例换取令牌签名：${msg}`, server)
      access.signedIn = false
      access.email = account.email
      access.aiId = aiId
      return access
    }
  }

  /** 保存云端实例地址（只留在本机），随后按新地址重新换签名 */
  async setServerUrl(accounts: AccountService, url: string): Promise<McpAccess> {
    const store = readStore()
    store.serverUrl = normalizeServerUrl(url)
    // 换实例即旧签名作废，清掉缓存令牌
    store.tokens = []
    writeStore(store)
    return await this.access(accounts, true)
  }

  /**
   * 重置令牌：向云端重新换一份签名，AI 身份与账号绑定不变。
   * 旧签名令牌在到期前仍然可验（无状态签名无法逐条吊销），要立即全部失效请用 revoke。
   */
  async rotate(accounts: AccountService): Promise<McpResult> {
    const state = accounts.status()
    if (state.phase !== 'signedIn' || !state.account) {
      const access = this.blank('请先在软件里登录邮箱账号，再获取令牌')
      return { ok: false, access, error: access.error }
    }
    const store = readStore()
    store.tokens = store.tokens.filter((t) => t.accountId !== state.account!.id)
    writeStore(store)
    const access = await this.access(accounts, true)
    return { ok: !access.error, access, error: access.error }
  }

  /** 吊销：通知云端把该 AI 身份下的所有令牌作废，并删除本机令牌 */
  async revoke(accounts: AccountService): Promise<McpResult> {
    const state = accounts.status()
    const store = readStore()
    let error: string | undefined
    const record = state.phase === 'signedIn' && state.account
      ? store.tokens.find((t) => t.accountId === state.account!.id)
      : undefined
    if (record) {
      const token = decrypt(record.tokenEnc)
      if (token) {
        try {
          const data = await postJson(
            normalizeServerUrl(store.serverUrl),
            '/v1/ai/revoke',
            {},
            { Authorization: `Bearer ${token}` },
          )
          if (!data.ok) error = String(data.message || data.error || '云端未确认吊销')
        } catch (e) {
          error = `云端未确认吊销（${e instanceof Error ? e.message : String(e)}），本机令牌已删除，云端令牌到期后自然失效`
        }
      }
      store.tokens = store.tokens.filter((t) => t.accountId !== record.accountId)
      writeStore(store)
    }
    const access = this.blank(error ?? '令牌已吊销，重新获取即可')
    return { ok: !error, access, error }
  }
}

export const mcpService = new McpService()