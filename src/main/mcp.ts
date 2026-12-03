import { app, safeStorage } from 'electron'
import fs from 'node:fs'
import os from 'node:os'
import path from 'node:path'
import { createHash, randomBytes } from 'node:crypto'
import type { AccountService } from './account'
import { maskToken, type McpAccess, type McpResult } from '../shared/mcp'

/**
 * MCP 接入服务：按「邮箱账号 + AI 身份」签发访问令牌。
 *
 * 与账号体系的关系：
 *  - 身份根是邮箱账号；AI 身份由其派生，一个账号只有一个 AI 身份（ai_xxxx）；
 *  - 令牌在软件里生成，safeStorage（Windows DPAPI）加密后挂在账号下；
 *  - 换设备重新取一次即可，旧令牌仍对应同一 AI 身份；
 *  - 重置令牌会让旧令牌失效（服务端按新令牌校验）。
 *
 * 软件只提供「地址 + 令牌」两样东西，服务端工作区/技能/配额都在云端实例里。
 */

const MCP_FILE = 'mcp.json'

interface TokenRecord {
  accountId: string
  email: string
  aiId: string
  /** safeStorage 加密后的令牌（base64） */
  tokenEnc: string
  issuedAt: number
  rotatedAt: number
  device: string
}

interface Store {
  deviceId: string
  serverUrl: string
  tokens: TokenRecord[]
}

function dataPath(): string {
  return path.join(app.getPath('userData'), MCP_FILE)
}

function emptyStore(): Store {
  return { deviceId: '', serverUrl: '', tokens: [] }
}

function readStore(): Store {
  try {
    const raw = JSON.parse(fs.readFileSync(dataPath(), 'utf8')) as Partial<Store>
    return {
      deviceId: typeof raw.deviceId === 'string' ? raw.deviceId : '',
      serverUrl: typeof raw.serverUrl === 'string' ? raw.serverUrl : '',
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

/** 一个账号一个 AI 身份：由邮箱派生，跨设备稳定 */
function deriveAiId(email: string): string {
  return `ai_${createHash('sha256').update(`${email.trim().toLowerCase()}|novaforge-ai`).digest('hex').slice(0, 16)}`
}

function newToken(): string {
  return `nf_${randomBytes(32).toString('base64url')}`
}

function deviceName(): string {
  try {
    return os.hostname() || '本机'
  } catch {
    return '本机'
  }
}

function blankAccess(error?: string): McpAccess {
  return {
    signedIn: false,
    email: null,
    aiId: null,
    serverUrl: readStore().serverUrl,
    token: '',
    tokenPreview: '',
    issuedAt: 0,
    rotatedAt: 0,
    device: deviceName(),
    error,
  }
}

export class McpService {
  /** 读取（必要时签发）当前账号的 MCP 接入信息 */
  access(accounts: AccountService, issue = true): McpAccess {
    const state = accounts.status()
    if (state.phase !== 'signedIn' || !state.account) {
      return blankAccess('请先在软件里登录邮箱账号，再获取令牌')
    }
    const account = state.account
    const aiId = deriveAiId(account.email)
    const store = readStore()
    if (!store.deviceId) {
      store.deviceId = randomBytes(8).toString('hex')
      writeStore(store)
    }

    let record = store.tokens.find((t) => t.accountId === account.id)
    if (!record && issue) {
      const now = Date.now()
      record = {
        accountId: account.id,
        email: account.email,
        aiId,
        tokenEnc: encrypt(newToken()),
        issuedAt: now,
        rotatedAt: 0,
        device: deviceName(),
      }
      store.tokens.push(record)
      writeStore(store)
    }

    if (!record) {
      return {
        ...blankAccess(),
        signedIn: true,
        email: account.email,
        aiId,
      }
    }

    const token = decrypt(record.tokenEnc)
    return {
      signedIn: true,
      email: account.email,
      aiId,
      serverUrl: store.serverUrl,
      token,
      tokenPreview: maskToken(token),
      issuedAt: record.issuedAt,
      rotatedAt: record.rotatedAt,
      device: record.device || deviceName(),
    }
  }

  /** 保存云端实例地址（只存在本机，不上传） */
  setServerUrl(accounts: AccountService, url: string): McpAccess {
    const store = readStore()
    store.serverUrl = (url ?? '').trim()
    writeStore(store)
    const access = this.access(accounts, false)
    this.last = access
    return access
  }

  private last: McpAccess | null = null

  /** 重置令牌：旧令牌立即作废，新令牌仍属于同一个 AI 身份 */
  rotate(accounts: AccountService): McpResult {
    const state = accounts.status()
    if (state.phase !== 'signedIn' || !state.account) {
      const access = blankAccess('请先在软件里登录邮箱账号，再获取令牌')
      this.last = access
      return { ok: false, access, error: access.error }
    }
    const account = state.account
    const store = readStore()
    const now = Date.now()
    const idx = store.tokens.findIndex((t) => t.accountId === account.id)
    const record: TokenRecord = {
      accountId: account.id,
      email: account.email,
      aiId: deriveAiId(account.email),
      tokenEnc: encrypt(newToken()),
      issuedAt: idx >= 0 ? store.tokens[idx].issuedAt : now,
      rotatedAt: now,
      device: deviceName(),
    }
    if (idx >= 0) store.tokens[idx] = record
    else store.tokens.push(record)
    writeStore(store)
    const access = this.access(accounts)
    this.last = access
    return { ok: true, access }
  }

  /** 吊销：删除本机令牌，等同于让该设备退出 MCP 接入 */
  revoke(accounts: AccountService): McpResult {
    const state = accounts.status()
    const store = readStore()
    if (state.phase === 'signedIn' && state.account) {
      store.tokens = store.tokens.filter((t) => t.accountId !== state.account!.id)
      writeStore(store)
    }
    const access = blankAccess('令牌已吊销，重新获取即可')
    this.last = access
    return { ok: true, access }
  }
}

export const mcpService = new McpService()