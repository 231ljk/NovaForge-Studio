/**
 * MCP 服务接入（云端实例）
 *
 * 模型约定：
 *  - 邮箱账号是唯一身份根，AI 身份挂在账号下，一个账号一个 AI 身份；
 *  - 令牌由软件按「账号 + AI 身份」签发，不在任何客户端各自生成；
 *  - 客户端只需要两样东西：服务地址 + 软件里取到的令牌（Authorization: Bearer <token>）；
 *  - 服务端工作文件、工作区、技能、配额都在云端实例里，不落到本机硬盘。
 */

export interface McpAccess {
  /** 桌面软件是否已登录邮箱账号 */
  signedIn: boolean
  /** 账号邮箱 */
  email: string | null
  /** 该账号下的 AI 身份指纹（一个账号一个 AI 身份） */
  aiId: string | null
  /** 云端 MCP 服务地址 */
  serverUrl: string
  /** 明文令牌（仅本机展示用，落盘为 safeStorage 加密串） */
  token: string
  /** 掩码令牌，用于列表展示 */
  tokenPreview: string
  /** 令牌签发时间 */
  issuedAt: number
  /** 最近一次重置时间 */
  rotatedAt: number
  /** 本机设备名，便于在多设备里区分 */
  device: string
  error?: string
}

export interface McpResult {
  ok: boolean
  access: McpAccess
  error?: string
}

/** 客户端可用的标准配置片段 */
export function mcpClientConfig(access: McpAccess): string {
  return JSON.stringify(
    {
      mcpServers: {
        novaforge: {
          url: access.serverUrl || 'https://<你的实例域名>/mcp',
          headers: { Authorization: `Bearer ${access.token || '<软件内获取的令牌>'}` },
        },
      },
    },
    null,
    2,
  )
}

export function maskToken(token: string): string {
  if (!token) return ''
  if (token.length <= 12) return `${token.slice(0, 4)}****`
  return `${token.slice(0, 8)}****${token.slice(-4)}`
}