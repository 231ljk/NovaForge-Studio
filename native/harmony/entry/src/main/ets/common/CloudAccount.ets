import http from '@ohos.net.http';
import preferences from '@ohos.data.preferences';
import common from '@ohos.app.ability.common';

/** 统一云账号入口：CloudBase 云函数 login 的 HTTP 访问地址，五端与小程序共用同一账号库。 */
export const CLOUD_ENDPOINT: string =
  'https://very-squid-d5gwcdki10d56d962-1454056908.ap-shanghai.app.tcloudbase.com/login';

const SESSION_TTL_MS: number = 30 * 24 * 60 * 60 * 1000;

/** 云端账号视图，字段与云函数 sessionPayload 对齐。 */
export interface NfAccount {
  id: string;
  email: string;
  name: string;
  homeName: string;
  seed: number;
  admin: boolean;
  roles: string[];
  roleLabels: string[];
  isRoot: boolean;
  builtin: boolean;
  token: string;
  tokenTs: number;
}

/** 认证结果：needsCreate 表示邮箱尚未注册，可确认后创建。 */
export interface AuthOutcome {
  ok: boolean;
  account?: NfAccount;
  code: string;
  message: string;
  needsCreate: boolean;
  networkError: boolean;
}

interface SessionData {
  account?: NfAccount;
}

interface CloudReply {
  ok?: boolean;
  code?: string;
  message?: string;
  data?: SessionData;
}

interface LoginRequest {
  action: string;
  email: string;
  password: string;
}

interface RegisterRequest {
  action: string;
  email: string;
  password: string;
  name: string;
  securityWord: string;
}

interface VerifyRequest {
  action: string;
  email: string;
  token: string;
  tokenTs: number;
}

function fail(message: string, code: string = '', network: boolean = false): AuthOutcome {
  return { ok: false, code: code, message: message, needsCreate: false, networkError: network };
}

export function isValidEmail(email: string): boolean {
  return /^[A-Za-z0-9._%+\-]+@[A-Za-z0-9.\-]+\.[A-Za-z]{2,}$/.test(email.trim());
}

export function hasValidToken(account: NfAccount): boolean {
  return account.token !== undefined && account.token.length > 0 && account.tokenTs > 0 &&
    Date.now() - account.tokenTs < SESSION_TTL_MS;
}

/** 云端账号客户端：密码只在云端校验，本机仅缓存会话 token。 */
export class CloudAccountClient {
  private async post(body: string): Promise<CloudReply> {
    const request = http.createHttp();
    try {
      const response = await request.request(CLOUD_ENDPOINT, {
        method: http.RequestMethod.POST,
        header: { 'Content-Type': 'application/json' },
        extraData: body,
        connectTimeout: 15000,
        readTimeout: 25000
      });
      const text: string = response.result as string;
      if (!text) {
        return { ok: false, code: 'EMPTY_BODY', message: '账号服务无响应' };
      }
      return JSON.parse(text) as CloudReply;
    } finally {
      request.destroy();
    }
  }

  private toOutcome(reply: CloudReply): AuthOutcome {
    if (reply.ok === true) {
      const account = reply.data ? reply.data.account : undefined;
      if (!account) {
        return fail('账号服务返回数据异常，请稍后重试。', 'BAD_DATA');
      }
      return { ok: true, account: account, code: '', message: '', needsCreate: false, networkError: false };
    }
    const code: string = reply.code ? reply.code : '';
    const message: string = reply.message ? reply.message : `云端返回错误 ${code}`;
    return fail(message, code);
  }

  async login(email: string, password: string): Promise<AuthOutcome> {
    const mail: string = email.trim().toLowerCase();
    if (!isValidEmail(mail)) return fail('请输入有效的邮箱地址');
    if (password.length === 0) return fail('请输入密码');

    const body: LoginRequest = { action: 'email-login', email: mail, password: password };
    try {
      const reply = await this.post(JSON.stringify(body));
      const outcome = this.toOutcome(reply);
      if (!outcome.ok && outcome.code === 'BAD_CREDENTIALS') {
        outcome.needsCreate = true;
        outcome.message = '该邮箱尚未注册账号，或密码不正确。确认无误后可创建云端账号。';
      }
      return outcome;
    } catch (err) {
      return fail('无法连接账号服务，请检查网络后重试。', '', true);
    }
  }

  async register(email: string, password: string, name: string, securityWord: string): Promise<AuthOutcome> {
    const mail: string = email.trim().toLowerCase();
    if (!isValidEmail(mail)) return fail('请输入有效的邮箱地址');
    if (password.length < 6) return fail('密码至少 6 位');
    if (securityWord.trim().length < 2) return fail('请填写至少 2 个字的密保词，用于找回密码');

    const body: RegisterRequest = {
      action: 'email-register',
      email: mail,
      password: password,
      name: name.trim(),
      securityWord: securityWord.trim()
    };
    try {
      const reply = await this.post(JSON.stringify(body));
      return this.toOutcome(reply);
    } catch (err) {
      return fail('无法连接账号服务，请检查网络后重试。', '', true);
    }
  }

  async verify(account: NfAccount): Promise<AuthOutcome> {
    const body: VerifyRequest = {
      action: 'session-verify',
      email: account.email,
      token: account.token,
      tokenTs: account.tokenTs
    };
    try {
      const reply = await this.post(JSON.stringify(body));
      return this.toOutcome(reply);
    } catch (err) {
      return fail('无法连接账号服务，请检查网络后重试。', '', true);
    }
  }
}

/** 本机会话缓存：只存账号视图与 token，不含密码。 */
export class SessionStore {
  private context: common.UIAbilityContext;

  constructor(context: common.UIAbilityContext) {
    this.context = context;
  }

  async load(): Promise<NfAccount | undefined> {
    try {
      const pref = await preferences.getPreferences(this.context, 'novaforge_session');
      const raw = await pref.get('session', '') as string;
      if (!raw) return undefined;
      return JSON.parse(raw) as NfAccount;
    } catch (err) {
      return undefined;
    }
  }

  async save(account: NfAccount): Promise<void> {
    const pref = await preferences.getPreferences(this.context, 'novaforge_session');
    await pref.put('session', JSON.stringify(account));
    await pref.put('last_email', account.email);
    await pref.flush();
  }

  async lastEmail(): Promise<string> {
    const pref = await preferences.getPreferences(this.context, 'novaforge_session');
    return await pref.get('last_email', '') as string;
  }

  async clear(): Promise<void> {
    const pref = await preferences.getPreferences(this.context, 'novaforge_session');
    await pref.delete('session');
    await pref.flush();
  }
}