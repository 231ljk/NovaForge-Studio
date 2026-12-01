/* 列表 → 文档 选择器：把同构的文档块变成「左侧列表 + 右侧详情」 */
(function () {
  'use strict';

  function ready(fn) {
    if (document.readyState === 'loading') document.addEventListener('DOMContentLoaded', fn);
    else fn();
  }

  function slug(s) {
    return String(s || '')
      .toLowerCase()
      .replace(/[^\w\u4e00-\u9fa5]+/g, '-')
      .replace(/^-+|-+$/g, '') || 'item';
  }

  function initPicker(root) {
    var list = root.querySelector('[data-picker-list]');
    var panels = [].slice.call(root.querySelectorAll('[data-picker-panel]'));
    if (!list || panels.length === 0) return;

    var title = document.createElement('div');
    title.className = 'picker-list-title';
    title.textContent = root.getAttribute('data-picker-title') || '选择一个，看它的操作文档';
    list.appendChild(title);

    var buttons = [];

    function activate(idx, push) {
      panels.forEach(function (p, i) {
        if (i === idx) p.removeAttribute('hidden');
        else p.setAttribute('hidden', '');
      });
      buttons.forEach(function (b, i) {
        b.setAttribute('aria-selected', i === idx ? 'true' : 'false');
        b.tabIndex = i === idx ? 0 : -1;
      });
      var key = buttons[idx].getAttribute('data-key');
      root.setAttribute('data-active', key);
      if (push && history.replaceState) {
        try { history.replaceState(null, '', '#' + (root.id || 'picker') + '/' + key); } catch (e) {}
      }
      var panel = panels[idx];
      if (panel && panel.querySelector('.copy-btn, [data-copy]') && window.NF_COPY) window.NF_COPY(panel);
    }

    panels.forEach(function (panel, i) {
      var nameEl = panel.querySelector('[data-picker-title], .client-head h3, h3, .name');
      var metaEl = panel.querySelector('[data-picker-meta], .client-tag, p');
      var name = nameEl ? nameEl.textContent.trim() : '文档 ' + (i + 1);
      var meta = metaEl ? metaEl.textContent.trim().replace(/\s+/g, ' ') : '';
      if (meta.length > 42) meta = meta.slice(0, 42) + '…';
      var key = panel.getAttribute('data-key') || slug(name);

      var btn = document.createElement('button');
      btn.type = 'button';
      btn.className = 'picker-btn';
      btn.setAttribute('role', 'tab');
      btn.setAttribute('aria-selected', 'false');
      btn.setAttribute('data-key', key);

      var ico = document.createElement('span');
      ico.className = 'picker-ico';
      ico.textContent = String(i + 1).padStart(2, '0');

      var labels = document.createElement('span');
      labels.className = 'picker-labels';
      var nm = document.createElement('span');
      nm.className = 'picker-name';
      nm.textContent = name;
      labels.appendChild(nm);
      if (meta) {
        var mt = document.createElement('span');
        mt.className = 'picker-meta';
        mt.textContent = meta;
        labels.appendChild(mt);
      }

      btn.appendChild(ico);
      btn.appendChild(labels);
      btn.addEventListener('click', function () { activate(i, true); });
      btn.addEventListener('keydown', function (e) {
        if (e.key === 'ArrowDown' || e.key === 'ArrowRight') {
          e.preventDefault();
          var n = (i + 1) % buttons.length;
          buttons[n].focus(); activate(n, true);
        } else if (e.key === 'ArrowUp' || e.key === 'ArrowLeft') {
          e.preventDefault();
          var p = (i - 1 + buttons.length) % buttons.length;
          buttons[p].focus(); activate(p, true);
        }
      });

      list.appendChild(btn);
      buttons.push(btn);
    });

    var start = 0;
    var m = (location.hash || '').match(/\/([\w\u4e00-\u9fa5-]+)$/);
    if (m) {
      buttons.forEach(function (b, i) { if (b.getAttribute('data-key') === m[1]) start = i; });
    }
    activate(start, false);
  }

  ready(function () {
    [].slice.call(document.querySelectorAll('[data-picker]')).forEach(initPicker);
  });
})();