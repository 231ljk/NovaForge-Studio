/* NovaForge 设备助手 - popup 逻辑
 * 兼容 Chrome / Edge / 小米浏览器（Chromium 内核，Manifest V3）
 */
'use strict';

var CLOUD_ENDPOINT = 'https://very-squid-d5gwcdki10d56d962-1454056908.ap-shanghai.app.tcloudbase.com/login';
var CONSOLE_URL = 'https://231ljk.github.io/NovaForge-Studio/';
var CONCURRENCY = 32;
var PROBE_TIMEOUT = 1500;
var K_CLOUD = 'nf_cloud_session';
var K_TOKENS = 'nf_device_tokens';
var K_PREFIX = 'nf_scan_prefix';

function $(id) { return document.getElementById(id); }

var store = {
  get: function (key) {
    if (typeof chrome !== 'undefined' && chrome.storage && chrome.storage.local) {
      return new Promise(function (resolve) {
        chrome.storage.local.get(key, function (obj) { resolve(obj ? obj[key] : undefined); });
      });
    }
    try { return Promise.resolve(JSON.parse(localStorage.getItem(key) || 'null')); }
    catch (e) { return Promise.resolve(null); }
  },
  set: function (key, value) {
    if (typeof chrome !== 'undefined' && chrome.storage && chrome.storage.local) {
      return new Promise(function (resolve) {
        var patch = {};
        patch[key] = value;
        chrome.storage.local.set(patch, function () { resolve(); });
      });
    }
    try { localStorage.setItem(key, JSON.stringify(value)); } catch (e) {}
    return Promise.resolve();
  }
};

function fetchJson(url, options, timeout) {
  var ctrl = typeof AbortController !== 'undefined' ? new AbortController() : null;
  var opt = Object.assign({ cache: 'no-store' }, options || {});
  if (ctrl) opt.signal = ctrl.signal;
  var timer = setTimeout(function () { if (ctrl) ctrl.abort(); }, timeout || PROBE_TIMEOUT);
  return fetch(url, opt).then(function (res) {
    clearTimeout(timer);
    if (!res.ok) throw new Error('HTTP ' + res.status);
    return res.text();
  }, function (err) {
    clearTimeout(timer);
    throw err;
  }).then(function (text) {
    return JSON.parse(text);
  });
}

function postCloud(payload) {
  return fetchJson(CLOUD_ENDPOINT, {
    method: 'POST',
    headers: { 'Content-Type': 'application/json' },
    body: JSON.stringify(payload)
  }, 20000);
}

function initTabs() {
  var tabs = document.querySelectorAll('.tab');
  Array.prototype.forEach.call(tabs, function (tab) {
    tab.addEventListener('click', function () {
      var target = tab.getAttribute('data-panel');
      Array.prototype.forEach.call(tabs, function (t) {
        var on = t === tab;
        t.classList.toggle('active', on);
        t.setAttribute('aria-selected', on ? 'true' : 'false');
      });
      Array.prototype.forEach.call(document.querySelectorAll('.panel'), function (pn) {
        pn.classList.toggle('active', pn.id === target);
      });
    });
  });
}

var found = [];
var activeIp = '';
var scanning = false;
var stopFlag = false;

function looksLikeNovaForge(obj) {
  if (!obj || typeof obj !== 'object') return false;
  var marks = ['pins', 'outputs', 'input', 'firmware', 'device', 'uptime'];
  var hit = 0;
  for (var i = 0; i < marks.length; i++) {
    if (Object.prototype.hasOwnProperty.call(obj, marks[i])) hit++;
  }
  return hit >= 2;
}

async function probe(ip) {
  try {
    var obj = await fetchJson('http://' + ip + '/api/state', { method: 'GET' }, PROBE_TIMEOUT);
    if (!looksLikeNovaForge(obj)) return null;
    return { ip: ip, state: obj };
  } catch (e) {
    return null;
  }
}

async function scanWorker(ips, ctx) {
  while (ctx.i < ips.length && !stopFlag) {
    var ip = ips[ctx.i++];
    var hit = await probe(ip);
    if (hit) {
      found.push(hit);
      renderDevices();
    }
    if (ctx.done) ctx.done(ctx.i, ips.length);
  }
}

async function scan() {
  if (scanning) return;
  var input = $('scanPrefix');
  var prefix = ((input && input.value) || '192.168.1').trim().replace(/\.+$/, '');
  if (input) input.value = prefix;
  var btn = $('scanBtn');
  var prog = $('scanProgress');
  var fill = $('scanFill');
  var txt = $('scanText');
  var stopBtn = $('scanStop');
  var range = $('scanRangeText');
  if (range) range.textContent = prefix + '.1 - ' + prefix + '.254';
  found = [];
  activeIp = '';
  renderDevices();
  scanning = true;
  stopFlag = false;
  if (btn) { btn.disabled = true; btn.textContent = '扫描中…'; }
  if (prog) prog.hidden = false;
  if (stopBtn) stopBtn.hidden = false;
  if (fill) fill.style.width = '0%';
  if (txt) txt.textContent = '正在扫描 ' + prefix + '.1-254';
  var ips = [];
  for (var i = 1; i <= 254; i++) ips.push(prefix + '.' + i);
  var ctx = {
    i: 0,
    done: function (done, total) {
      var pct = Math.round(done * 100 / total);
      if (fill) fill.style.width = pct + '%';
      if (txt) txt.textContent = '已扫 ' + done + '/' + total + '，发现 ' + found.length + ' 台';
    }
  };
  var jobs = [];
  for (var w = 0; w < CONCURRENCY; w++) jobs.push(scanWorker(ips, ctx));
  await Promise.all(jobs);
  scanning = false;
  stopFlag = false;
  if (btn) { btn.disabled = false; btn.textContent = '扫描'; }
  if (prog) prog.hidden = true;
  if (stopBtn) stopBtn.hidden = true;
  renderDevices();
}

function renderDevices() {
  var box = $('deviceList');
  var empty = $('deviceEmpty');
  if (!box) return;
  if (found.length === 0) {
    box.hidden = true;
    box.innerHTML = '';
    if (empty) empty.hidden = false;
    return;
  }
  if (empty) empty.hidden = true;
  var html = '';
  for (var i = 0; i < found.length; i++) {
    var d = found[i];
    var st = d.state || {};
    var nm = st.name || st.device || 'NovaForge';
    html += '<button type="button" class="item" data-ip="' + d.ip + '">' +
      '<b>' + nm + '</b><span class="muted">' + d.ip + '</span></button>';
  }
  box.innerHTML = html;
  box.hidden = false;
}

async function selectDevice(ip) {
  activeIp = ip;
  var detail = $('deviceDetail');
  var ipEl = $('deviceIp');
  if (detail) detail.hidden = false;
  if (ipEl) ipEl.value = ip;
  var t = (await store.get(K_TOKENS)) || {};
  var tok = $('ctrlToken');
  if (tok && t[ip]) tok.value = t[ip];
  await refreshState();
}

async function refreshState() {
  if (!activeIp) return null;
  var out = $('deviceJson');
  var msg = $('deviceMsg');
  if (out) out.textContent = '读取中…';
  var r = await probe(activeIp);
  if (!r) {
    if (out) out.textContent = '';
    if (msg) { msg.hidden = false; msg.textContent = '无法连接 ' + activeIp + '，请确认设备在线'; }
    return null;
  }
  if (msg) msg.hidden = true;
  if (out) out.textContent = JSON.stringify(r.state, null, 2);
  return r.state;
}

async function sendCtrl() {
  var msg = $('deviceMsg');
  var err = $('deviceErr');
  if (!activeIp) {
    if (err) { err.hidden = false; err.textContent = '请先扫描并选择设备'; }
    return;
  }
  var pinEl = $('pin');
  var valEl = $('value');
  var tokEl = $('ctrlToken');
  var pin = pinEl ? pinEl.value.trim() : '';
  var val = valEl ? valEl.value : '1';
  var token = tokEl ? tokEl.value.trim() : '';
  if (pin === '') {
    if (err) { err.hidden = false; err.textContent = '请填写引脚号'; }
    return;
  }
  if (token) {
    var map = (await store.get(K_TOKENS)) || {};
    map[activeIp] = token;
    await store.set(K_TOKENS, map);
  }
  if (err) err.hidden = true;
  var headers = { 'Content-Type': 'application/x-www-form-urlencoded' };
  if (token) headers['X-NF-Token'] = token;
  var body = 'pin=' + encodeURIComponent(pin) + '&value=' + encodeURIComponent(val);
  try {
    await fetchJson('http://' + activeIp + '/api/set', { method: 'POST', headers: headers, body: body }, 6000);
    if (msg) { msg.hidden = false; msg.textContent = '已发送：引脚 ' + pin + ' -> ' + val; }
    await refreshState();
  } catch (e) {
    if (err) { err.hidden = false; err.textContent = '控制失败：' + e.message; }
  }
}

function updateCloudUI(sess) {
  var loginBox = $('cloudLoginBox');
  var homeBox = $('cloudHomeBox');
  var logout = $('logoutBtn');
  var emailEl = $('accountEmail');
  var statusEl = $('accountStatus');
  var logged = !!(sess && sess.email && sess.token);
  if (loginBox) loginBox.hidden = logged;
  if (homeBox) homeBox.hidden = !logged;
  if (logout) logout.hidden = !logged;
  if (emailEl && logged) emailEl.textContent = sess.email;
  if (statusEl && logged) statusEl.textContent = '已登录，令牌已保存在本机';
}

async function doLogin() {
  var msg = $('cloudMsg');
  var btn = $('loginBtn');
  var emailEl = $('email');
  var pwdEl = $('password');
  var email = emailEl ? emailEl.value.trim() : '';
  var pwd = pwdEl ? pwdEl.value : '';
  if (!email || !pwd) {
    if (msg) { msg.hidden = false; msg.textContent = '请填写邮箱与密码'; }
    return;
  }
  if (btn) btn.disabled = true;
  if (msg) { msg.hidden = false; msg.textContent = '登录中…'; }
  try {
    var obj = await postCloud({ action: 'email-login', email: email, password: pwd });
    if (!obj || !obj.ok) {
      if (msg) msg.textContent = (obj && obj.message) || '登录失败';
    } else {
      var acc = (obj.data && obj.data.account) || {};
      var sess = { email: email, token: acc.token, tokenTs: acc.tokenTs };
      await store.set(K_CLOUD, sess);
      if (pwdEl) pwdEl.value = '';
      if (msg) msg.hidden = true;
      updateCloudUI(sess);
      await loadHomes();
    }
  } catch (e) {
    if (msg) { msg.hidden = false; msg.textContent = '登录异常：' + e.message; }
  }
  if (btn) btn.disabled = false;
}

async function doLogout() {
  await store.set(K_CLOUD, null);
  var msg = $('cloudMsg');
  if (msg) msg.hidden = true;
  updateCloudUI(null);
  renderHomes([]);
}

async function loadHomes() {
  var sess = await store.get(K_CLOUD);
  var msg = $('homeMsg');
  var box = $('homeList');
  if (!sess || !sess.email) {
    updateCloudUI(null);
    renderHomes([]);
    return;
  }
  updateCloudUI(sess);
  if (box) box.innerHTML = '<div class="muted">加载中…</div>';
  try {
    var obj = await postCloud({ action: 'homes', email: sess.email, token: sess.token, tokenTs: sess.tokenTs });
    if (!obj || !obj.ok) {
      if (box) box.innerHTML = '<div class="muted">' + ((obj && obj.message) || '获取家庭列表失败') + '</div>';
      return;
    }
    renderHomes((obj.data && obj.data.homes) || []);
    if (msg) msg.hidden = true;
  } catch (e) {
    if (box) box.innerHTML = '<div class="muted">网络异常：' + e.message + '</div>';
  }
}

function renderHomes(homes) {
  var box = $('homeList');
  var cnt = $('homesCount');
  if (!box) return;
  var list = homes || [];
  if (cnt) cnt.textContent = list.length ? list.length + ' 个家庭' : '';
  if (list.length === 0) {
    box.innerHTML = '<div class="muted">暂无家庭记录；在 HA 集成中登录同一账号后会自动登记。</div>';
    return;
  }
  var html = '';
  for (var i = 0; i < list.length; i++) {
    var h = list[i] || {};
    var url = h.haUrl || '';
    html += '<div class="item"><b>' + (h.haName || '家庭') + '</b>' +
      '<span class="muted">' + url + '</span>' +
      '<button type="button" class="btn btn-ghost" data-url="' + url + '">打开</button></div>';
  }
  box.innerHTML = html;
}

function bindClick(listId, attr, handler) {
  var el = $(listId);
  if (!el) return;
  el.addEventListener('click', function (ev) {
    var t = ev.target;
    while (t && t !== el && !(t.getAttribute && t.getAttribute(attr))) t = t.parentNode;
    var v = t && t.getAttribute ? t.getAttribute(attr) : null;
    if (v) handler(v);
  });
}

function toggleOps(showCtrl) {
  var state = $('deviceState');
  var ctrl = $('deviceCtrl');
  var bState = $('opState');
  var bCtrl = $('opCtrl');
  if (state) state.hidden = !!showCtrl;
  if (ctrl) ctrl.hidden = !showCtrl;
  if (bState) bState.classList.toggle('active', !showCtrl);
  if (bCtrl) bCtrl.classList.toggle('active', !!showCtrl);
}

function bindAll() {
  initTabs();
  var b = $('scanBtn');
  if (b) b.addEventListener('click', function () { scan(); });
  var st = $('scanStop');
  if (st) st.addEventListener('click', function () { stopFlag = true; });
  var rf = $('refreshState');
  if (rf) rf.addEventListener('click', function () { refreshState(); });
  var sb = $('sendBtn');
  if (sb) sb.addEventListener('click', sendCtrl);
  var lb = $('loginBtn');
  if (lb) lb.addEventListener('click', doLogin);
  var lo1 = $('logoutBtn');
  if (lo1) lo1.addEventListener('click', doLogout);
  var lo2 = $('logoutBtn2');
  if (lo2) lo2.addEventListener('click', doLogout);
  var rh = $('reloadHomes');
  if (rh) rh.addEventListener('click', loadHomes);
  var oc = $('openConsole');
  if (oc) oc.addEventListener('click', function () { window.open(CONSOLE_URL, '_blank'); });
  var o1 = $('opState');
  if (o1) o1.addEventListener('click', function () { toggleOps(false); });
  var o2 = $('opCtrl');
  if (o2) o2.addEventListener('click', function () { toggleOps(true); });
  var dOpen = $('deviceOpen');
  if (dOpen) dOpen.addEventListener('click', function () {
    if (activeIp) window.open('http://' + activeIp + '/', '_blank');
  });
  var sp = $('scanPrefix');
  if (sp) sp.addEventListener('change', function () { store.set(K_PREFIX, sp.value.trim()); });
  bindClick('deviceList', 'data-ip', selectDevice);
  bindClick('homeList', 'data-url', function (u) { window.open(u, '_blank'); });
}

async function restore() {
  var prefix = await store.get(K_PREFIX);
  var sp = $('scanPrefix');
  if (sp && prefix) sp.value = prefix;
  renderDevices();
  updateCloudUI(null);
  await loadHomes();
}

document.addEventListener('DOMContentLoaded', function () {
  bindAll();
  restore();
});
