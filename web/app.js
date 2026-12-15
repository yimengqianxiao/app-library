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
  var emptyActions = document.getElementById("emptyActions");
  var emptyBackWrap = document.getElementById("emptyBackWrap");
  var dragHint = document.getElementById("dragHint");
  var extOverlay = document.getElementById("extOverlay");
  var extText = document.getElementById("extText");
  var coach = document.getElementById("coach");
  var coachSpot = document.getElementById("coachSpot");
  var coachCard = document.getElementById("coachCard");
  var coachStepEl = document.getElementById("coachStep");
  var coachTitle = document.getElementById("coachTitle");
  var coachText = document.getElementById("coachText");
  var coachNext = document.getElementById("coachNext");
  var coachSkip = document.getElementById("coachSkip");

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
    vault: "",
    language: "auto",
    version: "",
    portable: false,
    configPath: "",
    logsDir: "",
  dataDir: "",
    autostart: false,
    tray: false,
    explorerMenu: false,
    backdrop: "solid",
    backdropUri: null,
    roots: [],
    userScanRequested: false,
    suggestPrompted: false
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

  function displayName(e) {
    return (e && (e.alias || e.name)) || "";
  }

  var PINYIN_CHARS = {
    "微": "w", "信": "x", "钉": "d", "腾": "t", "讯": "x", "会": "h", "议": "y", "网": "w",
    "易": "y", "云": "y", "音": "y", "乐": "y", "百": "b", "度": "d", "盘": "p", "夸": "k",
    "克": "k", "迅": "x", "雷": "l", "哔": "b", "哩": "l", "淘": "t", "宝": "b", "支": "z",
    "付": "f", "抖": "d", "小": "x", "红": "h", "书": "s", "知": "z", "乎": "h", "爱": "a",
    "奇": "q", "艺": "y", "优": "y", "酷": "k", "学": "x", "习": "x", "办": "b", "公": "g",
    "视": "s", "频": "p", "浏": "l", "览": "l", "器": "q", "计": "j", "算": "s", "机": "j",
    "记": "j", "事": "s", "本": "b", "画": "h", "图": "t", "设": "s", "置": "z", "控": "k",
    "制": "z", "面": "m", "板": "b", "任": "r", "务": "w", "管": "g", "理": "l", "文": "w",
    "件": "j", "资": "z", "源": "y", "终": "z", "端": "d", "命": "m", "令": "l", "提": "t",
    "示": "s", "符": "f", "应": "y", "用": "y", "商": "s", "店": "d", "照": "z", "片": "p",
    "相": "x", "日": "r", "历": "l", "时": "s", "钟": "z", "天": "t", "气": "q", "地": "d",
    "邮": "y", "游": "y", "戏": "x", "开": "k", "发": "f", "工": "g", "具": "j", "系": "x",
    "统": "t", "络": "l", "影": "y", "像": "x", "桌": "z", "启": "q", "动": "d", "更": "g",
    "新": "x", "卸": "x", "载": "z", "帮": "b", "助": "z", "退": "t", "出": "c", "登": "d",
    "录": "l", "账": "z", "户": "h", "银": "y", "行": "h", "聊": "l", "电": "d", "子": "z",
    "表": "b", "格": "g", "幻": "h", "灯": "d", "媒": "m", "体": "t", "播": "b", "放": "f",
    "截": "j", "屏": "p", "压": "y", "缩": "s", "解": "j", "安": "a", "装": "z", "软": "r",
    "硬": "y", "式": "s", "化": "h", "清": "q", "上": "s", "下": "x", "链": "l", "接": "j",
    "快": "k", "捷": "j", "方": "f", "目": "m", "夹": "j", "库": "k", "选": "x", "择": "z",
    "粘": "z", "贴": "t", "保": "b", "存": "c", "删": "s", "除": "c", "重": "c", "名": "m",
    "搜": "s", "索": "s", "全": "q", "部": "b", "项": "x", "高": "g", "级": "j", "内": "n"
  };
  var PINYIN_PHRASES = [
    ["微信", "weixin"], ["腾讯会议", "tengxunhuiyi"], ["腾讯视频", "tengxunshipin"], ["腾讯", "tengxun"],
    ["钉钉", "dingding"], ["网易云音乐", "wangyiyunyinyue"], ["网易云", "wangyiyun"], ["百度网盘", "baiduwangpan"],
    ["百度", "baidu"], ["夸克", "kuake"], ["迅雷", "xunlei"], ["哔哩哔哩", "bilibili"], ["哔哩", "bili"],
    ["淘宝", "taobao"], ["支付宝", "zhifubao"], ["抖音", "douyin"], ["小红书", "xiaohongshu"], ["知乎", "zhihu"],
    ["爱奇艺", "aiqiyi"], ["优酷", "youku"], ["QQ音乐", "qqyinyue"], ["文件资源管理器", "wenjianziyuanguanliqi"],
    ["资源管理器", "ziyuanguanliqi"], ["任务管理器", "renwuguanliqi"], ["控制面板", "kongzhimianban"],
    ["命令提示符", "minglingtishifu"], ["计算器", "jisuanqi"], ["记事本", "jishiben"], ["画图", "huatu"],
    ["设置", "shezhi"], ["照片", "zhaopian"], ["应用商店", "yinyongshangdian"], ["浏览器", "liulanqi"],
    ["游戏", "youxi"], ["开发", "kaifa"], ["工具", "gongju"], ["设计", "sheji"], ["网络", "wangluo"],
    ["影音", "yingyin"], ["办公", "bangong"], ["学习", "xuexi"], ["系统", "xitong"], ["终端", "zhongduan"],
    ["音乐", "yinyue"], ["视频", "shipin"], ["图片", "tupian"], ["播放器", "bofangqi"], ["压缩", "yasuo"],
    ["解压", "jieya"], ["截图", "jietu"], ["录屏", "luping"], ["卸载", "xiezai"]
  ];

  function pinyinOf(text) {
    var initials = "";
    for (var i = 0; i < text.length; i++) {
      var ch = text.charAt(i);
      if (PINYIN_CHARS[ch]) initials += PINYIN_CHARS[ch];
      else if (/[a-z0-9]/i.test(ch)) initials += ch.toLowerCase();
    }
    var full = "";
    for (var j = 0; j < PINYIN_PHRASES.length; j++) {
      if (text.indexOf(PINYIN_PHRASES[j][0]) >= 0) full += " " + PINYIN_PHRASES[j][1];
    }
    return (initials + " " + full).trim();
  }

  function scoreField(query, s, allowFuzzy) {
    if (!s) return -1;
    var idx = s.indexOf(query);
    if (idx >= 0) return 100 - Math.min(idx, 40) + (idx === 0 ? 20 : 0);
    if (!allowFuzzy) return -1;
    var qi = 0, score = 0, last = -1, streak = 0;
    for (var i = 0; i < s.length && qi < query.length; i++) {
      if (s.charAt(i) === query.charAt(qi)) {
        qi++;
        streak = (i === last + 1) ? streak + 1 : 1;
        score += 4 + streak * 2;
        last = i;
      }
    }
    return qi === query.length ? score - s.length * 0.05 : -1;
  }

  function matchScore(e, query) {
    if (!query) return 0;
    var tokens = query.trim().split(/\s+/).filter(Boolean);
    if (!tokens.length) return 0;
    var name = (e.name || "").toLowerCase();
    var alias = (e.alias || "").toLowerCase();
    var path = (e.path || "").toLowerCase();
    var py = e._py != null ? e._py : (e._py = pinyinOf((e.name || "") + " " + (e.alias || "")).toLowerCase());
    var fields = [
      { s: alias || name, fuzzy: true, bonus: 14 },
      { s: name, fuzzy: true, bonus: 8 },
      { s: py, fuzzy: true, bonus: 2 },
      { s: path, fuzzy: false, bonus: 0 }
    ];
    var total = 0;
    for (var t = 0; t < tokens.length; t++) {
      var best = -1;
      for (var i = 0; i < fields.length; i++) {
        var sc = scoreField(tokens[t], fields[i].s, fields[i].fuzzy);
        if (sc >= 0) sc += fields[i].bonus;
        if (sc > best) best = sc;
      }
      if (best < 0) return -1;
      total += best;
    }
    return total;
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
    updateSuggestBadge();
    maybeSuggestPrompt();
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
    t.title = e.path + "  ·  " + tr(kindLabel(e.kind)) + (e.alias ? "  ·  " + e.name : "");
    t.style.opacity = reduced ? "1" : "0";

    var pal = paletteOf(e.name);
    t.innerHTML =
      '<div class="icon" style="--c1:' + pal[0] + ";--c2:" + pal[1] + '">' +
        '<span class="letter">' + esc(displayName(e).charAt(0) || "?") + "</span>" +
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

  function showDragHint(d) {
    if (!dragHint) return;
    var text;
    if (d.kind === "entry" && d.e) {
      if (state.openFolder !== null) {
        text = tr("拖到顶部「移出」区域移出文件夹 · 拖到图标之间调整顺序");
      } else {
        text = tr("拖到文件夹中间归类 · 拖到其它图标之间或边缘排序");
      }
    } else {
      text = tr("拖动文件夹到其它位置调整顺序");
    }
    dragHint.textContent = text;
    dragHint.hidden = false;
  }

  function hideDragHint() {
    if (dragHint) dragHint.hidden = true;
  }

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
      showDragHint(d);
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
    hideDragHint();
    if (!d.moved) return;

    suppressClick = true;
    setTimeout(function () { suppressClick = false; }, 350);
    if (d.orderDirty && d.canReorder) commitOrder();

    if (!d.target) return;
    if (d.target === dropOut || d.target === crumb) {
      if (d.kind === "entry" && d.e) post("move", d.e.path, "");
    } else if (d.kind === "entry" && d.e) {
      post("move", d.e.path, d.target.dataset.folder);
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
    var qq = state.query;
    Object.keys(state.tiles).forEach(function (id) {
      var e = state.byId[id];
      if (!e) return;
      var el = state.tiles[id].querySelector(".name");
      var label = displayName(e);
      el.innerHTML = qq ? highlightName(label, qq) : esc(label);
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

  function highlightName(text, query) {
    var lower = text.toLowerCase();
    if (lower.indexOf(query) >= 0) return highlight(text, query);
    var token = query.split(/\s+/)[0];
    if (token && lower.indexOf(token) >= 0) return highlight(text, token);
    // subsequence highlight
    var qi = 0, out = "";
    for (var i = 0; i < text.length && qi < token.length; i++) {
      if (lower.charAt(i) === token.charAt(qi)) {
        out += "<mark>" + esc(text.charAt(i)) + "</mark>";
        qi++;
      } else {
        out += esc(text.charAt(i));
      }
    }
    if (qi < token.length) return esc(text);
    return out + esc(text.slice(i));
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
    return matchScore(e, qq) >= 0;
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
    emptyActions.hidden = true;
    emptyBackWrap.hidden = true;
    if (!empty.hidden) {
      var bareRoot = state.openFolder === null && !state.query && state.category === "全部";
      if (state.query) {
        emptyText.textContent = trf("没有找到「{0}」", state.query);
        emptyHint.textContent = tr("换一个关键词，或按 Esc 关闭");
      } else if (state.openFolder !== null) {
        emptyText.textContent = trf("「{0}」还是空的", state.openFolder);
        emptyHint.textContent = tr("回到上一层，把图标拖到这个文件夹上，或直接拖文件进来");
        emptyBackWrap.hidden = false;
      } else if (!state.entries.length && bareRoot) {
        emptyText.textContent = tr("库还是空的");
        emptyHint.textContent = tr("从开始菜单导入，或把文件/文件夹拖进窗口（会复制进仓库）");
        emptyActions.hidden = false;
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
      items.push(["alias", spec.entry.alias ? "修改别名" : "设置别名", "edit", false]);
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
    else if (action === "alias") {
      promptModal("设置别名", e.alias || "", tr("别名会显示在图标下方，并参与搜索；留空可清除别名"), function (v) {
        post("setalias", e.path, v);
      }, true);
    }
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
  var modalAllowEmpty = false;

  function promptModal(title, initial, tip, cb, allowEmpty) {
    modalTitle.textContent = tr(title);
    modalInput.value = initial || "";
    modalTip.textContent = tr(tip || "");
    modalCb = cb;
    modalAllowEmpty = !!allowEmpty;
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
    modalAllowEmpty = false;
    modalInput.value = "";
  }

  function submitModal() {
    if (!modalCb) return;
    var v = modalInput.value.trim();
    if (!v && !modalAllowEmpty) { modalTip.textContent = tr("名称不能为空"); return; }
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
      else if (a === "help") startCoach(true);
      else if (a === "settings") openSettings();
      else if (a === "close") post("close");
    });
  });

  document.getElementById("emptyImportStart").addEventListener("click", function () { post("importstart"); });
  document.getElementById("emptyAddFiles").addEventListener("click", function () { post("addfiles"); });
  document.getElementById("emptyOpenVault").addEventListener("click", function () { post("openvault"); });
  document.getElementById("emptyBack").addEventListener("click", exitFolder);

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
    hotkeyTextEl.textContent = state.hotkeyText ? (LANG === "en" ? state.hotkeyText : tr(state.hotkeyText)) : tr("未设置");
    syncSettingsUI();
    post("hiddenlist");
    post("roots");
    setModal.hidden = false;
    if (!reduced && window.anime) {
      anime.animate(setModal.querySelector(".modal-box"), {
        opacity: [0, 1], scale: [0.95, 1], y: [10, 0], duration: 180, easing: "easeOutCubic"
      });
    }
  }

  function modeLabel(mode) {
    if (mode === "vault") return tr("仓库");
    if (mode === "programs") return tr("开始菜单");
    if (mode === "projects") return tr("项目");
    return tr("目录");
  }

  function renderRoots() {
    var box = document.getElementById("rootsList");
    if (!box) return;
    box.innerHTML = "";
    (state.roots || []).forEach(function (r) {
      var row = document.createElement("div");
      row.className = "root-row";
      var cb = document.createElement("input");
      cb.type = "checkbox";
      cb.checked = !!r.enabled;
      cb.disabled = r.mode === "vault";
      cb.title = r.mode === "vault" ? tr("快捷方式仓库（不可停用）") : tr("启用或停用这个目录");
      cb.addEventListener("change", function () { post("toggleroot", String(r.index)); });
      var info = document.createElement("div");
      info.className = "root-info";
      var top = document.createElement("div");
      top.className = "root-name";
      top.textContent = r.name + " · " + modeLabel(r.mode);
      if (!r.exists) {
        var warn = document.createElement("span");
        warn.className = "root-warn";
        warn.textContent = tr("目录不存在");
        top.appendChild(warn);
      }
      var p = document.createElement("div");
      p.className = "root-path";
      p.textContent = r.path;
      p.title = r.path;
      info.appendChild(top);
      info.appendChild(p);
      row.appendChild(cb);
      row.appendChild(info);
      if (r.mode !== "vault") {
        var rm = document.createElement("button");
        rm.type = "button";
        rm.className = "root-remove";
        rm.title = tr("移除");
        rm.textContent = "×";
        rm.addEventListener("click", function () { post("removeroot", String(r.index)); });
        row.appendChild(rm);
      }
      box.appendChild(row);
    });
    if (!box.children.length) {
      box.innerHTML = '<div class="hidden-empty">' + esc(tr("没有扫描目录")) + '</div>';
    }
  }

  function syncSettingsUI() {
    setModal.querySelectorAll('input[name="display"]').forEach(function (r) {
      r.checked = r.value === state.display;
    });
    var langSel = document.getElementById("langSelect");
    if (langSel) langSel.value = state.language || "auto";
    var ca = document.getElementById("chkAutostart");
    var ct = document.getElementById("chkTray");
    var cb = document.getElementById("chkBackdrop");
    var ce = document.getElementById("chkExplorer");
    if (ca) ca.checked = !!state.autostart;
    if (ct) ct.checked = !!state.tray;
    if (cb) cb.checked = state.backdrop === "desktop";
    if (ce) ce.checked = !!state.explorerMenu;
    var ver = document.getElementById("appVersion");
    if (ver) ver.textContent = state.version ? "v" + state.version : "";
    var vp = document.getElementById("vaultPath");
    if (vp) vp.textContent = state.vault || tr("未配置");
    var paths = document.getElementById("setPaths");
    if (paths) {
      paths.textContent = trf("配置文件：{0} · 数据目录：{1}（{2}）", state.configPath || "-", state.dataDir || state.logsDir || "-", state.portable ? tr("便携版") : tr("标准安装"));
    }
    renderRoots();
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
      hotkeyTextEl.textContent = state.hotkeyText ? (LANG === "en" ? state.hotkeyText : tr(state.hotkeyText)) : tr("未设置");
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

  var langSel = document.getElementById("langSelect");
  if (langSel) langSel.addEventListener("change", function () {
    state.language = langSel.value;
    post("setlanguage", langSel.value);
  });
  function bindCheck(id, cmd) {
    var el = document.getElementById(id);
    if (!el) return;
    el.addEventListener("change", function () {
      post(cmd, el.checked ? "1" : "0");
    });
  }
  bindCheck("chkAutostart", "setautostart");
  bindCheck("chkTray", "settray");
  bindCheck("chkExplorer", "setexplorer");
  var chkBackdrop = document.getElementById("chkBackdrop");
  if (chkBackdrop) chkBackdrop.addEventListener("change", function () {
    post("setbackdrop", chkBackdrop.checked ? "desktop" : "solid");
  });
  document.getElementById("vaultOpen").addEventListener("click", function () { post("openvault"); });
  document.getElementById("vaultChange").addEventListener("click", function () { post("changevault"); });
  document.getElementById("rootAdd").addEventListener("click", function () { post("addfolder"); });
  document.getElementById("rootStart").addEventListener("click", function () { post("importstart"); });
  document.getElementById("setLogs").addEventListener("click", function () { post("openlogs"); });
  document.getElementById("setGuide").addEventListener("click", function () {
    closeSettings();
    startCoach(true);
  });

  document.getElementById("back").addEventListener("click", exitFolder);

  function requestRescan() {
    state.userScanRequested = true;
    state.scanning = true;
    skeletons(36);
    updateStats();
    post("rescan");
  }

  /* ---------------- backdrop ---------------- */

  function applyBackdrop(mode, uri) {
    var useDesktop = mode === "desktop" && !!uri;
    state.backdrop = useDesktop ? "desktop" : "solid";
    state.backdropUri = useDesktop ? uri : null;
    if (useDesktop) {
      document.body.classList.add("has-backdrop");
      document.documentElement.style.setProperty("--backdrop-url", 'url("' + String(uri).replace(/"/g, "%22") + '")');
    } else {
      document.body.classList.remove("has-backdrop");
      document.documentElement.style.removeProperty("--backdrop-url");
    }
    var cb = document.getElementById("chkBackdrop");
    if (cb) cb.checked = useDesktop;
  }

  /* ---------------- external drag & drop ---------------- */

  var extFolder = null;

  function clearExtFolder() {
    document.querySelectorAll(".folder-tile.drop-target").forEach(function (t) {
      t.classList.remove("drop-target");
    });
    extFolder = null;
  }

  function findFolderAt(x, y) {
    var el = document.elementFromPoint(x, y);
    if (!el || !el.closest) return null;
    var ft = el.closest(".folder-tile");
    if (!ft || ft.classList.contains("hidden")) return null;
    if (state.openFolder !== null) return null;
    return ft;
  }

  function handleExtDrag(msg) {
    if (msg.leave) {
      extOverlay.hidden = true;
      clearExtFolder();
      return;
    }
    var ft = findFolderAt(msg.x, msg.y);
    var folder = ft ? ft.dataset.folder : null;
    if (folder !== extFolder) {
      clearExtFolder();
      if (ft) {
        ft.classList.add("drop-target");
        extFolder = folder;
      }
    }
    extText.textContent = folder
      ? trf("松手导入到文件夹「{0}」（复制，不改原件）", folder)
      : tr("松手导入到快捷方式仓库（复制，不改原件）");
    extOverlay.hidden = false;
  }

  function handleExtDrop(msg) {
    extOverlay.hidden = true;
    var ft = findFolderAt(msg.x, msg.y);
    var group = ft ? ft.dataset.folder : "";
    clearExtFolder();
    var paths = msg.paths || [];
    if (!paths.length) return;
    post("importexternal", group, paths.join("\n"));
  }

  /* ---------------- coach marks ---------------- */

  var COACH_STEPS = [
    { sel: ".search", title: "搜索应用", text: "输入名称、别名、路径或拼音首字母（如 wx）；支持模糊匹配。按 Enter 打开第一个结果，/ 或 Ctrl+F 聚焦搜索。", place: "bottom" },
    { sel: "#chips", title: "分类筛选", text: "按应用 / 网页 / 脚本 / 项目筛选；搜索或切换分类时会临时展开文件夹里的内容。", place: "bottom" },
    { sel: ".actions", title: "工具栏", text: "添加文件会复制进仓库；这里还有添加扫描目录、新建文件夹、刷新、自动分组建议、帮助和设置。", place: "bottom" },
    { sel: ".foot", title: "拖动整理", text: "拖到文件夹中间归类，拖到其它图标之间或边缘排序；文件夹内拖到顶部可移出。外部文件/文件夹直接拖进窗口即可导入。", place: "top" }
  ];
  var coachIndex = 0;

  function storageGet(key) {
    try { return localStorage.getItem(key); } catch (e) { return null; }
  }
  function storageSet(key, val) {
    try { localStorage.setItem(key, val); } catch (e) {}
  }

  function startCoach(force) {
    if (!force && storageGet("applib_tour_seen")) return;
    coachIndex = 0;
    coach.hidden = false;
    showCoachStep();
  }

  function finishCoach() {
    coach.hidden = true;
    storageSet("applib_tour_seen", "1");
  }

  function showCoachStep() {
    if (coachIndex >= COACH_STEPS.length) { finishCoach(); return; }
    var step = COACH_STEPS[coachIndex];
    coachStepEl.textContent = (coachIndex + 1) + " / " + COACH_STEPS.length;
    coachTitle.textContent = tr(step.title);
    coachText.textContent = tr(step.text);
    coachNext.textContent = coachIndex === COACH_STEPS.length - 1 ? tr("完成") : tr("下一步");
    coachSkip.textContent = tr("跳过");
    positionCoach();
  }

  function positionCoach() {
    if (coach.hidden) return;
    var step = COACH_STEPS[coachIndex];
    if (!step) return;
    var target = document.querySelector(step.sel);
    var vw = window.innerWidth, vh = window.innerHeight;
    if (!target) {
      coachSpot.style.display = "none";
      coachCard.style.left = Math.round((vw - 320) / 2) + "px";
      coachCard.style.top = Math.round((vh - 180) / 2) + "px";
      return;
    }
    coachSpot.style.display = "";
    var r = target.getBoundingClientRect();
    var pad = 6;
    var left = Math.max(4, r.left - pad), top = Math.max(4, r.top - pad);
    var width = Math.min(vw - 8 - left, r.width + pad * 2);
    var height = Math.min(vh - 8 - top, r.height + pad * 2);
    coachSpot.style.left = left + "px";
    coachSpot.style.top = top + "px";
    coachSpot.style.width = width + "px";
    coachSpot.style.height = height + "px";
    coachCard.style.visibility = "hidden";
    coachCard.style.left = "0px";
    coachCard.style.top = "0px";
    coachCard.style.display = "block";
    var cw = coachCard.offsetWidth || 320;
    var ch = coachCard.offsetHeight || 170;
    var below = r.bottom + 16;
    var above = r.top - ch - 16;
    var cardTop = (step.place === "top" || below + ch > vh - 10) ? Math.max(10, above) : Math.min(vh - ch - 10, below);
    var cardLeft = Math.min(vw - cw - 12, Math.max(12, r.left + r.width / 2 - cw / 2));
    coachCard.style.left = Math.round(cardLeft) + "px";
    coachCard.style.top = Math.round(cardTop) + "px";
    coachCard.style.visibility = "";
  }

  coachNext.addEventListener("click", function () {
    coachIndex++;
    showCoachStep();
  });
  coachSkip.addEventListener("click", finishCoach);
  window.addEventListener("resize", positionCoach);
  window.addEventListener("scroll", positionCoach, true);

  /* ---------------- suggest badge / prompt ---------------- */

  function updateSuggestBadge() {
    var btn = document.getElementById("suggestBtn");
    if (!btn) return;
    var has = false;
    try { has = state.entries.length > 0 && buildSuggestions().length > 0; } catch (e) { has = false; }
    btn.classList.toggle("has-suggest", has);
  }

  function maybeSuggestPrompt() {
    updateSuggestBadge();
    if (state.suggestPrompted) return;
    if (storageGet("applib_suggest_seen")) return;
    if (state.query || state.openFolder !== null) return;
    var groups = [];
    try { groups = buildSuggestions(); } catch (e) {}
    if (groups.length < 2) return;
    state.suggestPrompted = true;
    storageSet("applib_suggest_seen", "1");
    setTimeout(function () {
      if (!setModal.hidden || !suggestModal.hidden || !confirmModal.hidden || !modal.hidden || !coach.hidden) return;
      if (state.query || state.openFolder !== null) return;
      toast(tr("发现可以自动归类的应用"), tr("查看建议"), function () { openSuggest(); });
    }, 1300);
  }

  /* ---------------- keyboard ---------------- */

  document.addEventListener("keydown", function (ev) {
    if (ev.isComposing || ev.keyCode === 229) return;
    if (!coach.hidden) {
      if (ev.key === "Escape") { ev.preventDefault(); finishCoach(); }
      else if (ev.key === "Enter") { ev.preventDefault(); coachNext.click(); }
      return;
    }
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
    var overlayOpen = !menu.hidden || !suggestModal.hidden || !confirmModal.hidden || !modal.hidden || !setModal.hidden;
    if (overlayOpen) return;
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
        setTimeout(function () {
          if (coach.hidden && setModal.hidden && !storageGet("applib_tour_seen")) startCoach(false);
        }, 900);
      }
      setTimeout(updateChips, 30);
      if (msg.notice) toast(msg.notice);
    } else if (msg.type === "icons") {
      (msg.items || []).forEach(function (it) { setIcon(it.id, it.icon); });
    } else if (msg.type === "scan") {
      if (msg.busy) {
        state.scanning = true;
        if (!msg.quiet) {
          stats.textContent = tr("正在扫描…");
          if (!state.entries.length) skeletons(24);
        }
      } else {
        state.scanning = false;
        var warnings = msg.warnings && msg.warnings.length ? msg.warnings.join(LANG === "en" ? "; " : "；") : "";
        if (msg.error) toast(trf("扫描出错：{0}", msg.error));
        else if (warnings) toast(warnings);
        if (state.userScanRequested) {
          state.userScanRequested = false;
          toast(trf("扫描完成：{0} 项", msg.count || 0));
        }
        if (!state.entries.length) applyFilter(false);
        else updateStats();
        if (!empty.hidden) applyFilter(false);
      }
    } else if (msg.type === "hidden") {
      renderHidden(msg.items || []);
    } else if (msg.type === "hotkey") {
      state.hotkeyRecording = false;
      hotkeyAction.textContent = tr("录制");
      if (msg.ok) {
        state.hotkeyText = msg.text || tr("未设置");
        hotkeyTextEl.textContent = LANG === "en" ? state.hotkeyText : tr(state.hotkeyText);
      } else {
        hotkeyTextEl.textContent = state.hotkeyText ? (LANG === "en" ? state.hotkeyText : tr(state.hotkeyText)) : tr("未设置");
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
      if (msg.language) state.language = msg.language;
      if (msg.display) {
        state.display = msg.display;
        state.fullscreen = (msg.display === "fullscreen");
        updateWinIcon();
      }
      if (msg.hotkeyText) state.hotkeyText = msg.hotkeyText;
      if (msg.hotkeyError) toast(msg.hotkeyError);
      if (typeof msg.vault === "string") state.vault = msg.vault;
      if (typeof msg.version === "string") state.version = msg.version;
      if (typeof msg.portable === "boolean") state.portable = msg.portable;
      if (typeof msg.configPath === "string") state.configPath = msg.configPath;
      if (typeof msg.logsDir === "string") state.logsDir = msg.logsDir;
      if (typeof msg.dataDir === "string") state.dataDir = msg.dataDir;
      if (typeof msg.autostart === "boolean") state.autostart = msg.autostart;
      if (typeof msg.tray === "boolean") state.tray = msg.tray;
      if (typeof msg.explorerMenu === "boolean") state.explorerMenu = msg.explorerMenu;
      if (typeof msg.backdrop === "string") state.backdrop = msg.backdrop;
      if ("backdropUri" in msg) state.backdropUri = msg.backdropUri;
      if (msg.roots) state.roots = msg.roots;
      if (typeof msg.backdrop === "string") applyBackdrop(msg.backdrop, msg.backdropUri);
      if (!setModal.hidden) syncSettingsUI();
    } else if (msg.type === "backdrop") {
      applyBackdrop(msg.mode, msg.uri);
    } else if (msg.type === "language") {
      setLang(msg.lang);
    } else if (msg.type === "reveal") {
      document.body.classList.add("booted");
    } else if (msg.type === "toast") {
      toast(msg.text);
    } else if (msg.type === "op") {
      if (msg.token) {
        var token = msg.token;
        toast(msg.text, tr("撤销"), function () { post("undo", String(token)); });
      } else {
        toast(msg.text);
      }
    } else if (msg.type === "extdrag") {
      handleExtDrag(msg);
    } else if (msg.type === "extdrop") {
      handleExtDrop(msg);
    } else if (msg.type === "opensettings") {
      openSettings();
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
    state.version = "1.1.0";
    state.language = "auto";
    state.vault = "C:\\Users\\Demo\\Documents\\Shortcuts";
    state.configPath = "%APPDATA%\\AppLibrary\\library.cfg";
    state.logsDir = "%LOCALAPPDATA%\\AppLibrary\\logs";
    state.dataDir = "%LOCALAPPDATA%\\AppLibrary";
    state.explorerMenu = true;
    state.tray = true;
    state.roots = [
      { index: 0, path: state.vault, name: "Shortcuts", depth: 2, mode: "vault", enabled: true, exists: true },
      { index: 1, path: "C:\\Users\\Demo\\AppData\\Roaming\\Microsoft\\Windows\\Start Menu\\Programs", name: "Programs", depth: 6, mode: "programs", enabled: true, exists: true }
    ];
    state.hotkeyText = "Ctrl+Alt+Space";
    // Minimal local bridge so drag-to-group / reorder work in the browser preview too.
    bridge = {
      addEventListener: function () {},
      postMessage: function (raw) {
        var parts = String(raw).split("\n");
        var cmd = parts[0], a = parts[1] || "", b = parts[2] || "";
        if (cmd === "move") {
          var moved = null;
          for (var i = 0; i < sample.length; i++) {
            if (sample[i].path === a) { sample[i].group = b; moved = sample[i]; break; }
          }
          if (!moved) return;
          render(sample, [devGroup, designGroup], true);
          toast(b ? trf("已移入「{0}」", b) : tr("已移出文件夹"));
        } else if (cmd === "order") {
          state.order[a] = b ? b.split("\t") : [];
        }
      }
    };
    if (location.hash.indexOf("settings") >= 0) setTimeout(openSettings, 80);
    if (location.hash.indexOf("suggest") >= 0) setTimeout(openSuggest, 80);
    if (location.hash.indexOf("tour") >= 0) setTimeout(function () { startCoach(true); }, 120);
  }
})();
