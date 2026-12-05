/* NovaForge 软件版 · MCP 接入（手机端）
 *
 * 令牌在这台手机上发起，签名由云端实例背书：邮箱账号是身份根，AI 身份挂在账号下。
 * 同一个邮箱账号在一台设备上只有一套令牌；换设备不换 AI 身份，服务端按签名里的 AI 指纹判定归属。
 * 所有移动端（Android / HarmonyOS / iOS）共用本文件。
 */
window.NF = window.NF || {};

(function (NF) {
  'use strict';

  var KEY = 'nf-mcp-access';

  // ---------------- 精简 SHA-256（不依赖 crypto.subtle，file:// 下也能用） ----------------

  var K = [
    0x428a2f98, 0x71374491, 0xb5c0fbcf, 0xe9b5dba5, 0x3956c25b, 0x59f111f1, 0x923f82a4, 0xab1c5ed5,
    0xd807aa98, 0x12835b01, 0x243185be, 0x550c7dc3, 0x72be5d74, 0x80deb1fe, 0x9bdc06a7, 0xc19bf174,
    0xe49b69c1, 0xefbe4786, 0x0fc19dc6, 0x240ca1cc, 0x2de92c6f, 0x4a7484aa, 0x5cb0a9dc, 0x76f988da,
    0x983e5152, 0xa831c66d, 0xb00327c8, 0xbf597fc7, 0xc6e00bf3, 0xd5a79147, 0x06ca6351, 0x14292967,
    0x27b70a85, 0x2e1b2138, 0x4d2c6dfc, 0x53380d13, 0x650a7354, 0x766a0abb, 0x81c2c92e, 0x92722c85,
    0xa2bfe8a1, 0xa81a664b, 0xc24b8b70, 0xc76c51a3, 0xd192e819, 0xd6990624, 0xf40e3585, 0x106aa070,
    0x19a4c116, 0x1e376c08, 0x2748774c, 0x34b0bcb5, 0x391c0cb3, 0x4ed8aa4a, 0x5b9cca4f, 0x682e6ff3,
    0x748f82ee, 0x78a5636f, 0x84c87814, 0x8cc70208, 0x90befffa, 0xa4506ceb, 0xbef9a3f7, 0xc67178f2
  ];

  function utf8Bytes(str) {
    var bytes = [];
    var s = unescape(encodeURIComponent(str));
    for (var i = 0; i < s.length; i += 1) bytes.push(s.charCodeAt(i) & 0xff);
    return bytes;
  }

  function sha256Hex(input) {
    var bytes = utf8Bytes(String(input));
    var bitLen = bytes.length * 8;
    bytes.push(0x80);
    while (bytes.length % 64 !== 56) bytes.push(0);
    for (var i = 7; i >= 0; i -= 1) bytes.push((bitLen / Math.pow(2, i * 8)) & 0xff);

    var h = [0x6a09e667, 0xbb67ae85, 0x3c6ef372, 0xa54ff53a, 0x510e527f, 0x9b05688c, 0x1f83d9ab, 0x5be0cd19];
    var w = new Array(64);
    var rotr = function (x, n) { return (x >>> n) | (x << (32 - n)); };

    for (var off = 0; off < bytes.length; off += 64) {
      for (var t = 0; t < 16; t += 1) {
        w[t] = (bytes[off + t * 4] << 24) | (bytes[off + t * 4 + 1] << 16) | (bytes[off + t * 4 + 2] << 8) | bytes[off + t * 4 + 3];
      }
      for (t = 16; t < 64; t += 1) {
        var s0 = rotr(w[t - 15], 7) ^ rotr(w[t - 15], 18) ^ (w[t - 15] >>> 3);
        var s1 = rotr(w[t - 2], 17) ^ rotr(w[t - 2], 19) ^ (w[t - 2] >>> 10);
        w[t] = (w[t - 16] + s0 + w[t - 7] + s1) | 0;
      }
      var a = h[0], b = h[1], c = h[2], d = h[3], e = h[4], f = h[5], g = h[6], k = h[7];
      for (t = 0; t < 64; t += 1) {
        var S1 = rotr(e, 6) ^ rotr(e, 11) ^ rotr(e, 25);
        var ch = (e & f) ^ (~e & g);
        var t1 = (k + S1 + ch + K[t] + w[t]) | 0;
        var S0 = rotr(a, 2) ^ rotr(a, 13) ^ rotr(a, 22);
        var maj = (a & b) ^ (a & c) ^ (b & c);
        var t2 = (S0 + maj) | 0;
        k = g; g = f; f = e; e = (d + t1) | 0;
        d = c; c = b; b = a; a = (t1 + t2) | 0;
      }
      h[0] = (h[0] + a) | 0; h[1] = (h[1] + b) | 0; h[2] = (h[2] + c) | 0; h[3] = (h[3] + d) | 0;
      h[4] = (h[4] + e) | 0; h[5] = (h[5] + f) | 0; h[6] = (h[6] + g) | 0; h[7] = (h[7] + k) | 0;
    }

    return h.map(function (x) { return ('00000000' + (x >>> 0).toString(16)).slice(-8); }).join('');
  }

  // ---------------- 随机与编码 ----------------

  var B64URL = 'ABCDEFGHIJKLMNOPQRSTUVWXYZabcdefghijklmnopqrstuvwxyz0123456789-_';

  function randomBytes(n) {
    var out = [];
    var i;
    if (window.crypto && window.crypto.getRandomValues) {
      var buf = new Uint8Array(n);
      window.crypto.getRandomValues(buf);
      for (i = 0; i < n; i += 1) out.push(buf[i]);
      return out;
    }
    for (i = 0; i < n; i += 1) out.push(Math.floor(Math.random() * 256));
    return out;
  }

  function base64url(bytes) {
    var out = '';
    var i;
    for (i = 0; i + 2 < bytes.length; i += 3) {
      out += B64URL.charAt(bytes[i] >> 2);
      out += B64URL.charAt(((bytes[i] & 3) << 4) | (bytes[i + 1] >> 4));
      out += B64URL.charAt(((bytes[i + 1] & 15) << 2) | (bytes[i + 2] >> 6));
      out += B64URL.charAt(bytes[i + 2] & 63);
    }
    if (i + 1 === bytes.length) {
      out += B64URL.charAt(bytes[i] >> 2);
      out += B64URL.charAt((bytes[i] & 3) << 4);
    } else if (i + 2 === bytes.length) {
      out += B64URL.charAt(bytes[i] >> 2);
      out += B64URL.charAt(((bytes[i] & 3) << 4) | (bytes[i + 1] >> 4));
      out += B64URL.charAt((bytes[i + 1] & 15) << 2);
    }
    return out;
  }

  function newToken() {
    return 'nf_' + base64url(randomBytes(32));
  }

  // ---------------- 设备与账号 ----------------

  function deviceName() {
    var ua = navigator.userAgent || '';
    if (/iPhone|iPad|iPod/i.test(ua)) return 'iPhone';
    if (/HarmonyOS|OpenHarmony/i.test(ua)) return 'HarmonyOS';
    if (/Android/i.test(ua)) return 'Android';
    return 'mobile';
  }

  function currentAccount() {
    var session = (NF.store && NF.store.state && NF.store.state.session) || null;
    var email = String((session && session.email) || '').trim();
    if (email && email.indexOf('@') > 0) return email;
    var name = String((session && session.name) || '').trim();
    if (name) return name + '@local';
    return '';
  }

  function deriveAiId(account) {
    var key = String(account || '').toLowerCase();
    if (!key) return '';
    return 'ai_' + sha256Hex(key + '|novaforge-ai').slice(0, 16);
  }


  // ---------------- 存储 ----------------

  var DEFAULT_SERVER = 'https://novaforge-mcp.novaforge-mcp.workers.dev';

  function normalizeServer(url) {
    var v = String(url || '').trim();
    if (!v) return DEFAULT_SERVER;
    if (!/^https?:\/\//i.test(v)) v = 'https://' + v;
    v = v.replace(/\/+$/, '').replace(/\/mcp$/i, '');
    return v.replace(/\/+$/, '');
  }

  function emptyCfg(extra) {
    var base = {
      account: '', aiId: '', token: '', device: deviceName(), deviceId: '',
      serverUrl: DEFAULT_SERVER, issuedAt: '', expiresAt: 0, binding: '', error: ''
    };
    var k;
    for (k in extra || {}) {
      if (Object.prototype.hasOwnProperty.call(extra, k)) base[k] = extra[k];
    }
    return base;
  }

  function read() {
    var raw = NF.storage.getJSON(KEY, null);
    if (!raw || typeof raw !== 'object') return emptyCfg(null);
    return {
      account: raw.account || '',
      aiId: raw.aiId || '',
      token: raw.token || '',
      device: raw.device || deviceName(),
      deviceId: raw.deviceId || '',
      serverUrl: raw.serverUrl || DEFAULT_SERVER,
      issuedAt: raw.issuedAt || '',
      expiresAt: Number(raw.expiresAt || 0),
      binding: raw.binding || '',
      error: ''
    };
  }

  function write(cfg) {
    NF.storage.set(KEY, JSON.stringify(cfg));
  }

  // ---------------- 换取签名 ----------------

  function randomDeviceId() {
    return sha256Hex(deviceName() + '|' + String(Math.random()) + '|' + String(Date.now())).slice(0, 16);
  }

  function postJson(url, body, token) {
    var headers = { 'Content-Type': 'application/json' };
    if (token) headers.Authorization = 'Bearer ' + token;
    return fetch(url, {
      method: 'POST',
      headers: headers,
      body: JSON.stringify(body || {})
    }).then(function (res) {
      return res.text().then(function (text) {
        var data = null;
        try { data = text ? JSON.parse(text) : null; } catch (e) { data = null; }
        if (!res.ok || !data || !data.ok) {
          throw new Error((data && (data.message || data.error)) || ('HTTP ' + res.status));
        }
        return data;
      });
    });
  }

  /** 读本机缓存的令牌（同步，界面渲染用）；没有则返回带 error 的空配置 */
  function access() {
    var stored = read();
    var account = currentAccount();
    if (!account) {
      return emptyCfg({ serverUrl: stored.serverUrl, deviceId: stored.deviceId, error: '请先登录账号，令牌挂在邮箱账号下面' });
    }
    if (!stored.token || stored.account !== account) {
      return emptyCfg({
        account: account, aiId: deriveAiId(account),
        serverUrl: stored.serverUrl, deviceId: stored.deviceId,
        error: '还没有这个账号的令牌，点「创建令牌」向云端换取'
      });
    }
    if (stored.expiresAt && stored.expiresAt <= Date.now()) {
      return emptyCfg({
        account: account, aiId: stored.aiId || deriveAiId(account),
        serverUrl: stored.serverUrl, deviceId: stored.deviceId,
        error: '令牌已过期，点「重置令牌」重新换取'
      });
    }
    return stored;
  }

  /** 向云端实例换取签名并保存 */
  function create() {
    var account = currentAccount();
    if (!account) return Promise.reject(new Error('请先登录账号，令牌挂在邮箱账号下面'));
    var stored = read();
    var server = normalizeServer(stored.serverUrl);
    var deviceId = stored.deviceId || randomDeviceId();
    return postJson(server + '/v1/ai/sign', {
      email: account,
      aiId: deriveAiId(account),
      deviceId: deviceId,
      deviceName: deviceName()
    }).then(function (data) {
      var cfg = {
        account: account,
        aiId: data.aiId || deriveAiId(account),
        token: String(data.token || ''),
        device: deviceName(),
        deviceId: deviceId,
        serverUrl: server,
        issuedAt: new Date().toISOString(),
        expiresAt: Number(data.expiresAt || 0),
        binding: String(data.binding || 'stateless'),
        error: ''
      };
      write(cfg);
      return cfg;
    });
  }

  /** 重置令牌：向云端重新换一份签名，AI 身份不变 */
  function rotate() {
    var stored = read();
    write(emptyCfg({
      account: '', device: stored.device || deviceName(), deviceId: stored.deviceId || '',
      serverUrl: stored.serverUrl
    }));
    return create();
  }

  /** 吊销：通知云端把该 AI 身份下的令牌全部作废，并清空本机令牌 */
  function revoke() {
    var stored = read();
    var token = stored.token;
    var server = normalizeServer(stored.serverUrl);
    var done = token
      ? postJson(server + '/v1/ai/revoke', {}, token).then(function () { return true; }, function () { return false; })
      : Promise.resolve(false);
    return done.then(function (ok) {
      write(emptyCfg({ device: deviceName(), deviceId: stored.deviceId || '', serverUrl: server }));
      return ok;
    });
  }

  function setServerUrl(url) {
    var stored = read();
    write(emptyCfg({ device: stored.device || deviceName(), deviceId: stored.deviceId || '', serverUrl: normalizeServer(url) }));
    return read();
  }

  function maskToken(token) {
    if (!token) return '';
    if (token.length <= 14) return token.slice(0, 4) + '****';
    return token.slice(0, 8) + '********' + token.slice(-4);
  }

  function clientConfig(acc) {
    var base = normalizeServer(acc && acc.serverUrl);
    return JSON.stringify(
      {
        mcpServers: {
          novaforge: {
            url: base + '/mcp',
            headers: { Authorization: 'Bearer ' + ((acc && acc.token) || '<软件内获取的令牌>') }
          }
        }
      },
      null, 2
    );
  }

  NF.mcp = {
    read: read,
    access: access,
    create: create,
    rotate: rotate,
    revoke: revoke,
    setServerUrl: setServerUrl,
    maskToken: maskToken,
    clientConfig: clientConfig,
    deviceName: deviceName,
    normalizeServer: normalizeServer,
    deriveAiId: deriveAiId,
    currentAccount: currentAccount
  };
})(window.NF);
