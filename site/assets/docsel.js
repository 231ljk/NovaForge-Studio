/* NovaForge 统一文档选择器：把 [data-docsel-panel] 生成下拉列表 + 右侧文档 */
(function () {
  function build(root) {
    var label = root.getAttribute("data-docsel-label") || "选择";
    var panels = Array.prototype.slice.call(root.querySelectorAll("[data-docsel-panel]"));
    if (!panels.length) return;

    var bar = document.createElement("div");
    bar.className = "docsel-bar";

    var lab = document.createElement("span");
    lab.className = "docsel-label";
    lab.textContent = label;

    var trigger = document.createElement("button");
    trigger.type = "button";
    trigger.className = "docsel-trigger";
    trigger.setAttribute("aria-haspopup", "listbox");
    trigger.setAttribute("aria-expanded", "false");
    trigger.innerHTML =
      '<span class="ds-ico"></span><span class="ds-name"></span><span class="ds-chev">▾</span>';

    var menu = document.createElement("ul");
    menu.className = "docsel-menu";
    menu.setAttribute("role", "listbox");

    bar.appendChild(lab);
    bar.appendChild(trigger);

    var panelsBox = document.createElement("div");
    panelsBox.className = "docsel-panels";

    panels.forEach(function (p, i) {
      var name = p.getAttribute("data-name") || ("文档 " + (i + 1));
      var tag = p.getAttribute("data-tag") || "";
      var icon = p.getAttribute("data-icon") || name.slice(0, 1).toUpperCase();
      var key = p.getAttribute("data-key") || ("p" + i);
      p.classList.add("docsel-panel");
      p.setAttribute("data-docsel-item", key);

      var li = document.createElement("li");
      var b = document.createElement("button");
      b.type = "button";
      b.className = "docsel-opt";
      b.setAttribute("role", "option");
      b.setAttribute("data-target", key);
      b.innerHTML =
        '<span class="ds-ico">' + icon + "</span>" +
        '<span class="ds-txt">' + name +
        (tag ? '<span class="ds-sub">' + tag + "</span>" : "") +
        "</span>";
      li.appendChild(b);
      menu.appendChild(li);

      panelsBox.appendChild(p);
    });

    root.innerHTML = "";
    root.appendChild(bar);
    root.appendChild(menu);
    root.appendChild(panelsBox);

    var opts = Array.prototype.slice.call(menu.querySelectorAll(".docsel-opt"));
    var current = { ico: trigger.querySelector(".ds-ico"), name: trigger.querySelector(".ds-name") };

    function close() {
      root.setAttribute("data-open", "0");
      trigger.setAttribute("aria-expanded", "false");
    }
    function open() {
      root.setAttribute("data-open", "1");
      trigger.setAttribute("aria-expanded", "true");
    }
    function select(key, focusPanel) {
      var idx = -1;
      opts.forEach(function (o, i) { if (o.getAttribute("data-target") === key) idx = i; });
      if (idx < 0) return;
      opts.forEach(function (o) {
        o.setAttribute("aria-selected", o.getAttribute("data-target") === key ? "true" : "false");
      });
      panels.forEach(function (p) {
        p.setAttribute("data-active", p.getAttribute("data-docsel-item") === key ? "1" : "0");
      });
      var sel = opts[idx];
      current.ico.textContent = sel.querySelector(".ds-ico").textContent;
      current.name.textContent = sel.querySelector(".ds-txt").childNodes[0].textContent.trim();
      close();
      if (focusPanel) {
        trigger.focus();
        if (window.NF_COPY) window.NF_COPY.refresh();
      }
    }

    trigger.addEventListener("click", function () {
      if (root.getAttribute("data-open") === "1") close(); else open();
    });

    menu.addEventListener("click", function (e) {
      var b = e.target.closest ? e.target.closest(".docsel-opt") : null;
      if (!b) return;
      select(b.getAttribute("data-target"), true);
    });

    document.addEventListener("click", function (e) {
      if (!root.contains(e.target)) close();
    });

    root.addEventListener("keydown", function (e) {
      if (e.key === "Escape") { close(); trigger.focus(); }
      if (e.key === "ArrowDown" || e.key === "ArrowUp") {
        if (root.getAttribute("data-open") !== "1") { open(); }
        e.preventDefault();
        var cur = opts.findIndex(function (o) { return o.getAttribute("aria-selected") === "true"; });
        var next = e.key === "ArrowDown" ? Math.min(cur + 1, opts.length - 1) : Math.max(cur - 1, 0);
        opts[next].focus();
      }
    });

    var initial = null;
    if (window.location.hash.indexOf("#" + (root.id || "-") + "/") === 0) {
      initial = window.location.hash.split("/")[1];
    }
    if (!initial) initial = root.getAttribute("data-default");
    if (!initial) {
      var first = panels[0].getAttribute("data-docsel-item");
      initial = first;
    }
    select(initial, false);

    opts.forEach(function (o) {
      o.addEventListener("click", function () {
        var key = o.getAttribute("data-target");
        var base = root.id ? "#" + root.id + "/" + key : "";
        if (base && history.replaceState) history.replaceState(null, "", base);
      });
    });

    window.addEventListener("hashchange", function () {
      if (!root.id) return;
      var pre = "#" + root.id + "/";
      if (window.location.hash.indexOf(pre) === 0) select(window.location.hash.slice(pre.length), false);
    });
  }

  function init() {
    Array.prototype.slice.call(document.querySelectorAll("[data-docsel]")).forEach(build);
  }
  if (document.readyState === "loading") document.addEventListener("DOMContentLoaded", init);
  else init();
})();