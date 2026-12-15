(function () {
  "use strict";

  var bridge = window.chrome && window.chrome.webview ? window.chrome.webview : null;
  var reduced = window.matchMedia("(prefers-reduced-motion: reduce)").matches;
  var grid = document.getElementById("grid");
  var q = document.getElementById("q");
  var stats = document.getElementById("stats");
  var chips = document.getElementById("chips");
  var pill = document.getElementById("chipPill");
  var empty = document.getElementById("empty");
  var emptyText = document.getElementById("emptyText");
  var emptyHint = document.getElementById("emptyHint");
  var menu = document.getElementById("menu");
  var toastEl = document.getElementById("toast");
  var enterHint = document.getElementById("enterHint");
  var clearQ = document.getElementById("clearQ");
  var crumb = document.getElementById("crumb");
  var crumbName = document.getElementById("crumbName");
  var crumbCount = document.getElementById("crumbCount");
  var dropOut = document.getElementById("dropOut");
  var modal = document.getElementById("modal");
  var setModal = document.getElementById("settings");
  var suggestModal = document.getElementById("suggest");
  var suggestList = document.getElementById("suggestList");
  var setMain = document.getElementById("setMain");
  var setHidden = document.getElementById("setHidden");
  var hiddenCount = document.getElementById("hiddenCount");
  var hotkeyTextEl = document.getElementById("hotkeyText");
  var hotkeyAction = document.getElementById("hotkeyAction");
  var winIcon = document.getElementById("winIcon");
  var confirmModal = document.getElementById("confirm");
  var toastText = document.getElementById("toastText");
  var toastAction = document.getElementById("toastAction");
  var modalTitle = document.getElementById("modalTitle");
  var modalInput = document.getElementById("modalInput");
  var modalTip = document.getElementById("modalTip");

  var state = {
    entries: [],
    byId: {},
    tiles: {},
    folderTiles: {},
    folders: [],
    openFolder: null,
    category: "全部",
    query: "",
    order: {},
    focused: null,
    scanning: false,
    searchTimer: null,
    firstRender: false,
    display: "fullscreen",
    fullscreen: true,
    hotkey: 0,
    hotkeyText: "未设置",
    hotkeyRecording: false,
    vault: ""
  };

  var iconCache = {};
  var CATS = ["全部", "应用", "网页", "脚本", "项目"];
  var PALETTE = [
    ["#41506e", "#232a3c"], ["#4d3f72", "#2a223d"], ["#3d5c6b", "#1f313a"],
    ["#6b4a3f", "#3a2620"], ["#3f5e4c", "#203328"], ["#5a4a6e", "#2c2437"]
  ];

  var LANG = "zh";

  function tr(s) {
    if (LANG !== "en" || !s) return s;
    var en = (window.APP_I18N && window.APP_I18N.en) || {};
    return en[s] || s;
  }

  function trf(s) {
    var args = Array.prototype.slice.call(arguments, 1);
    var out = tr(s);
    for (var i = 0; i < args.length; i++)
      out = out.split("{" + i + "}").join(args[i]);
    return out;
  }

  function translateStatic(root) {
    if (LANG !== "en") return;
    var en = (window.APP_I18N && window.APP_I18N.en) || {};
    var keys = Object.keys(en).sort(function (a, b) { return b.length - a.length; });
    var nodes = [];
    var walker = document.createTreeWalker(root, NodeFilter.SHOW_TEXT, {
      acceptNode: function (n) {
        var p = n.parentNode;
        while (p && p !== root) {
          if (p.id === "grid" || p.id === "hiddenList") return NodeFilter.FILTER_REJECT;
          p = p.parentNode;
        }
        return NodeFilter.FILTER_ACCEPT;
      }
    }, false);
    while (walker.nextNode()) nodes.push(walker.currentNode);
    nodes.forEach(function (n) {
      var s = n.nodeValue;
      if (!s || !/[一-鿿]/.test(s)) return;
      var trimmed = s.trim();
      if (en[trimmed]) { n.nodeValue = s.replace(trimmed, en[trimmed]); return; }
      for (var i = 0; i < keys.length; i++) {
        var k = keys[i];
        if (k.length >= 2 && s.indexOf(k) >= 0) s = s.split(k).join(en[k]);
      }
      n.nodeValue = s;
    });
    var attrs = ["placeholder", "title", "aria-label"];
    root.querySelectorAll("[placeholder],[title],[aria-label]").forEach(function (el) {
      attrs.forEach(function (a) {
        var v = el.getAttribute(a);
        if (v && /[一-鿿]/.test(v)) el.setAttribute(a, tr(v));
      });
    });
  }

  function setLang(lang) {
    LANG = lang === "en" ? "en" : "zh";
    document.documentElement.lang = LANG === "en" ? "en" : "zh-CN";
    document.title = tr("应用库");
    translateStatic(document.body);
    updateChips();
    if (state.entries.length) {
      updateStats();
      applyFilter(false);
    }
  }

  function post(cmd, path, extra) {
    if (!bridge) return;
    bridge.postMessage(cmd + "\n" + (path || "") + "\n" + (extra || ""));
  }

  function esc(s) {
    return String(s).replace(/[&<>"']/g, function (c) {
      return { "&": "&amp;", "<": "&lt;", ">": "&gt;", '"': "&quot;", "'": "&#39;" }[c];
    });
  }

  function hash(s) {
    var h = 0;
    for (var i = 0; i < s.length; i++) h = (h * 31 + s.charCodeAt(i)) | 0;
    return Math.abs(h);
  }

  function kindLabel(k) {
    return k === "web" ? "网页" : k === "script" ? "脚本" : "应用";
  }

  function paletteOf(name) {
    return PALETTE[hash(name) % PALETTE.length];
  }

  /* ---------------- rendering ---------------- */

  function skeletons(n) {
    grid.innerHTML = "";
    var frag = document.createDocumentFragment();
    for (var i = 0; i < (n || 24); i++) {
      var t = document.createElement("div");
      t.className = "tile sk";
      t.innerHTML = '<div class="icon"></div><div class="name-line"></div>';
      frag.appendChild(t);
    }
    grid.appendChild(frag);
    empty.hidden = true;
  }

  function membersOf(name) {
    var out = [];
    for (var i = 0; i < state.entries.length; i++) {
      if (state.entries[i].group === name) out.push(state.entries[i]);
    }
    return out;
  }

  function render(entries, folders, quiet) {
    state.entries = entries;
    state.folders = folders || [];
    state.byId = {};
    state.tiles = {};
    state.folderTiles = {};
    grid.innerHTML = "";

    if (state.openFolder !== null && state.folders.indexOf(state.openFolder) < 0) {
      state.openFolder = null;
    }

    // Populate byId first: folder tiles read member icons from the cache.
    entries.forEach(function (e, idx) {
      e.idx = idx;
      e.group = e.group || "";
      if (e.icon) iconCache[e.path] = e.icon;
      state.byId[e.id] = e;
    });

    state.folders.forEach(function (name) {
      state.folderTiles[name] = buildFolderTile(name);
    });

    entries.forEach(function (e) {
      state.tiles[e.id] = buildEntryTile(e);
    });

    appendOrdered(entries);
    updateCrumb();
    updateNames();
    updateStats();
    applyFilter(false);
    if (!quiet && !reduced) playEntrance();
    else grid.querySelectorAll(".tile").forEach(function (t) { t.style.opacity = "1"; });
  }

  function sortBySaved(items, saved, tokenOf) {
    if (!saved || !saved.length || items.length < 2) return items.slice();
    var idx = {};
    saved.forEach(function (tok, i) {
      if (!Object.prototype.hasOwnProperty.call(idx, tok)) idx[tok] = i;
    });
    return items.map(function (it, i) {
      var tok = tokenOf(it);
      var k = Object.prototype.hasOwnProperty.call(idx, tok) ? idx[tok] : Infinity;
      return { it: it, i: i, k: k };
    }).sort(function (a, b) {
      if (a.k !== b.k) return a.k - b.k;
      return a.i - b.i;
    }).map(function (x) { return x.it; });
  }

  function appendOrdered(entries) {
    var frag = document.createDocumentFragment();
    var rootItems = [];
    state.folders.forEach(function (name) {
      rootItems.push({ t: state.folderTiles[name], token: "F:" + name });
    });
    entries.forEach(function (e) {
      if (!e.group) rootItems.push({ t: state.tiles[e.id], token: "P:" + e.path });
    });
    sortBySaved(rootItems, state.order[""], function (x) { return x.token; })
      .forEach(function (x) { frag.appendChild(x.t); });

    state.folders.forEach(function (name) {
      var items = [];
      entries.forEach(function (e) {
        if (e.group === name) items.push({ t: state.tiles[e.id], token: "P:" + e.path });
      });
      sortBySaved(items, state.order[name], function (x) { return x.token; })
        .forEach(function (x) { frag.appendChild(x.t); });
    });

    entries.forEach(function (e) {
      if (e.group && state.folders.indexOf(e.group) < 0) frag.appendChild(state.tiles[e.id]);
    });

    grid.appendChild(frag);
  }

  function buildEntryTile(e) {
    var t = document.createElement("button");
    t.type = "button";
    t.className = "tile";
    t.dataset.id = e.id;
    t.title = e.path + "  ·  " + tr(kindLabel(e.kind));
    t.style.opacity = reduced ? "1" : "0";

    var pal = paletteOf(e.name);
    t.innerHTML =
      '<div class="icon" style="--c1:' + pal[0] + ";--c2:" + pal[1] + '">' +
        '<span class="letter">' + esc((e.name || "?").charAt(0)) + "</span>" +
        '<img data-icon-id="' + e.id + '" alt="" draggable="false">' +
      "</div>" +
      '<div class="name"></div>' +
      '<span class="dot ' + esc(e.source || "vault") + '"></span>';

    applyCachedIcon(t.querySelector("img"), e);
    bindTile(t, e);
    return t;
  }

  function buildFolderTile(name) {
    var members = membersOf(name);
    var t = document.createElement("button");
    t.type = "button";
    t.className = "tile folder-tile";
    t.dataset.folder = name;
    t.title = trf("文件夹：{0}（{1} 项）", name, members.length);
    t.style.opacity = reduced ? "1" : "0";

    var minis = "";
    for (var i = 0; i < Math.min(4, members.length); i++) {
      var m = members[i];
      var pal = paletteOf(m.name);
      minis += '<div class="mini">' +
        '<span class="letter" style="--c1:' + pal[0] + ";--c2:" + pal[1] + '">' +
          esc((m.name || "?").charAt(0)) + "</span>" +
        '<img data-icon-id="' + m.id + '" alt="" draggable="false">' +
      "</div>";
    }

    var boxInner = members.length
      ? '<div class="mini-grid">' + minis + "</div>" +
        '<span class="folder-count">' + members.length + "</span>"
      : '<svg class="ico folder-plus" viewBox="0 0 24 24"><use href="#i-folder"></use></svg>';

    t.innerHTML =
      '<div class="folder-box">' + boxInner + "</div>" +
      '<div class="name">' + esc(name) + "</div>";

    t.querySelectorAll("img[data-icon-id]").forEach(function (img) {
      var m = state.byId[img.dataset.iconId];
      if (m) applyCachedIcon(img, m);
    });

    bindFolderTile(t, name);
    return t;
  }

  function bindTile(t, e) {
    t.addEventListener("click", function () {
      if (suppressClick) { suppressClick = false; return; }
      post("launch", e.path, e.args || "");
    });
    t.addEventListener("contextmenu", function (ev) {
      ev.preventDefault();
      ev.stopPropagation();
      openMenu({ kind: "entry", entry: e }, ev.clientX, ev.clientY);
    });
    t.addEventListener("focus", function () { state.focused = t; });

    t.addEventListener("pointerdown", function (ev) {
      startPointerDrag(t, { kind: "entry", e: e }, ev);
    });

    if (!reduced && window.Motion) {
      t.addEventListener("pointerdown", function () {
        Motion.animate(t.querySelector(".icon"), { scale: 0.9 },
          { type: "spring", stiffness: 620, damping: 24 });
      });
      t.addEventListener("pointerup", function () {
        Motion.animate(t.querySelector(".icon"), { scale: 1 },
          { type: "spring", stiffness: 420, damping: 15 });
      });
      t.addEventListener("pointerleave", function () {
        Motion.animate(t.querySelector(".icon"), { scale: 1 },
          { type: "spring", stiffness: 420, damping: 18 });
      });
    }
  }

  function bindFolderTile(t, name) {
    t.addEventListener("click", function (ev) {
      ev.preventDefault();
      if (suppressClick) { suppressClick = false; return; }
      enterFolder(name);
    });
    t.addEventListener("contextmenu", function (ev) {
      ev.preventDefault();
      ev.stopPropagation();
      openMenu({ kind: "folder", name: name }, ev.clientX, ev.clientY);
    });
    t.addEventListener("focus", function () { state.focused = t; });
    t.addEventListener("pointerdown", function (ev) {
      startPointerDrag(t, { kind: "folder", name: name }, ev);
    });
  }

  /* ---------------- pointer drag (no HTML5 DnD) ---------------- */

  var dragState = null;
  var suppressClick = false;

  function startPointerDrag(t, opts, ev) {
    if (ev.button !== 0) return;
    dragState = {
      t: t, kind: opts.kind, e: opts.e || null, name: opts.name || null,
      x0: ev.clientX, y0: ev.clientY,
      moved: false, ghost: null, target: null,
      canDropOut: opts.kind === "entry" && state.openFolder !== null,
      canReorder: !state.query && state.category === "全部",
      orderDirty: false
    };
    window.addEventListener("pointermove", onDragMove);
    window.addEventListener("pointerup", onDragEnd);
    window.addEventListener("pointercancel", onDragEnd);
  }

  function makeGhost(t) {
    var g = document.createElement("div");
    g.className = "drag-ghost";
    var face = t.querySelector(".icon") || t.querySelector(".folder-box");
    if (face) g.appendChild(face.cloneNode(true));
    return g;
  }

  function clearShiftAnims() {
    grid.querySelectorAll(".tile").forEach(function (t) {
      if (t._shiftAnim) {
        try { t._shiftAnim.cancel(); } catch (e) {}
        t._shiftAnim = null;
      }
    });
  }

  function snapshotVisible() {
    var arr = [];
    visibleTiles().forEach(function (t) {
      arr.push({ t: t, r: t.getBoundingClientRect() });
    });
    return arr;
  }

  function playShift(prev, skip) {
    if (reduced || !window.Element || !Element.prototype.animate) return;
    for (var i = 0; i < prev.length; i++) {
      var it = prev[i];
      if (it.t === skip || !it.t.isConnected) continue;
      var nr = it.t.getBoundingClientRect();
      var dx = it.r.left - nr.left, dy = it.r.top - nr.top;
      if (Math.abs(dx) < 1 && Math.abs(dy) < 1) continue;
      try {
        it.t._shiftAnim = it.t.animate(
          [{ transform: "translate(" + dx + "px," + dy + "px)" }, { transform: "translate(0,0)" }],
          { duration: 180, easing: "cubic-bezier(.2,.8,.2,1)" }
        );
      } catch (e) {}
    }
  }

  function contextTokens() {
    var out = [];
    var root = state.openFolder === null;
    visibleTiles().forEach(function (t) {
      if (t.dataset.folder !== undefined) {
        if (root) out.push("F:" + t.dataset.folder);
      } else {
        var e = state.byId[t.dataset.id];
        if (e) out.push("P:" + e.path);
      }
    });
    return out;
  }

  function commitOrder() {
    if (state.query || state.category !== "全部") return;
    var ctx = state.openFolder === null ? "" : state.openFolder;
    var tokens = contextTokens();
    state.order[ctx] = tokens;
    post("order", ctx, tokens.join("\t"));
  }

  function onDragMove(ev) {
    var d = dragState;
    if (!d) return;
    var dx = ev.clientX - d.x0, dy = ev.clientY - d.y0;
    if (!d.moved && Math.abs(dx) < 8 && Math.abs(dy) < 8) return;

    if (!d.moved) {
      d.moved = true;
      d.t.classList.add("dragging");
      d.ghost = makeGhost(d.t);
      document.body.appendChild(d.ghost);
      if (d.canDropOut && dropOut) {
        var cr = crumb.getBoundingClientRect();
        dropOut.style.top = Math.round(cr.top - 6) + "px";
        dropOut.hidden = false;
      }
    }
    ev.preventDefault();
    d.ghost.style.left = ev.clientX + "px";
    d.ghost.style.top = ev.clientY + "px";

    var el = document.elementFromPoint(ev.clientX, ev.clientY);
    var tileUnder = el && el.closest ? el.closest(".tile:not(.sk)") : null;
    if (tileUnder === d.t) tileUnder = null;
    if (tileUnder && tileUnder.classList.contains("hidden")) tileUnder = null;

    var outZone = d.canDropOut && el && el.closest ? el.closest("#dropOut, #crumb") : null;
    var folder = null;
    if (d.kind === "entry" && tileUnder && tileUnder.classList.contains("folder-tile")) {
      var fr = tileUnder.getBoundingClientRect();
      var fcx = fr.left + fr.width / 2;
      if (Math.abs(ev.clientX - fcx) <= fr.width * 0.25) {
        folder = tileUnder;
        tileUnder = null;
      }
    }

    var target = outZone || folder;
    if (target !== d.target) {
      if (d.target) d.target.classList.remove("drop-target");
      d.target = target;
      if (target) target.classList.add("drop-target");
    }

    if (!outZone && !folder && tileUnder && d.canReorder) {
      var rect = tileUnder.getBoundingClientRect();
      var after = ev.clientX > rect.left + rect.width / 2;
      var ref = after ? tileUnder.nextSibling : tileUnder;
      if (ref !== d.t && d.t.nextSibling !== ref) {
        clearShiftAnims();
        var prev = snapshotVisible();
        grid.insertBefore(d.t, ref);
        playShift(prev, d.t);
        d.orderDirty = true;
      }
    }
  }

  function onDragEnd(ev) {
    var d = dragState;
    if (!d) return;
    dragState = null;
    window.removeEventListener("pointermove", onDragMove);
    window.removeEventListener("pointerup", onDragEnd);
    window.removeEventListener("pointercancel", onDragEnd);
    if (d.ghost) d.ghost.remove();
    d.t.classList.remove("dragging");
    if (d.target) d.target.classList.remove("drop-target");
    if (dropOut) {
      dropOut.hidden = true;
      dropOut.classList.remove("drop-target");
    }
    if (!d.moved) return;

    suppressClick = true;
    setTimeout(function () { suppressClick = false; }, 350);
    if (d.orderDirty && d.canReorder) commitOrder();

    if (!d.target) return;
    if (d.target === dropOut || d.target === crumb) {
      if (d.kind === "entry" && d.e) {
        post("move", d.e.path, "");
        toast(tr("已移出文件夹"));
      }
    } else if (d.kind === "entry" && d.e) {
      var name = d.target.dataset.folder;
      post("move", d.e.path, name);
      toast(trf("已移入「{0}」", name));
    }
  }

  function applyCachedIcon(img, e) {
    if (!img || !e) return;
    var data = iconCache[e.path];
    if (data) {
      img.src = data;
      img.classList.add("in");
      if (img.parentNode) img.parentNode.classList.add("has-icon");
    }
  }

  function setIcon(id, data) {
    if (!data) return;
    var e = state.byId[id];
    if (e) iconCache[e.path] = data;
    document.querySelectorAll('img[data-icon-id="' + id + '"]').forEach(function (img) {
      if (img.getAttribute("src") === data) return;
      img.onload = function () {
        img.classList.add("in");
        if (img.parentNode) img.parentNode.classList.add("has-icon");
        if (!reduced && window.Motion && img.closest(".icon")) {
          Motion.animate(img, { scale: [0.72, 1] },
            { type: "spring", stiffness: 460, damping: 19 });
        }
      };
      img.src = data;
    });
  }

  function playEntrance() {
    if (reduced || !window.anime) return;
    var tiles = grid.querySelectorAll(".tile:not(.sk)");
    if (!tiles.length) return;
    anime.animate(tiles, {
      opacity: [0, 1],
      y: [14, 0],
      scale: [0.95, 1],
      duration: 560,
      delay: function (el, i) { return Math.min(i, 40) * 15 + 60; },
      easing: "easeOutCubic",
      complete: function () {
        for (var i = 0; i < tiles.length; i++) {
          tiles[i].style.opacity = "1";
          tiles[i].style.transform = "";
        }
      }
    });
  }

  function updateNames() {
    var qq = state.query.toLowerCase();
    Object.keys(state.tiles).forEach(function (id) {
      var e = state.byId[id];
      if (!e) return;
      var el = state.tiles[id].querySelector(".name");
      el.innerHTML = qq && e.name.toLowerCase().indexOf(qq) >= 0
        ? highlight(e.name, qq)
        : esc(e.name);
    });
  }

  function highlight(name, qq) {
    var lower = name.toLowerCase();
    var out = "";
    var i = 0;
    while (true) {
      var j = lower.indexOf(qq, i);
      if (j < 0) break;
      out += esc(name.slice(i, j)) + "<mark>" + esc(name.slice(j, j + qq.length)) + "</mark>";
      i = j + qq.length;
    }
    return out + esc(name.slice(i));
  }

  /* ---------------- filtering ---------------- */

  function matches(e) {
    if (state.category !== "全部") {
      if (state.category === "项目") {
        if (e.source !== "project") return false;
      } else if (kindLabel(e.kind) !== state.category) {
        return false;
      }
    }
    var qq = state.query;
    if (!qq) return true;
    return e.name.toLowerCase().indexOf(qq) >= 0 || e.path.toLowerCase().indexOf(qq) >= 0;
  }

  function applyFilter(animate) {
    var root = state.openFolder === null;
    var flat = !!state.query || state.category !== "全部";
    var visible = [];

    grid.querySelectorAll(".tile:not(.sk)").forEach(function (t) {
      var ok;
      if (t.dataset.folder !== undefined) {
        ok = root && !flat;
      } else {
        var e = state.byId[t.dataset.id];
        if (!e) { ok = false; }
        else {
          ok = matches(e);
          if (root && !flat && e.group) ok = false;
          if (!root) ok = ok && e.group === state.openFolder;
        }
      }
      t.classList.toggle("hidden", !ok);
      if (ok) visible.push(t);
    });

    empty.hidden = visible.length > 0 || state.scanning;
    if (!empty.hidden) {
      if (state.query) {
        emptyText.textContent = trf("没有找到「{0}」", state.query);
        emptyHint.textContent = tr("换一个关键词，或按 Esc 关闭");
      } else if (state.openFolder !== null) {
        emptyText.textContent = trf("「{0}」还是空的", state.openFolder);
        emptyHint.textContent = tr("回到上一层，把图标拖到这个文件夹上");
      } else if (!state.entries.length) {
        emptyText.textContent = tr("库还是空的");
        emptyHint.textContent = tr("把 .lnk / .url 拖进仓库文件夹，或用右上角「添加文件」");
      } else {
        emptyText.textContent = tr("这一类里还没有内容");
        emptyHint.textContent = tr("换一个分类，或按 Esc 关闭");
      }
    }
    enterHint.hidden = !(state.query && visible.length > 0);
    if (state.focused && state.focused.classList.contains("hidden")) state.focused = null;

    if (animate && !reduced && window.anime && visible.length && visible.length < 120) {
      anime.animate(visible, {
        opacity: [0.45, 1],
        y: [6, 0],
        duration: 240,
        delay: function (el, i) { return Math.min(i, 24) * 8; },
        easing: "easeOutQuad"
      });
    }
  }

  function updateStats() {
    var total = state.entries.length;
    var installed = 0;
    state.entries.forEach(function (e) {
      if (e.source !== "vault" && e.source !== "manual" && e.source !== "project") installed++;
    });
    if (!total) {
      stats.textContent = tr("库还是空的");
      return;
    }
    stats.textContent = installed
      ? trf("共 {0} 项 · 文件夹 {1} · 已安装 {2}", total, state.folders.length, installed)
      : trf("共 {0} 项 · 文件夹 {1}", total, state.folders.length);
  }

  function updateCrumb() {
    if (state.openFolder === null) {
      crumb.hidden = true;
      return;
    }
    crumb.hidden = false;
    crumbName.textContent = state.openFolder;
    crumbCount.textContent = trf("{0} 项", membersOf(state.openFolder).length);
  }

  function enterFolder(name) {
    state.openFolder = name;
    state.query = "";
    state.focused = null;
    q.value = "";
    updateCrumb();
    updateNames();
    applyFilter(true);
  }

  function exitFolder() {
    state.openFolder = null;
    state.focused = null;
    updateCrumb();
    applyFilter(true);
  }

  /* ---------------- search ---------------- */

  q.addEventListener("input", function () {
    clearQ.hidden = q.value.length === 0;
    var v = q.value.trim().toLowerCase();
    clearTimeout(state.searchTimer);
    state.searchTimer = setTimeout(function () {
      state.query = v;
      updateNames();
      applyFilter(true);
    }, 45);
  });

  clearQ.addEventListener("click", function () {
    q.value = "";
    state.query = "";
    clearQ.hidden = true;
    updateNames();
    applyFilter(true);
    q.focus();
  });

  q.addEventListener("keydown", function (ev) {
    if (ev.isComposing || ev.keyCode === 229) return;
    if (ev.key === "Enter") {
      ev.preventDefault();
      launchFirstVisible();
    } else if (ev.key === "ArrowDown") {
      ev.preventDefault();
      focusVisible(0);
    }
  });

  function visibleTiles() {
    var out = [];
    grid.querySelectorAll(".tile:not(.sk)").forEach(function (t) {
      if (!t.classList.contains("hidden")) out.push(t);
    });
    return out;
  }

  function launchFirstVisible() {
    var vis = visibleTiles();
    for (var i = 0; i < vis.length; i++) {
      if (vis[i].dataset.id !== undefined) { vis[i].click(); return; }
    }
  }

  function focusVisible(delta) {
    var vis = visibleTiles();
    if (!vis.length) return;
    var i = state.focused ? vis.indexOf(state.focused) : -1;
    var next = i < 0 ? 0 : (i + delta + vis.length) % vis.length;
    vis[next].focus();
    vis[next].scrollIntoView({ block: "nearest" });
  }

  function moveDirection(dir) {
    var vis = visibleTiles();
    if (!vis.length) return;
    if (!state.focused) { vis[0].focus(); return; }
    var r0 = state.focused.getBoundingClientRect();
    var cx = r0.left + r0.width / 2, cy = r0.top + r0.height / 2;
    var best = null, bestScore = Infinity;
    vis.forEach(function (t) {
      if (t === state.focused) return;
      var r = t.getBoundingClientRect();
      var x = r.left + r.width / 2, y = r.top + r.height / 2;
      var dx = x - cx, dy = y - cy;
      var ok = (dir === "left" && dx < -8) || (dir === "right" && dx > 8) ||
               (dir === "up" && dy < -8) || (dir === "down" && dy > 8);
      if (!ok) return;
      var main = Math.abs(dir === "left" || dir === "right" ? dx : dy);
      var cross = Math.abs(dir === "left" || dir === "right" ? dy : dx);
      var score = main + cross * 2.2;
      if (score < bestScore) { bestScore = score; best = t; }
    });
    if (best) { best.focus(); best.scrollIntoView({ block: "nearest" }); }
  }

  /* ---------------- chips ---------------- */

  CATS.forEach(function (name) {
    var b = document.createElement("button");
    b.type = "button";
    b.className = "chip";
    b.textContent = name;
    b.dataset.cat = name;
    b.addEventListener("click", function () {
      state.category = name;
      state.focused = null;
      updateChips();
      applyFilter(true);
    });
    chips.appendChild(b);
  });

  function updateChips() {
    var hasProjects = false;
    for (var i = 0; i < state.entries.length; i++) {
      if (state.entries[i].source === "project") { hasProjects = true; break; }
    }
    if (!hasProjects && state.category === "项目") {
      state.category = "全部";
      applyFilter(false);
    }
    var active = null;
    chips.querySelectorAll(".chip").forEach(function (b) {
      var hidden = b.dataset.cat === "项目" && !hasProjects;
      b.style.display = hidden ? "none" : "";
      b.textContent = tr(b.dataset.cat);
      var on = b.dataset.cat === state.category;
      b.classList.toggle("on", on);
      if (on) active = b;
    });
    if (!active) return;
    pill.style.width = active.offsetWidth + "px";
    pill.style.transform = "translateX(" + active.offsetLeft + "px)";
  }

  /* ---------------- context menu ---------------- */

  var menuTarget = null;

  function iconSvg(name) {
    return '<svg class="ico" viewBox="0 0 24 24" aria-hidden="true"><use href="#i-' + name + '"></use></svg>';
  }

  function openMenu(spec, x, y) {
    menuTarget = spec;
    var items;
    if (spec.kind === "folder") {
      items = [
        ["open", "打开", "open", false],
        ["rename", "重命名", "edit", false],
        ["reveal", "打开文件位置", "folder-open", false],
        ["rmfolder", "删除文件夹", "trash", true]
      ];
    } else {
      items = [["open", "打开", "open", false], ["reveal", "打开文件位置", "folder-open", false]];
      if (spec.entry.group) items.push(["moveout", "移出文件夹", "undo", false]);
      items.push(["hide", "从库中隐藏", "close", true]);
    }
    menu.innerHTML = items.map(function (it) {
      return '<button data-menu="' + it[0] + '"' +
        (it[3] ? ' class="danger"' : "") + ">" +
        iconSvg(it[2]) +
        "<span>" + tr(it[1]) + "</span></button>";
    }).join("");
    menu.hidden = false;
    var mw = menu.offsetWidth || 168, mh = menu.offsetHeight || 120;
    menu.style.left = Math.min(x, window.innerWidth - mw - 10) + "px";
    menu.style.top = Math.min(y, window.innerHeight - mh - 10) + "px";
    if (!reduced && window.anime) {
      anime.animate(menu, { opacity: [0, 1], scale: [0.94, 1], duration: 170, easing: "easeOutCubic" });
    }
  }

  function closeMenu() {
    menu.hidden = true;
    menuTarget = null;
  }

  menu.addEventListener("click", function (ev) {
    var b = ev.target.closest("button[data-menu]");
    if (!b || !menuTarget) return;
    var spec = menuTarget;
    var action = b.dataset.menu;
    closeMenu();

    if (spec.kind === "folder") {
      if (action === "open") enterFolder(spec.name);
      else if (action === "rename") {
        promptModal("重命名文件夹", spec.name, "", function (v) {
          if (v !== spec.name) post("renamefolder", spec.name, v);
        });
      } else if (action === "reveal") post("revealfolder", spec.name);
      else if (action === "rmfolder") post("rmfolder", spec.name);
      return;
    }

    var e = spec.entry;
    if (action === "open") post("launch", e.path, e.args || "");
    else if (action === "reveal") post("reveal", e.path);
    else if (action === "moveout") post("move", e.path, "");
    else if (action === "hide") {
      confirmAction("从库中隐藏",
        trf("只会从应用库隐藏，不会删除快捷方式文件。（{0}）", e.path),
        "隐藏", function () {
          post("hide", e.path);
          removeTile(e);
          toast(trf("已隐藏「{0}」", e.name), tr("撤销"), function () {
            post("unhide", e.path);
            toast(trf("已恢复「{0}」", e.name));
          });
        });
    }
  });

  document.addEventListener("mousedown", function (ev) {
    if (!menu.hidden && !menu.contains(ev.target)) closeMenu();
  });
  window.addEventListener("blur", closeMenu);

  function removeTile(e) {
    var t = state.tiles[e.id];
    if (!t) return;
    var finish = function () {
      t.remove();
      delete state.tiles[e.id];
      state.entries = state.entries.filter(function (x) { return x !== e; });
      delete state.byId[e.id];
      updateStats();
      applyFilter(false);
    };
    if (reduced || !window.anime) { finish(); return; }
    anime.animate(t, { opacity: 0, scale: 0.8, duration: 180, easing: "easeInQuad", complete: finish });
  }

  /* ---------------- modal ---------------- */

  var modalCb = null;

  function promptModal(title, initial, tip, cb) {
    modalTitle.textContent = tr(title);
    modalInput.value = initial || "";
    modalTip.textContent = tip || "";
    modalCb = cb;
    modal.hidden = false;
    if (!reduced && window.anime) {
      anime.animate(modal.querySelector(".modal-box"), {
        opacity: [0, 1], scale: [0.95, 1], y: [10, 0], duration: 180, easing: "easeOutCubic"
      });
    }
    modalInput.focus();
    modalInput.select();
  }

  function closeModal() {
    modal.hidden = true;
    modalCb = null;
    modalInput.value = "";
  }

  function submitModal() {
    if (!modalCb) return;
    var v = modalInput.value.trim();
    if (!v) { modalTip.textContent = tr("名称不能为空"); return; }
    if (/[\\/:*?"<>|]/.test(v)) { modalTip.textContent = tr("不能包含 \\ / : * ? \" < > |"); return; }
    var cb = modalCb;
    closeModal();
    cb(v);
  }

  document.getElementById("modalOk").addEventListener("click", submitModal);
  document.getElementById("modalCancel").addEventListener("click", closeModal);
  modal.addEventListener("mousedown", function (ev) {
    if (ev.target === modal) closeModal();
  });
  modalInput.addEventListener("keydown", function (ev) {
    if (ev.isComposing || ev.keyCode === 229) return;
    if (ev.key === "Enter") { ev.preventDefault(); submitModal(); }
  });

  /* ---------------- toolbar ---------------- */

  document.querySelectorAll(".act").forEach(function (b) {
    b.addEventListener("click", function () {
      var a = b.dataset.action;
      if (a === "add") post("addfiles");
      else if (a === "folder") post("addfolder");
      else if (a === "rescan") requestRescan();
      else if (a === "newfolder") {
        promptModal("新建文件夹", "", trf("创建在 {0} 下，之后把图标拖进去", state.vault || tr("快捷方式仓库")), function (v) {
          post("mkdir", v);
        });
      } else if (a === "suggest") openSuggest();
      else if (a === "settings") openSettings();
      else if (a === "close") post("close");
    });
  });

  var GROUP_RULES = [
    { name: "游戏", words: ["steam", "steamapps", "epic games", "ubisoft", "riot", "valorant", "无畏契约", "米哈游", "鹰角", "明日方舟", "绝区零", "极限国度", "极限竞速", "forza", "pcl", "minecraft", "simhub", "moza", "神力科莎", "assetto", "pcsx2", "undertale", "hollow knight", "kerbal", "饥荒", "civilization", "sid meier", "galgame", "pvz", "paradox", "electronic arts", "ea desktop", "ea app", "euro truck", "truck simulator", "赛车"] },
    { name: "设计摄影", words: ["adobe", "photoshop", "lightroom", "bridge", "dng", "imageglass", "digikam", "topaz", "sequator", "ptgui", "blackmagic", "davinci", "tamron", "imaging edge", "jxr", "blender", "gimp", "inkscape", "krita"] },
    { name: "网络", words: ["firefox", "edge", "chrome", "telegram", "tor browser", "clash", "watt toolkit", "tailscale", "motrix", "github 下载器", "百度网盘", "夸克", "迅雷", "城通", "onedrive", "加速器"] },
    { name: "开发", words: ["pycharm", "deveco", "android studio", "git", "github desktop", "node.js", "python", "anaconda", "idle", "vim", "powershell", "command prompt", "docker", "postman", "insomnia", "vs code", "visual studio", "java", "arduino", "plugin", "sql", "terminal"] },
    { name: "AI 工具", words: ["lm studio", "ollama", "chatbox", "sillytavern", "cc switch", "claude", "qwen", "deepseek", "comfyui", "stable diffusion", "llama"] },
    { name: "影音", words: ["potplayer", "vlc", "obs studio", "audacity", "handbrake", "music", "spotify", "网易云", "mp3tag", "music center", "foobar", "losslesscut"] },
    { name: "办公学习", words: ["office", "onlyoffice", "wps", "微信", "qq", "学而思", "calibre", "e-book", "zoom", "腾讯会议", "钉钉", "pdf"] },
    { name: "系统工具", words: ["7-zip", "keepass", "everything", "powertoys", "sharex", "autohotkey", "disk cleanup", "control panel", "task manager", "registry", "computer management", "event viewer", "character map", "services", "system information", "resource monitor", "performance monitor", "odbc", "defender", "task scheduler", "dfrgui", "component services", "memory diagnostics", "print management", "recoverydrive", "security configuration", "iscsi", "remote desktop"] }
  ];
  var suggestGroups = [];

  function buildSuggestions() {
    var buckets = {};
    GROUP_RULES.forEach(function (r) { buckets[r.name] = []; });
    state.entries.forEach(function (e) {
      if (e.source !== "vault" || e.group) return;
      var text = (e.name + " " + e.path).toLowerCase();
      for (var i = 0; i < GROUP_RULES.length; i++) {
        var r = GROUP_RULES[i];
        for (var j = 0; j < r.words.length; j++) {
          if (text.indexOf(r.words[j]) >= 0) {
            buckets[r.name].push(e);
            return;
          }
        }
      }
    });
    return GROUP_RULES.map(function (r) {
      return { name: r.name, entries: buckets[r.name] };
    }).filter(function (g) { return g.entries.length >= 2; });
  }

  function openSuggest() {
    var groups = buildSuggestions();
    if (!groups.length) { toast(tr("没有可以建议分组的项目")); return; }
    suggestGroups = groups;
    suggestList.innerHTML = "";
    groups.forEach(function (g, idx) {
      var row = document.createElement("label");
      row.className = "suggest-row";
      var cb = document.createElement("input");
      cb.type = "checkbox";
      cb.checked = true;
      cb.dataset.idx = idx;
      var info = document.createElement("div");
      info.className = "suggest-info";
      var name = document.createElement("div");
      name.className = "suggest-name";
      name.textContent = tr(g.name);
      var count = document.createElement("b");
      count.textContent = g.entries.length;
      name.appendChild(count);
      var apps = document.createElement("div");
      apps.className = "suggest-apps";
      apps.textContent = g.entries.map(function (e) { return e.name; }).join(LANG === "en" ? ", " : "、");
      info.appendChild(name); info.appendChild(apps);
      row.appendChild(cb); row.appendChild(info);
      suggestList.appendChild(row);
    });
    suggestModal.hidden = false;
    if (!reduced && window.anime) {
      anime.animate(suggestModal.querySelector(".modal-box"), {
        opacity: [0, 1], scale: [0.95, 1], y: [10, 0], duration: 180, easing: "easeOutCubic"
      });
    }
  }

  function closeSuggest() { suggestModal.hidden = true; suggestGroups = []; }

  document.getElementById("suggestCancel").addEventListener("click", closeSuggest);
  document.getElementById("suggestApply").addEventListener("click", function () {
    var payload = [];
    suggestGroups.forEach(function (g, idx) {
      var cb = suggestList.querySelector('input[data-idx="' + idx + '"]');
      if (!cb || !cb.checked) return;
      payload.push(tr(g.name) + String.fromCharCode(9) + g.entries.map(function (e) { return e.path; }).join(String.fromCharCode(9)));
    });
    if (!payload.length) { toast(tr("没有勾选任何分组")); return; }
    post("applygroups", "", payload.join(String.fromCharCode(10)));
    closeSuggest();
    toast(tr("正在按建议分组…"));
  });
  suggestModal.addEventListener("mousedown", function (ev) {
    if (ev.target === suggestModal) closeSuggest();
  });

  function updateWinIcon() {
    if (winIcon) winIcon.setAttribute("href", state.fullscreen ? "#i-window" : "#i-full");
  }
  updateWinIcon();

  document.getElementById("winBtn").addEventListener("click", function () { post("toggledisplay"); });

  document.querySelector(".top").addEventListener("pointerdown", function (ev) {
    if (ev.button !== 0) return;
    if (ev.target.closest("button, input, .search")) return;
    post("drag");
  });

  function openSettings() {
    setMain.hidden = false;
    setHidden.hidden = true;
    state.hotkeyRecording = false;
    hotkeyAction.textContent = tr("录制");
    hotkeyTextEl.textContent = tr(state.hotkeyText) || tr("未设置");
    document.addEventListener("keydown", function (ev) {
    if (!state.hotkeyRecording) return;
    ev.preventDefault();
    ev.stopPropagation();
    if (ev.key === "Escape") {
      state.hotkeyRecording = false;
      hotkeyAction.textContent = tr("录制");
      hotkeyTextEl.textContent = tr(state.hotkeyText) || tr("未设置");
      return;
    }
    if (ev.isComposing) return;
    var mods = (ev.shiftKey ? 1 : 0) | (ev.ctrlKey ? 2 : 0) | (ev.altKey ? 4 : 0);
    if (mods === 0 && (ev.keyCode === 8 || ev.keyCode === 46)) {
      state.hotkeyRecording = false;
      hotkeyAction.textContent = tr("保存…");
      post("sethotkey", "0|0");
      return;
    }
    if (mods === 0) { hotkeyTextEl.textContent = tr("需要 Ctrl/Alt/Shift"); return; }
    var vk = ev.keyCode;
    if (!vk || vk === 16 || vk === 17 || vk === 18 || vk === 91 || vk === 92 || vk === 93) return;
    state.hotkeyRecording = false;
    hotkeyAction.textContent = tr("保存…");
    post("sethotkey", mods + "|" + vk);
  }, true);

  setModal.querySelectorAll('input[name="display"]').forEach(function (r) {
      r.checked = r.value === state.display;
    });
    post("hiddenlist");
    setModal.hidden = false;
    if (!reduced && window.anime) {
      anime.animate(setModal.querySelector(".modal-box"), {
        opacity: [0, 1], scale: [0.95, 1], y: [10, 0], duration: 180, easing: "easeOutCubic"
      });
    }
  }

  function closeSettings() {
    setModal.hidden = true;
    state.hotkeyRecording = false;
    hotkeyAction.textContent = tr("录制");
  }

  setModal.addEventListener("mousedown", function (ev) {
    if (ev.target === setModal) closeSettings();
  });
  document.getElementById("setClose").addEventListener("click", closeSettings);
  document.getElementById("hiddenEntry").addEventListener("click", function () {
    setMain.hidden = true;
    setHidden.hidden = false;
    post("hiddenlist");
  });
  document.getElementById("hiddenBack").addEventListener("click", function () {
    setMain.hidden = false;
    setHidden.hidden = true;
  });
  document.getElementById("hotkeyRow").addEventListener("click", function () {
    if (state.hotkeyRecording) return;
    state.hotkeyRecording = true;
    hotkeyAction.textContent = tr("按键…");
    hotkeyTextEl.textContent = "…";
  });
  document.getElementById("setRestart").addEventListener("click", function () { post("restart"); });
  document.getElementById("restoreHidden").addEventListener("click", function () {
    post("unhideall");
    toast(tr("已恢复所有隐藏项目"));
    renderHidden([]);
  });

  function renderHidden(items) {
    var box = document.getElementById("hiddenList");
    hiddenCount.textContent = (items || []).length;
    box.innerHTML = "";
    if (!items || !items.length) {
      box.innerHTML = '<div class="hidden-empty">' + esc(tr("没有隐藏的项目")) + '</div>';
      return;
    }
    items.forEach(function (it) {
      var row = document.createElement("div");
      row.className = "hidden-row";
      var name = document.createElement("span");
      name.className = "hidden-name";
      name.textContent = it.name;
      name.title = it.path;
      var btn = document.createElement("button");
      btn.textContent = tr("恢复");
      btn.addEventListener("click", function () {
        post("unhide", it.path);
        row.remove();
        toast(trf("已恢复「{0}」", it.name));
        if (!box.querySelector(".hidden-row")) renderHidden([]);
      });
      row.appendChild(name);
      row.appendChild(btn);
      box.appendChild(row);
    });
  }
  document.addEventListener("keydown", function (ev) {
    if (!state.hotkeyRecording) return;
    ev.preventDefault();
    ev.stopPropagation();
    if (ev.key === "Escape") {
      state.hotkeyRecording = false;
      hotkeyAction.textContent = tr("录制");
      hotkeyTextEl.textContent = tr(state.hotkeyText) || tr("未设置");
      return;
    }
    if (ev.isComposing) return;
    var mods = (ev.shiftKey ? 1 : 0) | (ev.ctrlKey ? 2 : 0) | (ev.altKey ? 4 : 0);
    if (mods === 0 && (ev.keyCode === 8 || ev.keyCode === 46)) {
      state.hotkeyRecording = false;
      hotkeyAction.textContent = tr("保存…");
      post("sethotkey", "0|0");
      return;
    }
    if (mods === 0) { hotkeyTextEl.textContent = tr("需要 Ctrl/Alt/Shift"); return; }
    var vk = ev.keyCode;
    if (!vk || vk === 16 || vk === 17 || vk === 18 || vk === 91 || vk === 92 || vk === 93) return;
    state.hotkeyRecording = false;
    hotkeyAction.textContent = tr("保存…");
    post("sethotkey", mods + "|" + vk);
  }, true);

  setModal.querySelectorAll('input[name="display"]').forEach(function (r) {
    r.addEventListener("change", function () {
      state.display = r.value;
      post("setdisplay", r.value);
      toast(tr("已保存，下次启动生效"));
    });
  });

  document.getElementById("back").addEventListener("click", exitFolder);

  function requestRescan() {
    state.scanning = true;
    skeletons(36);
    updateStats();
    post("rescan");
  }

  /* ---------------- keyboard ---------------- */

  document.addEventListener("keydown", function (ev) {
    if (ev.isComposing || ev.keyCode === 229) return;
    var typing = document.activeElement === q;

    if (ev.key === "Escape") {
      if (!menu.hidden) { closeMenu(); return; }
      if (!suggestModal.hidden) { closeSuggest(); return; }
      if (!confirmModal.hidden) { closeConfirm(); return; }
      if (!modal.hidden) { closeModal(); return; }
      if (!setModal.hidden) {
        if (!setHidden.hidden) { setMain.hidden = false; setHidden.hidden = true; }
        else closeSettings();
        return;
      }
      if (state.openFolder !== null) { exitFolder(); return; }
      if (typing && q.value) {
        q.value = ""; state.query = ""; clearQ.hidden = true; updateNames(); applyFilter(true);
        return;
      }
      post("close");
      return;
    }
    if (ev.key === "Enter" && !typing) {
      ev.preventDefault();
      launchFirstVisible();
      return;
    }
    if (ev.key === "ArrowDown" && !typing) { ev.preventDefault(); moveDirection("down"); }
    else if (ev.key === "ArrowUp" && !typing) { ev.preventDefault(); moveDirection("up"); }
    else if (ev.key === "ArrowLeft" && !typing) { ev.preventDefault(); moveDirection("left"); }
    else if (ev.key === "ArrowRight" && !typing) { ev.preventDefault(); moveDirection("right"); }
    else if ((ev.ctrlKey && ev.key.toLowerCase() === "f") || ev.key === "/") {
      ev.preventDefault();
      q.focus();
      q.select();
    } else if (!typing && ev.key.length === 1 && !ev.ctrlKey && !ev.altKey && !ev.metaKey) {
      q.focus();
      q.value += ev.key;
      q.dispatchEvent(new Event("input"));
      ev.preventDefault();
    }
  });

  q.addEventListener("blur", function () {
    if (!q.value) {
      state.query = "";
      updateNames();
      applyFilter(true);
    }
  });

  /* ---------------- confirm ---------------- */

  var confirmCb = null;

  function confirmAction(title, text, okLabel, cb) {
    document.getElementById("confirmTitle").textContent = tr(title);
    document.getElementById("confirmText").textContent = text;
    document.getElementById("confirmOk").textContent = tr(okLabel || "确定");
    confirmCb = cb;
    confirmModal.hidden = false;
    if (!reduced && window.anime) {
      anime.animate(confirmModal.querySelector(".modal-box"), {
        opacity: [0, 1], scale: [0.95, 1], y: [10, 0], duration: 170, easing: "easeOutCubic"
      });
    }
  }

  function closeConfirm() {
    confirmModal.hidden = true;
    confirmCb = null;
  }

  document.getElementById("confirmOk").addEventListener("click", function () {
    var cb = confirmCb;
    closeConfirm();
    if (cb) cb();
  });
  document.getElementById("confirmCancel").addEventListener("click", closeConfirm);
  confirmModal.addEventListener("mousedown", function (ev) {
    if (ev.target === confirmModal) closeConfirm();
  });

  /* ---------------- toast ---------------- */

  var toastTimer = null;
  function toast(text, actionLabel, actionCb) {
    toastText.textContent = tr(text);
    if (actionLabel) {
      toastAction.textContent = tr(actionLabel);
      toastAction.hidden = false;
      toastAction.onclick = function () {
        hideToast();
        actionCb();
      };
    } else {
      toastAction.hidden = true;
      toastAction.onclick = null;
    }
    toastEl.hidden = false;
    clearTimeout(toastTimer);
    if (!reduced && window.anime) {
      anime.animate(toastEl, { opacity: [0, 1], y: [8, 0], duration: 220, easing: "easeOutCubic" });
    }
    toastTimer = setTimeout(hideToast, actionLabel ? 5000 : 2000);
  }

  function hideToast() {
    clearTimeout(toastTimer);
    if (reduced || !window.anime) { toastEl.hidden = true; return; }
    anime.animate(toastEl, { opacity: 0, y: 6, duration: 200, easing: "easeInQuad",
      complete: function () { toastEl.hidden = true; } });
  }

  /* ---------------- host messages ---------------- */

  function handle(msg) {
    if (msg.type === "entries") {
      state.scanning = false;
      render(msg.entries || [], msg.folders || [], !!msg.quiet);
      if (!state.firstRender) {
        state.firstRender = true;
        post("first-render");
      }
      setTimeout(updateChips, 30);
      if (msg.notice) toast(msg.notice);
    } else if (msg.type === "icons") {
      (msg.items || []).forEach(function (it) { setIcon(it.id, it.icon); });
    } else if (msg.type === "scan") {
      state.scanning = true;
      skeletons(36);
    } else if (msg.type === "hidden") {
      renderHidden(msg.items || []);
    } else if (msg.type === "hotkey") {
      state.hotkeyRecording = false;
      hotkeyAction.textContent = tr("录制");
      if (msg.ok) {
        state.hotkeyText = msg.text || tr("未设置");
        hotkeyTextEl.textContent = state.hotkeyText;
        toast(trf("快捷键：{0}", state.hotkeyText));
      } else {
        hotkeyTextEl.textContent = tr(state.hotkeyText) || tr("未设置");
        toast(msg.error || tr("快捷键被占用"));
      }
    } else if (msg.type === "display") {
      if (msg.display) state.display = msg.display;
      if (typeof msg.fullscreen === "boolean") state.fullscreen = msg.fullscreen;
      updateWinIcon();
      var radio = setModal.querySelector('input[name="display"][value="' + state.display + '"]');
      if (radio) radio.checked = true;
    } else if (msg.type === "settings") {
      if (msg.lang) setLang(msg.lang);
      if (msg.display) {
        state.display = msg.display;
        state.fullscreen = (msg.display === "fullscreen");
        updateWinIcon();
      }
      if (msg.hotkeyText) state.hotkeyText = msg.hotkeyText;
      if (msg.vault) {
        state.vault = msg.vault;
        var vp = document.getElementById("vaultPath");
        if (vp) vp.textContent = msg.vault;
      }
    } else if (msg.type === "reveal") {
      document.body.classList.add("booted");
    } else if (msg.type === "toast") {
      toast(msg.text);
    } else if (msg.type === "order") {
      state.order = msg.map || {};
    } else if (msg.type === "config") {
      if (msg.error) toast(msg.error);
    }
  }

  if (bridge) {
    bridge.addEventListener("message", function (ev) {
      var data = ev.data;
      if (typeof data === "string") {
        try { data = JSON.parse(data); } catch (e) { return; }
      }
      handle(data);
    });
    post("ready");
  } else {
    // Browser preview (index.html opened directly): sample data.
    if (location.hash.indexOf("lang=en") >= 0) setLang("en");
    var names = ["Photoshop", "Lightroom", "LM Studio", "PyCharm", "Obsidian", "Telegram",
      "Firefox", "KeePass", "ImageGlass", "LosslessCut", "GitHub Desktop", "Clash",
      "Sequator", "7-Zip", "OBS Studio", "Steam", "Spotify", "VS Code", "Terminal",
      "Figma", "Notion", "Discord", "Blender", "Audacity", "HandBrake", "VLC",
      "GIMP", "Inkscape", "Krita", "Docker", "Postman", "Insomnia", "Zeal",
      "Everything", "PowerToys", "ShareX", "AutoHotkey", "Node.js", "Python",
      "claude-history", "bash-atlas", "linux-dojo", "tiny-vm", "gpx-fix",
      "english-vibe", "coach", "photo-tools", "ghdl"];
    var designGroup = LANG === "en" ? "Design" : "设计";
    var devGroup = LANG === "en" ? "Development" : "开发";
    var sample = names.map(function (n, i) {
      return {
        id: i, name: n,
        path: "C:\\Apps\\" + n,
        kind: i % 7 === 0 ? "web" : i % 11 === 0 ? "script" : "app",
        source: i >= 39 && i <= 42 ? "project" : i < 34 ? "vault" : "installed",
        group: i < 6 ? designGroup : (i >= 6 && i < 12 ? devGroup : "")
      };
    });
    render(sample, [devGroup, designGroup], false);
    document.body.classList.add("booted");
    setTimeout(updateChips, 30);
    if (location.hash.indexOf("settings") >= 0) setTimeout(openSettings, 80);
    if (location.hash.indexOf("suggest") >= 0) setTimeout(openSuggest, 80);
  }
})();
