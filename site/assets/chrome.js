/* 全站统一骨架脚本：生成页内目录（TOC），不依赖任何页面自身脚本 */
(function () {
  'use strict';

  function ready(fn) {
    if (document.readyState === 'loading') document.addEventListener('DOMContentLoaded', fn);
    else fn();
  }

  function buildToc() {
    if (document.querySelector('.nf-toc')) return;
    var heads = [].slice.call(document.querySelectorAll('section[id] > .wrap > .section-head > h2, section[id] .wrap.doc > .section-head > h2'));
    var uniq = [];
    heads.forEach(function (h) {
      var sec = h.closest('section[id]');
      if (!sec) return;
      if (uniq.some(function (x) { return x.id === sec.id; })) return;
      uniq.push({ id: sec.id, text: h.textContent.trim() });
    });
    if (uniq.length < 2) return;

    var bar = document.createElement('div');
    bar.className = 'nf-toc';
    var inner = document.createElement('div');
    inner.className = 'nf-toc-inner';
    var label = document.createElement('span');
    label.className = 'nf-toc-label';
    label.textContent = '本页目录';
    inner.appendChild(label);
    uniq.forEach(function (s) {
      var a = document.createElement('a');
      a.href = '#' + s.id;
      a.textContent = s.text;
      inner.appendChild(a);
    });
    bar.appendChild(inner);

    var topbar = document.querySelector('.nf-topbar');
    if (topbar && topbar.parentNode) topbar.parentNode.insertBefore(bar, topbar.nextSibling);
    else document.body.insertBefore(bar, document.body.firstChild);
  }

  ready(buildToc);
})();