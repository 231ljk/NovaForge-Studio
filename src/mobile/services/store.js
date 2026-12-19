/* NovaForge 软件版 · 会话与数据仓库
 * 关键行为：
 *  - 登录不再被 HA 地址阻断：没有地址时以 pending 会话进入 App，先能用界面，控设备时再引导连接；
 *  - 有地址且已有 token 才视为「已连接」，refresh 才会真正拉数据；
 *  - 支持三种连接方式：直连、电脑网关代理、云中转 Relay。配置会持久化到 localStorage。
 */
window.NF = window.NF || {};

(function (NF) {
  'use strict';

  var HA_KEY = 'nf-ha-url';
  var TOKEN_KEY = 'nf-ha-token';
  var GATEWAY_KEY = 'nf-gateway-url';
  var RELAY_KEY = 'nf-relay-config';
  var SESSION_KEY = 'nf-session';

  var state = {
    session: null,
    haUrl: '',         // 直连模式的 HA 地址
    gatewayUrl: '',    // 电脑网关地址（中转模式）
    relayConfig: null, // 云中转配置 { relayUrl, haToken, nodeId }
    data: null,
    ready: false,
    refreshing: false
  };

  var listeners = [];

  /** 只有 demo 会话，或（非 pending 且已配置连接 且 有 token）才算可连接 */
  function canConnect(session) {
    if (!session) return false;
    if (session.demo) return true;
    if (session.pending) return false;

    // 任何连接方式 + token 即可
    var hasConnection =
      (state.haUrl && state.haUrl.trim()) ||
      (state.gatewayUrl && state.gatewayUrl.trim()) ||
      (state.relayConfig && state.relayConfig.relayUrl);

    return !!(hasConnection && session.token);
  }

  function isConnected() {
    return canConnect(state.session);
  }

  function emit() {
    listeners.slice().forEach(function (fn) {
      try { fn(state); } catch (err) { console.error('[Store] listener failed', err); }
    });
  }

  function subscribe(fn) {
    listeners.push(fn);
    return function () { var i = listeners.indexOf(fn); if (i >= 0) listeners.splice(i, 1); };
  }

  function saveGateway(url) {
    var clean = (url || '').trim().replace(/\/+$/, '');
    state.gatewayUrl = clean;
    NF.storage.set(GATEWAY_KEY, clean);
    if (clean) {
      NF.ha.configureGateway({ gatewayUrl: clean });
      // 清空 relay（互斥）
      clearRelay();
    } else {
      NF.ha.configureGateway({ gatewayUrl: '' });
    }
    emit();
  }

  function saveRelay(cfg) {
    if (!cfg || !cfg.relayUrl) { clearRelay(); return; }
    state.relayConfig = {
      relayUrl: String(cfg.relayUrl || '').trim().replace(/\/+$/, ''),
      haToken: String(cfg.haToken || '').trim(),
      nodeId: String(cfg.nodeId || '').trim()
    };
    NF.storage.set(RELAY_KEY, JSON.stringify(state.relayConfig));
    NF.ha.configureRelay({ relayUrl: state.relayConfig.relayUrl, haToken: state.relayConfig.haToken, nodeId: state.relayConfig.nodeId });
    // 清空 gateway（互斥）
    state.gatewayUrl = '';
    NF.storage.remove(GATEWAY_KEY);
    NF.ha.configureGateway({ gatewayUrl: '' });
    emit();
  }

  function clearRelay() {
    state.relayConfig = null;
    NF.storage.remove(RELAY_KEY);
    NF.ha.configureRelay({ relayUrl: '', haToken: '', nodeId: '' });
    emit();
  }

  function clearGateway() {
    state.gatewayUrl = '';
    NF.storage.remove(GATEWAY_KEY);
    NF.ha.configureGateway({ gatewayUrl: '' });
    emit();
  }

  function init() {
    if (state.ready) return;

    var session = NF.storage.getJSON(SESSION_KEY, null);

    // 三种连接方式配置
    var haUrl = NF.storage.get(HA_KEY, '') || '';
    var token = NF.storage.get(TOKEN_KEY, '') || '';
    var gatewayUrl = NF.storage.get(GATEWAY_KEY, '') || '';
    var relayConfig = NF.storage.getJSON(RELAY_KEY, null);

    // 推给 ha.js
    NF.ha.configure({ haUrl: haUrl, token: token, demo: !!(session && session.demo) });
    if (gatewayUrl) NF.ha.configureGateway({ gatewayUrl: gatewayUrl });
    if (relayConfig && relayConfig.relayUrl) {
      NF.ha.configureRelay({ relayUrl: relayConfig.relayUrl, haToken: relayConfig.haToken, nodeId: relayConfig.nodeId });
    }

    state.session = session || null;
    state.haUrl = haUrl;
    state.gatewayUrl = gatewayUrl;
    state.relayConfig = relayConfig;
    state.ready = true;
    emit();

    if (canConnect(session)) {
      refresh().catch(function (err) { console.error('[Store] boot refresh failed', err); });
    }
  }

  function signIn(session, haUrl) {
    var url = haUrl || '';
    NF.storage.set(SESSION_KEY, JSON.stringify(session));
    if (url) {
      state.haUrl = url;
      NF.storage.set(HA_KEY, url);
    }
    if (session && session.token) {
      NF.storage.set(TOKEN_KEY, session.token);
    }

    NF.ha.configure({ haUrl: url || state.haUrl, token: session && session.token || '', demo: session && session.demo || false });
    state.session = session;
    state.data = null;
    emit();

    if (canConnect(session)) {
      refresh().catch(function (err) { console.error('[Store] refresh after login failed', err); });
    }
  }

  /** 绑定 HA 连接：token 是 HA Long-Lived Token 或 NovaForge 扩展会话 token */
  function bindHa(token, haUrl, extra) {
    var session = Object.assign({}, state.session || {}, extra || {}, {
      token: token,
      pending: false
    });
    signIn(session, haUrl);
    return session;
  }

  function signOut() {
    if (isConnected()) {
      NF.ha.logoutRemote().catch(function () { return undefined; });
    }
    NF.storage.remove(SESSION_KEY);
    NF.storage.remove(TOKEN_KEY);
    NF.ha.configure({ haUrl: state.haUrl, token: '', demo: false });
    state.session = null;
    state.data = null;
    emit();
  }

  function demoSignIn() {
    signIn(
      { token: 'demo', email: 'demo@novaforge', name: '演示用户', provider: 'demo', demo: true },
      'demo://home-assistant'
    );
  }

  async function refresh() {
    if (!state.session) return undefined;
    if (!isConnected()) return '请先连接家庭';

    state.refreshing = true;
    emit();
    try {
      var res = await NF.ha.bootstrap();
      if (!res || !res.ok) throw new Error('读取 HA 数据失败');
      state.data = res;
      state.refreshing = false;
      emit();
      return undefined;
    } catch (err) {
      console.error('[Store] refresh failed', err);
      state.refreshing = false;
      emit();
      if (err && err.status === 401) {
        signOut();
        if (NF.app) NF.app.relaunch('login', { expired: '1' });
        return '登录已失效，请重新登录';
      }
      return err && err.message ? err.message : String(err);
    }
  }

  function ensureSession() {
    if (!state.ready) return true;
    if (!state.session) {
      if (NF.app) NF.app.relaunch('login');
      return false;
    }
    return true;
  }

  NF.store = {
    state: state,
    HA_KEY: HA_KEY,
    TOKEN_KEY: TOKEN_KEY,
    GATEWAY_KEY: GATEWAY_KEY,
    RELAY_KEY: RELAY_KEY,
    SESSION_KEY: SESSION_KEY,
    init: init,
    subscribe: subscribe,
    signIn: signIn,
    bindHa: bindHa,
    signOut: signOut,
    demoSignIn: demoSignIn,
    refresh: refresh,
    ensureSession: ensureSession,
    isConnected: isConnected,
    // 中转配置管理
    saveGateway: saveGateway,
    clearGateway: clearGateway,
    saveRelay: saveRelay,
    clearRelay: clearRelay
  };
}(window.NF));
