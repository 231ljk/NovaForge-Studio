/* ==========================================================================
   NovaForge Remote 下载页 — 设备识别与安装包直链
   与 download.html 的 assets/app.js 独立，互不影响。
   识别到设备时把页面顶部 / 底部的下载按钮改写为该平台的安装包直链；
   识别不到（含微信小程序内打开）时保留页内锚点并提示到下方自选。
   ========================================================================== */
(function () {
  'use strict';

  var UA = navigator.userAgent || '';
  var BASE = 'https://github.com/231ljk/NovaForge-Remote/releases/download/v1.7.8-20261209/';

  var FILES = {
    windows: 'novaforge-remote-win-x64-v1.7.8-20261209.exe',
    macos: 'novaforge-remote-macos-arm64-v1.7.8-20261209.pkg',
    linux: 'novaforge-remote-linux-amd64-v1.7.8-20261209.deb',
    android: 'novaforge-remote-android-arm64-v1.7.8-20261209.apk',
    ios: 'novaforge-remote-ios-arm64-unsigned-v1.7.8-20261209.zip'
  };

  var LABEL = {
    windows: 'Windows',
    macos: 'macOS',
    linux: 'Linux',
    android: 'Android',
    ios: 'iOS',
    harmony: 'HarmonyOS'
  };

  var BTN_TEXT = {
    windows: '下载 Windows 版',
    macos: '下载 macOS 版',
    linux: '下载 Linux 版',
    android: '下载 Android 版',
    ios: '下载 iOS 版（未签名）'
  };

  var HINT_READY = {
    windows: '已识别到你的设备：Windows，点击按钮即可直接下载 x64 安装包。',
    macos: '已识别到你的设备：macOS，点击按钮即可直接下载 Apple 芯片安装包；Intel 机型请在下方选 x86_64。',
    linux: '已识别到你的设备：Linux，点击按钮即可直接下载 amd64 安装包；arm64 与虚拟桌面版请在下方选择。',
    android: '已识别到你的设备：Android，点击按钮即可直接下载 arm64 安装包。',
    ios: '已识别到你的设备：iOS，点击按钮可下载未签名包，需自行签名后安装。'
  };

  var HINT_WITHOUT_FILE = '已识别到你的设备：HarmonyOS。NovaForge Remote 目前没有鸿蒙安装包，请在下方选择其它平台的安装包。';
  var HINT_NONE = '暂时无法找到对应的设备类型，请在下方「下载 NovaForge Remote」中，选择你所需要的软件进行下载。';

  function detectPlatform() {
    // 微信 / 小程序内打开时 UA 同时带 Android / Windows 等标记，必须最先判断
    if (/MicroMessenger|miniProgram|QQ\/[\d.]+.*MiniProgram/i.test(UA)) return 'weapp';
    if (/HarmonyOS|OpenHarmony/i.test(UA)) return 'harmony';
    if (/Android/i.test(UA)) return 'android';
    if (/iPhone|iPad|iPod/i.test(UA)) return 'ios';
    if (/Macintosh|Mac OS X/i.test(UA)) return 'macos';
    if (/Windows/i.test(UA)) return 'windows';
    if (/Linux|X11/i.test(UA)) return 'linux';
    return '';
  }

  function apply() {
    var platform = detectPlatform();
    var file = FILES[platform];
    var hint = document.getElementById('rmUaHint');
    var buttons = document.querySelectorAll('[data-rm-dl]');
    var i;

    // 清掉可能残留的当前平台高亮
    var cards = document.querySelectorAll('.dl-card[data-platform]');
    for (i = 0; i < cards.length; i++) cards[i].classList.remove('is-current');

    if (file) {
      for (i = 0; i < buttons.length; i++) {
        var btn = buttons[i];
        btn.href = BASE + file;
        btn.removeAttribute('target');
        btn.removeAttribute('rel');
        if (platform === 'android') btn.setAttribute('download', '');
        else btn.removeAttribute('download');
        var label = btn.querySelector('[data-rm-dl-text]');
        if (label) label.textContent = BTN_TEXT[platform];
        else btn.textContent = BTN_TEXT[platform];
      }

      var current = document.querySelector('.dl-card[data-platform="' + platform + '"]');
      if (current) current.classList.add('is-current');
      if (hint) hint.textContent = HINT_READY[platform] || HINT_NONE;
      return;
    }

    // 识别到设备但没有对应安装包（HarmonyOS）
    if (platform === 'harmony') {
      if (hint) hint.textContent = HINT_WITHOUT_FILE;
      return;
    }

    // 小程序 / 无法识别：按钮保持页内锚点，提示到下方自选
    if (hint) hint.textContent = HINT_NONE;
  }

  if (document.readyState === 'loading') {
    document.addEventListener('DOMContentLoaded', apply);
  } else {
    apply();
  }
})();