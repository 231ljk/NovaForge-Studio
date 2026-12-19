/* NovaForge 软件版 · 我的
 * 与小程序版 pages/me 对齐，差别只在身份：微信账号 → GitHub / Gitee / 邮箱。
 * 这里承担「登录后再绑定家庭」的入口——登录不再被 HA 地址卡住。
 *
 * 家庭连接支持三种方式（自动判断优先级：云中转 > 电脑网关 > 直连）：
 *   1. 直连 HA          ：手机直接访问 HA 地址 + Long-Lived Token
 *   2. 电脑网关代理      ：手机访问 NovaForge Studio 网关 + Studio 代理到 HA
 *   3. 云中转 Relay      ：手机访问云中继服务器 + 在线 Edge 节点代理到 HA
 */
window.NF = window.NF || {};

(function (NF) {
  'use strict';

  var fmt = NF.fmt;
  var PROVIDER_LABEL = { github: 'GitHub 账号', gitee: 'Gitee 账号', email: '邮箱账号', demo: '演示模式' };
  var VERSION = '1.2.0';

  var ui = {
    connectionMode: 'direct',   // 'direct' | 'gateway' | 'relay'
    haUrl: '',                  // 直连 HA 地址 / 网关代理模式下的 HA 地址
    haToken: '',                // HA Long-Lived Access Token（用户粘的 JWT）
    gatewayUrl: '',             // 电脑网关地址
    relayUrl: '',               // 云中转服务器地址
    connecting: false,
    connectStatus: '',
    themeMode: 'auto',
    tencentList: [],
    tencentLoaded: false,
    meetingSubject: '',
    meetingCreating: false,
    meetings: [],
    meetingsLoaded: false
  };

  function providerText(session) {
    var provider = (session && session.provider) || 'email';
    var label = PROVIDER_LABEL[provider] || '账号';
    var id = (session && (session.email || session.login)) || '';
    if (session && session.demo) return '演示模式';
    return id ? label + ' · ' + NF.account.mask(id) : label;
  }

  function counts() {
    var data = NF.store.state.data || {};
    return {
      device: (data.entities || []).length,
      scene: (data.scenes || []).length,
      automation: (data.automations || []).length
    };
  }

  function connectionLabel() {
    var state = NF.store.state;
    if (state.session && state.session.demo) return '演示家庭';
    if (!NF.store.isConnected()) return '待连接';
    return state.refreshing ? '同步中' : '已连接';
  }

  function renderConnectionForm() {
    // 连接模式切换选项卡
    var tabs = [
      { key: 'direct', label: '直连 HA', hint: '手机直接访问 HA' },
      { key: 'gateway', label: '电脑网关', hint: 'NovaForge Studio 代理' },
      { key: 'relay', label: '云中转', hint: '经中继服务器代理' }
    ];
    var tabsHtml = tabs.map(function (t) {
      var active = ui.connectionMode === t.key ? ' connection-tab-active' : '';
      return '<div class="connection-tab' + active + '" data-connect-mode="' + t.key + '">' +
        '<span class="connection-tab-label">' + t.label + '</span>' +
        '<span class="connection-tab-hint">' + t.hint + '</span>' +
        '</div>';
    }).join('');

    // 每种模式的表单
    var formHtml = '';
    if (ui.connectionMode === 'direct') {
      formHtml = '' +
        '<label class="connect-field">' +
          '<span>Home Assistant 地址</span>' +
          '<input class="field" id="me-ha-url" placeholder="http://192.168.1.10:8123" value="' + NF.esc(ui.haUrl) + '" />' +
        '</label>' +
        '<label class="connect-field">' +
          '<span>Long-Lived Access Token</span>' +
          '<input class="field" id="me-ha-token" type="password" placeholder="HA 设置 → 安全 → 长期访问令牌" value="' + NF.esc(ui.haToken) + '" />' +
        '</label>' +
        '<p class="muted small">直接粘贴从 HA 设置里生成的长期令牌（可以是你那枚 JWT）。</p>';
    } else if (ui.connectionMode === 'gateway') {
      formHtml = '' +
        '<label class="connect-field">' +
          '<span>NovaForge Studio 网关地址</span>' +
          '<input class="field" id="me-gateway-url" placeholder="http://192.168.1.20:18700" value="' + NF.esc(ui.gatewayUrl) + '" />' +
        '</label>' +
        '<label class="connect-field">' +
          '<span>HA 真实地址（电脑能访问到的）</span>' +
          '<input class="field" id="me-ha-url" placeholder="http://127.0.0.1:8123 或 http://公网IP:8123" value="' + NF.esc(ui.haUrl) + '" />' +
        '</label>' +
        '<label class="connect-field">' +
          '<span>HA Long-Lived Access Token</span>' +
          '<input class="field" id="me-ha-token" type="password" placeholder="HA 设置 → 安全 → 长期访问令牌" value="' + NF.esc(ui.haToken) + '" />' +
        '</label>' +
        '<p class="muted small">电脑 NovaForge Studio 开启「云中转 Relay Agent」后，在里面填好 Relay 服务器 + HA 地址。这里只需要填电脑的网关地址。</p>';
    } else if (ui.connectionMode === 'relay') {
      var nodeId = ui.haToken ? NF.ha.decodeJwtIss(ui.haToken) : '';
      var nodeHint = nodeId ? ('nodeId 解析: ' + NF.esc(nodeId)) : '（不填则从 Token 里自动解析）';
      formHtml = '' +
        '<label class="connect-field">' +
          '<span>云中转 Relay 服务器</span>' +
          '<input class="field" id="me-relay-url" placeholder="https://relay.novaforge.app 或 http://你的服务器:8801" value="' + NF.esc(ui.relayUrl) + '" />' +
        '</label>' +
        '<label class="connect-field">' +
          '<span>HA Long-Lived Token（就是你那枚 JWT）</span>' +
          '<input class="field" id="me-ha-token" type="password" placeholder="粘贴从 HA 设置里复制的长期令牌" value="' + NF.esc(ui.haToken) + '" />' +
        '</label>' +
        '<p class="muted small">' + nodeHint + '</p>' +
        '<label class="connect-field">' +
          '<span>电脑网关地址（Relay 找不到 Agent 时的兜底，可选）</span>' +
          '<input class="field" id="me-gateway-url" placeholder="http://电脑IP:18700" value="' + NF.esc(ui.gatewayUrl) + '" />' +
        '</label>';
    }

    return '' +
      '<div class="connection-tabs">' + tabsHtml + '</div>' +
      '<div class="connection-form">' + formHtml + '</div>' +
      '<div class="connect-button" id="me-connect">' + (ui.connecting ? '连接中…' : '连接家庭') + '</div>';
  }

  function renderTheme() {
    var modes = [
      { key: 'auto', label: '跟随系统' },
      { key: 'light', label: '浅色' },
      { key: 'dark', label: '深色' }
    ];
    return modes.map(function (item) {
      var active = ui.themeMode === item.key ? ' theme-option-active' : '';
      return '<div class="theme-option' + active + '" data-theme="' + item.key + '">' + item.label + '</div>';
    }).join('');
  }

  function renderTencent() {
    if (!ui.tencentLoaded) return '<div class="row"><div class="row-main"><span class="row-label">腾讯生态</span>' +
      '<span class="row-desc">连接家庭后自动读取</span></div></div>';
    if (!ui.tencentList.length) return '<div class="row"><div class="row-main"><span class="row-label">腾讯生态</span>' +
      '<span class="row-desc">HA 扩展没有返回服务清单</span></div></div>';
    return ui.tencentList.map(function (item) {
      var value = item.configured ? '已配置' : (item.planned ? '待开放' : '未配置');
      return '' +
        '<div class="row"><div class="row-main">' +
          '<span class="row-label">' + NF.esc(item.label || item.key) + '</span>' +
          '<span class="row-desc">' + NF.esc(item.description || '') + '</span></div>' +
          '<div class="row-value-wrap"><span class="row-value' + (item.configured ? ' tencent-ok' : '') + '">' + value + '</span></div></div>';
    }).join('');
  }

  function renderMeetings() {
    if (!ui.meetingsLoaded) return '';
    if (!ui.meetings.length) return '<div class="meeting-empty">还没有会议</div>';
    return ui.meetings.slice(0, 5).map(function (item) {
      return '<div class="meeting-item" data-meeting="' + NF.esc(item.join_url || '') + '">' +
        '<span class="row-label">' + NF.esc(item.subject || '未命名会议') + '</span>' +
        '<span class="row-desc">' + NF.esc(fmt.timeText(item.start_time)) + (item.code ? ' · ' + NF.esc(item.code) : '') + '</span></div>';
    }).join('');
  }

  function render() {
    var state = NF.store.state;
    var session = state.session || {};
    var connected = NF.store.isConnected();
    var demo = !!session.demo;
    var name = session.name || session.email || session.login || '家庭成员';
    var initial = String(name).trim().charAt(0).toUpperCase() || 'N';
    var stat = counts();
    var statusClass = 'connect-status';
    var statusText = ui.connectStatus || (connected ? '已连接 · ' + NF.ha.connectionLabel() : (demo ? '演示模式无需连接' : '选择连接方式后即可控制设备'));

    return '' +
      '<div class="me">' +
        '<div class="profile">' +
          '<div class="avatar-wrap"><span class="avatar-text">' + NF.esc(initial) + '</span></div>' +
          '<span class="row-label">' + NF.esc(name) + '</span>' +
          '<span class="row-desc">' + NF.esc(providerText(session)) + '</span></div>' +
        '<div class="stats-card">' +
          '<div class="stat-item"><span class="stat-value">' + stat.device + '</span><span class="stat-label">设备</span></div>' +
          '<div class="stat-item"><span class="stat-value">' + stat.scene + '</span><span class="stat-label">场景</span></div>' +
          '<div class="stat-item"><span class="stat-value">' + stat.automation + '</span><span class="stat-label">自动化</span></div>' +
        '</div>' +
        '<div class="group">' +
          '<span class="group-title">家庭连接</span>' +
          '<div class="group-card">' +
            '<div class="row"><div class="row-main"><span class="row-label">连接方式</span>' +
              '<span class="row-desc" id="me-conn-desc">' + NF.esc(connected ? NF.ha.connectionLabel() + ' · ' + (state.haUrl || state.gatewayUrl || (state.relayConfig && state.relayConfig.relayUrl) || '') : '未连接') + '</span></div>' +
              '<div class="row-value-wrap"><span class="row-value">' + NF.esc(connectionLabel()) + '</span></div></div>' +
            (demo ? '' : '<div class="connection-wrap">' + renderConnectionForm() + '</div>') +
            '<div class="' + statusClass + '">' + NF.esc(statusText) + '</div>' +
            (connected && !demo ? '<div class="row" id="me-disconnect"><div class="row-main"><span class="row-label">断开这个家庭</span>' +
              '<span class="row-desc">保留登录，随时可重新连接</span></div><div class="row-value-wrap"><span class="row-arrow">›</span></div></div>' : '') +
          '</div>' +
        '</div>' +
        '<div class="group">' +
          '<span class="group-title">外观</span>' +
          '<div class="group-card appearance-card"><div class="theme-options">' + renderTheme() + '</div></div>' +
        '</div>' +
        '<div class="group">' +
          '<span class="group-title">系统权限</span>' +
          '<div class="group-card">' +
            '<div class="row" data-perm="bluetooth"><div class="row-main"><span class="row-label">蓝牙</span>' +
              '<span class="row-desc">添加 ESP32 / 蓝牙网关设备</span></div>' +
              '<div class="row-value-wrap"><span class="row-value" id="perm-bluetooth">' + (NF.permissions.bluetoothSupported() ? '可用' : '不支持') + '</span></div></div>' +
            '<div class="row" data-perm="wifi"><div class="row-main"><span class="row-label">网络</span>' +
              '<span class="row-desc">局域网扫描与设备发现</span></div>' +
              '<div class="row-value-wrap"><span class="row-value" id="perm-wifi">' + (navigator.onLine === false ? '离线' : '在线') + '</span></div></div>' +
            '<div class="row" data-perm="notification"><div class="row-main"><span class="row-label">系统通知</span>' +
              '<span class="row-desc">设备告警与提醒</span></div>' +
              '<div class="row-value-wrap"><span class="row-value" id="perm-notification">' + (NF.permissions.notificationsConfigured() ? '已设置' : '未开启') + '</span></div></div>' +
          '</div>' +
        '</div>' +
        '<div class="group">' +
          '<span class="group-title">腾讯生态</span>' +
          '<div class="group-card">' + renderTencent() + '</div>' +
        '</div>' +
        (connected && !demo ? '' +
          '<div class="group"><span class="group-title">腾讯会议</span>' +
            '<div class="group-card meeting-card">' +
              '<div class="meeting-form"><input class="meeting-input" id="meeting-subject" placeholder="会议主题" value="' + NF.esc(ui.meetingSubject) + '" />' +
              '<div class="meeting-btn" id="meeting-create">' + (ui.meetingCreating ? '创建中…' : '创建') + '</div></div>' +
              renderMeetings() +
            '</div></div>' : '') +
        '<div class="group"><span class="group-title">关于</span>' +
          '<div class="group-card">' +
            '<div class="row"><div class="row-main"><span class="row-label">版本</span>' +
              '<span class="row-desc">NovaForge 软件版</span></div>' +
              '<div class="row-value-wrap"><span class="row-value">' + VERSION + '</span></div></div>' +
            '<div class="row" data-action="refresh"><div class="row-main"><span class="row-label">刷新家庭数据</span>' +
              '<span class="row-desc">重新读取设备与场景</span></div>' +
              '<div class="row-value-wrap"><span class="row-arrow">›</span></div></div>' +
          '</div></div>' +
        '<div class="logout" id="me-logout">退出登录</div>' +
      '</div>';
  }

  function refreshDom() {
    var host = NF.$('page-host');
    if (!host || NF.app.currentPage() !== 'me') return;
    host.innerHTML = render();
    bind();
  }

  async function loadTencent() {
    if (!NF.store.isConnected()) return;
    try {
      var res = await NF.ha.tencentServices();
      ui.tencentList = Object.keys((res && res.services) || {}).map(function (k) { return Object.assign({ key: k }, res.services[k]); });
      ui.tencentLoaded = true;
    } catch (err) { console.error('[Me] load tencent failed', err); ui.tencentLoaded = true; }
    refreshDom();
  }

  async function loadMeetings() {
    if (!NF.store.isConnected()) return;
    try {
      var res = await NF.ha.listTencentMeetings(1);
      ui.meetings = (res && res.meetings) || [];
      ui.meetingsLoaded = true;
    } catch (err) { console.error('[Me] load meetings failed', err); ui.meetingsLoaded = true; }
    refreshDom();
  }

  /** 连接家庭：根据 connectionMode 走不同流程 */
  async function connect() {
    if (ui.connecting) return;
    var mode = ui.connectionMode;
    var token = ui.haToken.trim();
    var session = NF.store.state.session || {};

    ui.connecting = true;
    ui.connectStatus = '正在连接…';
    refreshDom();

    try {
      // —— 先把配置推给 ha.js ——
      NF.ha.configure({ token: token }); // 所有模式都要 HA Token
      NF.store.saveGateway(''); // 清掉旧配置
      NF.store.clearRelay();

      if (mode === 'direct') {
        var url = fmt.normalizeUrl(ui.haUrl);
        if (!url) throw new Error('请填写 Home Assistant 地址');
        if (!token) throw new Error('请粘贴 HA Long-Lived Access Token');
        NF.store.signIn(Object.assign({}, session, { token: token, pending: false }), url);

      } else if (mode === 'gateway') {
        var gwUrl = fmt.normalizeUrl(ui.gatewayUrl);
        var haUrl = fmt.normalizeUrl(ui.haUrl);
        if (!gwUrl) throw new Error('请填写电脑 NovaForge Studio 网关地址');
        if (!haUrl) throw new Error('请填写 HA 真实地址');
        if (!token) throw new Error('请粘贴 HA Long-Lived Access Token');
        NF.ha.configureGateway({ gatewayUrl: gwUrl });
        NF.store.saveGateway(gwUrl);
        NF.store.signIn(Object.assign({}, session, { token: token, pending: false }), haUrl);

      } else if (mode === 'relay') {
        var relayUrl = fmt.normalizeUrl(ui.relayUrl);
        if (!relayUrl) throw new Error('请填写云中转 Relay 服务器地址');
        if (!token) throw new Error('请粘贴 HA Long-Lived Access Token（那枚 JWT）');
        var nodeId = NF.ha.decodeJwtIss(token);
        if (!nodeId) throw new Error('无法从 JWT 里解析出 nodeId，请检查令牌是否完整');
        NF.ha.configureRelay({ relayUrl: relayUrl, haToken: token, nodeId: nodeId });
        NF.store.saveRelay({ relayUrl: relayUrl, haToken: token, nodeId: nodeId });
        // Relay 模式下，如果填了网关地址，存起来做兜底
        if (ui.gatewayUrl) NF.store.saveGateway(fmt.normalizeUrl(ui.gatewayUrl));
        NF.store.signIn(Object.assign({}, session, { token: token, pending: false }), 'relay://' + nodeId);
      }

      ui.connecting = false;
      ui.connectStatus = '家庭已连接（' + NF.ha.connectionLabel() + '）';
      refreshDom();
      NF.toast('家庭已连接 · ' + NF.ha.connectionLabel());
      loadTencent();
      loadMeetings();
    } catch (err) {
      console.error('[Me] connect failed', err);
      ui.connecting = false;
      ui.connectStatus = (err && err.message) || '连接失败';
      refreshDom();
    }
  }

  async function disconnect() {
    var answer = await NF.confirm('断开家庭', '会清除本地连接配置，之后仍可用当前账号重新连接。');
    if (!answer || !answer.confirm) return;
    NF.store.clearGateway();
    NF.store.clearRelay();
    var session = Object.assign({}, NF.store.state.session || {}, { pending: true, token: '' });
    NF.store.signIn(session, '');
    ui.connectStatus = '已断开，可随时重新连接';
    refreshDom();
    NF.toast('已断开家庭');
  }

  async function createMeeting() {
    var subject = String(ui.meetingSubject || '').trim();
    if (!subject) { NF.toast('请先填写会议主题'); return; }
    if (ui.meetingCreating) return;
    ui.meetingCreating = true;
    refreshDom();
    try {
      var res = await NF.ha.createTencentMeeting({ subject: subject });
      ui.meetingCreating = false;
      ui.meetingSubject = '';
      if (res && res.ok) { NF.toast('会议已创建'); if (res.meeting && res.meeting.join_url) NF.copy(res.meeting.join_url); loadMeetings(); }
      else { NF.toast((res && res.error) || '创建失败', 2600); refreshDom(); }
    } catch (err) { ui.meetingCreating = false; NF.toast((err && err.message) || '创建失败', 2600); refreshDom(); }
  }

  function bind() {
    var host = NF.$('page-host');
    if (!host) return;

    // 连接模式切换
    host.querySelectorAll('[data-connect-mode]').forEach(function (el) {
      el.addEventListener('click', function () {
        ui.connectionMode = el.dataset.connectMode || 'direct';
        refreshDom();
      });
    });

    // 表单输入
    var urlInput = NF.$('me-ha-url');
    if (urlInput) urlInput.addEventListener('input', function () { ui.haUrl = urlInput.value; });
    var tokenInput = NF.$('me-ha-token');
    if (tokenInput) tokenInput.addEventListener('input', function () { ui.haToken = tokenInput.value; });
    var gwInput = NF.$('me-gateway-url');
    if (gwInput) gwInput.addEventListener('input', function () { ui.gatewayUrl = gwInput.value; });
    var relayInput = NF.$('me-relay-url');
    if (relayInput) relayInput.addEventListener('input', function () { ui.relayUrl = relayInput.value; });

    var connectBtn = NF.$('me-connect');
    if (connectBtn) connectBtn.addEventListener('click', connect);

    var disconnectRow = NF.$('me-disconnect');
    if (disconnectRow) disconnectRow.addEventListener('click', disconnect);

    host.querySelectorAll('[data-theme]').forEach(function (el) {
      el.addEventListener('click', function () { ui.themeMode = el.dataset.theme; NF.theme.setMode(ui.themeMode); refreshDom(); });
    });

    host.querySelectorAll('[data-perm]').forEach(function (el) {
      el.addEventListener('click', async function () {
        var kind = el.dataset.perm;
        if (kind === 'bluetooth') { var ok = await NF.permissions.requestBluetooth(); NF.toast(ok ? '蓝牙可用' : '当前环境不支持蓝牙'); }
        else if (kind === 'wifi') { var online = await NF.permissions.wifiState(); NF.toast(online ? '网络在线' : '当前处于离线'); }
        else { var granted = await NF.permissions.requestNotifications(); NF.toast(granted ? '通知已开启' : '未能开启通知'); }
        refreshDom();
      });
    });

    var meetingCreate = NF.$('meeting-create');
    if (meetingCreate) meetingCreate.addEventListener('click', createMeeting);
    var meetingInput = NF.$('meeting-subject');
    if (meetingInput) meetingInput.addEventListener('input', function () { ui.meetingSubject = meetingInput.value; });
    host.querySelectorAll('[data-meeting]').forEach(function (el) {
      el.addEventListener('click', function () { var url = el.dataset.meeting; if (url) NF.copy(url).then(function () { NF.toast('入会链接已复制'); }); });
    });

    var refreshRow = host.querySelector('[data-action="refresh"]');
    if (refreshRow) refreshRow.addEventListener('click', async function () {
      if (!NF.store.isConnected()) { NF.toast('还没有连接家庭'); return; }
      NF.showLoading('正在同步'); var error = await NF.store.refresh(); NF.hideLoading();
      NF.toast(error || '已同步'); refreshDom();
    });

    var logout = NF.$('me-logout');
    if (logout) logout.addEventListener('click', async function () {
      var answer = await NF.confirm('退出登录', '退出后需要重新登录才能控制家庭设备。');
      if (!answer || !answer.confirm) return;
      NF.store.signOut();
      NF.app.relaunch('login');
    });
  }

  NF.pages = NF.pages || {};
  NF.pages.me = {
    render: render,
    bind: bind,
    onShow: function () {
      var state = NF.store.state;
      var session = state.session || {};
      // 从 store 回填 UI
      if (state.haUrl && state.haUrl.indexOf('demo://') !== 0 && state.haUrl.indexOf('relay://') !== 0) ui.haUrl = state.haUrl;
      else ui.haUrl = '';
      ui.gatewayUrl = state.gatewayUrl || '';
      if (state.relayConfig) {
        ui.relayUrl = state.relayConfig.relayUrl || '';
        ui.connectionMode = 'relay';
      } else if (state.gatewayUrl) {
        ui.connectionMode = 'gateway';
      } else {
        ui.connectionMode = 'direct';
      }
      if (session && session.token && !session.demo && !session.pending) ui.haToken = session.token;
      else ui.haToken = '';
      ui.themeMode = NF.theme.currentMode();
      if (NF.store.isConnected() && !session.demo) { loadTencent(); loadMeetings(); }
      refreshDom();
    },
    refreshDom: refreshDom
  };
}(window.NF));
