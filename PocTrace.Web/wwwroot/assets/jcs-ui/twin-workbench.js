/**
 * Twin Workbench UI (P0/P1) — uses twin-viewer.js + /api/twin/*
 * Loaded as classic script helper via dynamic import from index.html.
 */
export function createTwinWorkbench(deps) {
  const $ = deps.$;
  const t = deps.t;
  const lang = deps.lang;
  const selectedDbName = deps.selectedDbName;
  const isX2m = deps.isX2m;
  const fill = deps.fill || function (s) { return s; };
  const rememberKey = deps.rememberKey || function () {};

  let api = null;
  let mounted = false;
  let sceneDto = null;
  let traceDto = null;
  let spacesDto = null;
  let reviewNotes = [];
  let replayBranch = null;
  let replayStep = 0;

  function status(msg) {
    if ($("twinStatus")) $("twinStatus").textContent = msg || "";
  }

  function setTrustBanner(cs) {
    const el = $("twinTrustBanner");
    if (!el) return;
    if (!cs) {
      el.textContent = t("twinTrustUnknown");
      return;
    }
    el.textContent =
      t("twinTrustLabel") +
      ": " +
      (cs.trust || "unverified") +
      " · unit=" +
      (cs.unit || "?") +
      " · up=" +
      (cs.upAxis || "?") +
      " · hand=" +
      (cs.handedness || "?") +
      " · " +
      (cs.note || "");
  }

  function fmtCoord(n) {
    if (n == null || n === "") return "";
    const v = Number(n);
    if (!isFinite(v)) return String(n);
    return v.toFixed(1);
  }

  function geometryFor(objectId) {
    if (!sceneDto || !sceneDto.geometry || !objectId) return null;
    for (let i = 0; i < sceneDto.geometry.length; i++) {
      const g = sceneDto.geometry[i];
      if (g && g.objectId === objectId) return g;
    }
    return null;
  }

  function paintKpis(data) {
    const limits = (data && data.limits) || {};
    const health = (data && data.health) || {};
    const setVal = function (id, val) {
      if ($(id)) $(id).textContent = val == null || val === "" ? "—" : String(val);
    };
    if (!data) {
      setVal("twinKpiPipes", "—");
      setVal("twinKpiPocs", "—");
      setVal("twinKpiOpen", "—");
      setVal("twinKpiIssues", "—");
      if ($("twinKpiPipesHint")) $("twinKpiPipesHint").textContent = "";
      return;
    }
    setVal("twinKpiPipes", limits.pipeCount != null ? limits.pipeCount : "—");
    setVal("twinKpiPocs", limits.pocCount != null ? limits.pocCount : "—");
    setVal("twinKpiOpen", health.openPocCount != null ? health.openPocCount : 0);
    setVal("twinKpiIssues", health.issueCount != null ? health.issueCount : 0);
    if ($("twinKpiPipesHint")) {
      $("twinKpiPipesHint").textContent = limits.partialScene ? t("twinKpiPartial") : "";
    }
  }

  function paintTraceSummary(trace, health) {
    const el = $("twinTraceSummary");
    if (!el) return;
    if (!trace) {
      el.hidden = true;
      el.innerHTML = "";
      return;
    }
    const zh = lang() === "zh";
    let pipeN = 0;
    if (trace.visitedObjectIds) {
      for (let i = 0; i < trace.visitedObjectIds.length; i++) {
        if (String(trace.visitedObjectIds[i]).indexOf("pipe:") === 0) pipeN++;
      }
    }
    el.hidden = false;
    el.innerHTML =
      "<strong>" +
      esc(t("twinTraceSummary")) +
      "</strong><br/>Branches " +
      esc(trace.branchCount || 0) +
      " · Pipes " +
      esc(pipeN) +
      " · Open POC " +
      esc(health && health.openPocCount != null ? health.openPocCount : "—") +
      " · " +
      (zh ? "问题" : "Issues") +
      " " +
      esc(health && health.issueCount != null ? health.issueCount : "—");
  }

  function paintDetail(obj) {
    const box = $("twinDetailCards");
    if (!box) return;
    if (!obj) {
      box.innerHTML = "<p class='hint'>—</p>";
      return;
    }
    const zh = lang() === "zh";
    const oid = obj.objectId || null;
    const geo = geometryFor(oid);
    let coords = "";
    if (geo && geo.primitive === "cylinder") {
      coords =
        fmtCoord(geo.x1) +
        "," +
        fmtCoord(geo.y1) +
        "," +
        fmtCoord(geo.z1) +
        " → " +
        fmtCoord(geo.x2) +
        "," +
        fmtCoord(geo.y2) +
        "," +
        fmtCoord(geo.z2);
    } else if (geo && (geo.cx != null || geo.cy != null || geo.cz != null)) {
      coords = fmtCoord(geo.cx) + "," + fmtCoord(geo.cy) + "," + fmtCoord(geo.cz);
    } else if (obj.posX != null || obj.posY != null || obj.posZ != null) {
      coords = fmtCoord(obj.posX) + "," + fmtCoord(obj.posY) + "," + fmtCoord(obj.posZ);
    }
    const rows = [
      ["ID", obj.sourceId || obj.objectId],
      ["Type", obj.objectType],
      ["Tag", obj.tag],
      ["Name", obj.name],
      [zh ? "建设代码" : "건설코드", obj.constructionCode],
      ["Utility", obj.utility],
      [zh ? "内径mm" : "내경mm", obj.diameterInnerMm],
      [zh ? "长度" : "길이", obj.length],
      [t("twinStartPoc"), obj.outlet1],
      [t("twinEndPoc"), obj.outlet2],
      [t("twinCoords"), coords ? coords + " · " + t("twinUnverified") : ""],
      ["Geometry", obj.geometryQuality],
      ["Approx", obj.isApproximate ? "Y" : "N"]
    ];
    let html = "<dl class='twin-dl'>";
    rows.forEach(function (r) {
      if (r[1] == null || r[1] === "") return;
      html += "<dt>" + esc(r[0]) + "</dt><dd>" + esc(String(r[1])) + "</dd>";
    });
    html += "</dl>";
    if (obj.isApproximate) {
      html += "<p class='hint'>" + esc(t("twinApproxHint")) + "</p>";
    }
    box.innerHTML = html;
  }

  function esc(s) {
    return String(s == null ? "" : s)
      .replace(/&/g, "&amp;")
      .replace(/</g, "&lt;")
      .replace(/>/g, "&gt;");
  }

  function applyTreeFilter() {
    const q = (($("twinTreeFilter") && $("twinTreeFilter").value) || "").trim().toLowerCase();
    document.querySelectorAll("#twinTree .twin-tree-item").forEach(function (b) {
      if (!q) {
        b.hidden = false;
        return;
      }
      const text = (b.textContent || "").toLowerCase();
      const oid = (b.getAttribute("data-oid") || "").toLowerCase();
      b.hidden = text.indexOf(q) < 0 && oid.indexOf(q) < 0;
    });
  }

  function paintTree(tree) {
    const el = $("twinTree");
    if (!el) return;
    if (!tree) {
      el.innerHTML = "—";
      return;
    }
    let html = "<div class='twin-tree-group'><b>Equipment</b><button type='button' class='twin-tree-item' data-oid='" +
      esc(tree.equipment) + "'>" + esc(tree.equipment) + "</button></div>";
    html += "<div class='twin-tree-group'><b>POC (" + ((tree.pocs && tree.pocs.length) || 0) + ")</b>";
    (tree.pocs || []).slice(0, 200).forEach(function (p) {
      html += "<button type='button' class='twin-tree-item' data-oid='" + esc(p.objectId) + "'>" +
        esc(p.name || p.objectId) + "</button>";
    });
    html += "</div><div class='twin-tree-group'><b>Pipe (" + ((tree.pipes && tree.pipes.length) || 0) + ")</b>";
    (tree.pipes || []).slice(0, 200).forEach(function (p) {
      html += "<button type='button' class='twin-tree-item' data-oid='" + esc(p.objectId) + "'>" +
        esc(p.name || p.objectId) + " · L=" + esc(p.length) + "</button>";
    });
    html += "</div>";
    el.innerHTML = html;
    applyTreeFilter();
  }

  function paintHealth(issues, health) {
    const sum = $("twinHealthSummary");
    const list = $("twinHealthList");
    if (sum && health) {
      sum.textContent =
        (health.label || "Readiness") +
        " · E" +
        (health.errorCount || 0) +
        " / W" +
        (health.warnCount || 0) +
        " / I" +
        (health.infoCount || 0) +
        " — " +
        (health.note || "");
    }
    if (!list) return;
    list.innerHTML = "";
    (issues || []).slice(0, 200).forEach(function (it) {
      const btn = document.createElement("button");
      btn.type = "button";
      btn.className = "twin-issue " + (it.severity || "info");
      const title = lang() === "zh" ? it.titleZh || it.titleKo : it.titleKo || it.titleZh;
      const msg = lang() === "zh" ? it.messageZh || it.messageKo : it.messageKo || it.messageZh;
      btn.innerHTML = "<span class='sev'>" + esc(it.severity) + "</span> <b>" + esc(title) + "</b><br/><span class='hint'>" + esc(msg) + "</span>";
      btn.onclick = function () {
        if (api && it.objectId) {
          api.focusTwinObject(it.objectId);
          api.selectTwinObject(it.objectId);
          loadObject(it.objectId);
        }
      };
      list.appendChild(btn);
    });
  }

  function selectBranch(b, announce) {
    if (!b) return;
    replayBranch = b;
    replayStep = 0;
    if (api) {
      if (api.ensureTraceOverlay && traceDto) api.ensureTraceOverlay(traceDto);
      api.highlightIdsList(b.sceneObjectIds || []);
      const first = (b.sceneObjectIds || []).find(function (id) {
        return id && String(id).indexOf("pipe:") === 0;
      }) || (b.sceneObjectIds || [])[0];
      if (first) api.focusTwinObject(first);
    }
    document.querySelectorAll("#twinBranches .twin-branch-btn").forEach(function (el) {
      el.classList.toggle("on", Number(el.getAttribute("data-bi")) === b.branchIndex);
    });
    if ($("twinReplayLabel")) {
      $("twinReplayLabel").textContent =
        "Branch #" + b.branchIndex + " · steps=" + ((b.steps && b.steps.length) || 0) + (announce || " · ready");
    }
  }

  function paintBranches(trace) {
    const box = $("twinBranches");
    if (!box) return;
    box.innerHTML = "";
    if (!trace || !trace.branches || !trace.branches.length) {
      box.textContent = "—";
      replayBranch = null;
      return;
    }
    trace.branches.forEach(function (b) {
      const btn = document.createElement("button");
      btn.type = "button";
      btn.className = "twin-branch-btn";
      btn.setAttribute("data-bi", String(b.branchIndex));
      btn.textContent =
        "#" +
        b.branchIndex +
        " " +
        (b.endStatus || "") +
        " hops=" +
        (b.hopCount || 0) +
        " L=" +
        (b.totalLength || 0);
      btn.onclick = function () {
        selectBranch(b, "");
      };
      box.appendChild(btn);
    });
    selectBranch(trace.branches[0], " · auto");
  }

  function hopsFromPreset() {
    const p = ($("twinRangePreset") && $("twinRangePreset").value) || "4";
    if (p === "1") return 1;
    if (p === "2") return 2;
    if (p === "adv") return Number(($("twinMaxHops") && $("twinMaxHops").value) || 4);
    return 4;
  }

  function pipesFromPreset() {
    const p = ($("twinRangePreset") && $("twinRangePreset").value) || "4";
    if (p === "adv") return Number(($("twinMaxPipes") && $("twinMaxPipes").value) || 400);
    return 400;
  }

  async function ensureViewer() {
    if (mounted && api) {
      api.setTwinVisible(true);
      api.resize();
      return true;
    }
    const canvas = $("twinCanvas");
    if (!canvas) return false;
    const mod = await import("/assets/jcs-ui/twin-viewer.js");
    api = mod;
    const ok = await mod.mountTwinViewer(canvas, function (oid) {
      loadObject(oid);
      syncTreeSelection(oid);
    });
    mounted = !!ok;
    return ok;
  }

  function syncTreeSelection(oid) {
    document.querySelectorAll("#twinTree .twin-tree-item").forEach(function (b) {
      b.classList.toggle("on", b.getAttribute("data-oid") === oid);
    });
  }

  async function loadObject(objectId) {
    if (!objectId) return;
    const parts = String(objectId).split(":");
    const type = parts[0] === "equipment" ? "EQUIPMENT" : parts[0] === "poc" ? "POC" : parts[0] === "pipe" ? "PIPE" : "NODE";
    const id = parts.slice(1).join(":");
    try {
      const res = await fetch(
        "/api/twin/object?db=" +
          encodeURIComponent(selectedDbName()) +
          "&type=" +
          encodeURIComponent(type) +
          "&id=" +
          encodeURIComponent(id)
      );
      const data = await res.json();
      paintDetail(res.ok ? data : { name: data.error || "error" });
    } catch (e) {
      paintDetail({ name: "error" });
    }
  }

  async function searchEquipment() {
    if (!isX2m()) {
      status(t("spareNeedX2m"));
      return;
    }
    const body = {
      db: selectedDbName(),
      lookupKind: ($("twinLookup") && $("twinLookup").value) || "tag",
      key: ($("twinKey") && $("twinKey").value) || "",
      limit: 30
    };
    status(t("requestSent"));
    const res = await fetch("/api/twin/search", {
      method: "POST",
      headers: { "Content-Type": "application/json" },
      body: JSON.stringify(body)
    });
    const data = await res.json();
    const box = $("twinSearchResults");
    if (!box) return;
    box.innerHTML = "";
    if (!res.ok) {
      status(data.error || t("requestFail"));
      return;
    }
    (data.equipment || []).forEach(function (eq) {
      const btn = document.createElement("button");
      btn.type = "button";
      btn.className = "twin-search-item";
      btn.textContent =
        (eq.tag || "") +
        " · " +
        (eq.name || "") +
        (eq.isMainSub1 ? " [MAIN]" : "") +
        (eq.constructionCode ? " · " + eq.constructionCode : "");
      btn.onclick = function () {
        if ($("twinKey")) $("twinKey").value = eq.tag || eq.constructionCode || "";
        openScene();
      };
      box.appendChild(btn);
    });
    status("search " + (data.count || 0));
  }

  async function openScene() {
    if (!isX2m()) {
      status(t("spareNeedX2m"));
      return;
    }
    await ensureViewer();
    status(t("requestSent"));
    const body = {
      db: selectedDbName(),
      lookupKind: ($("twinLookup") && $("twinLookup").value) || "tag",
      key: ($("twinKey") && $("twinKey").value) || "",
      maxHops: hopsFromPreset(),
      maxPipes: pipesFromPreset()
    };
    const res = await fetch("/api/twin/scene", {
      method: "POST",
      headers: { "Content-Type": "application/json" },
      body: JSON.stringify(body)
    });
    const data = await res.json();
    if (!res.ok) {
      status(data.error || t("requestFail"));
      return;
    }
    sceneDto = data;
    rememberKey(($("twinKey") && $("twinKey").value) || "");
    setTrustBanner(data.coordinateSystem);
    if (data.placement && data.placement.note) {
      const el = $("twinTrustBanner");
      if (el) el.textContent = (el.textContent || "") + " · " + data.placement.note;
    }
    if (data.geometryLegend) {
      const el = $("twinTrustBanner");
      if (el) {
        el.textContent =
          (el.textContent || "") +
          " · 박스=" +
          (data.geometryLegend.equipment || "설비") +
          " · 구=" +
          (data.geometryLegend.poc || "POC") +
          " · 직선배관=" +
          (data.geometryLegend.pipe || "pipe") +
          " · 점선=" +
          (data.geometryLegend.ownerStub || "owner stub");
      }
    }
    paintKpis(data);
    paintTree(data.tree);
    paintHealth(data.healthIssues, data.health);
    paintTraceSummary(traceDto, data.health);
    paintDetail(data.equipment);
    if ($("twinPartialWarn")) $("twinPartialWarn").hidden = !(data.limits && data.limits.partialScene);
    if (api) api.loadTwinScene(data);
  }

  async function runTrace() {
    if (!isX2m()) return;
    await ensureViewer();
    status(t("requestSent"));
    const body = {
      db: selectedDbName(),
      lookupKind: ($("twinLookup") && $("twinLookup").value) || "tag",
      key: ($("twinKey") && $("twinKey").value) || ""
    };
    rememberKey(body.key);
    const res = await fetch("/api/twin/trace", {
      method: "POST",
      headers: { "Content-Type": "application/json" },
      body: JSON.stringify(body)
    });
    const data = await res.json();
    if (!res.ok) {
      status(data.error || t("requestFail"));
      return;
    }
    traceDto = data;
    if (api && api.ensureTraceOverlay) api.ensureTraceOverlay(data);
    paintBranches(data);
    paintTraceSummary(data, sceneDto && sceneDto.health);
    if (api) api.highlightTrace(data);
    status(
      "Trace branches=" +
        (data.branchCount || 0) +
        " · overlay=" +
        ((data.overlayGeometry && data.overlayGeometry.length) || 0)
    );
  }

  async function loadSpaces() {
    if (!isX2m()) return;
    await ensureViewer();
    const res = await fetch("/api/twin/spaces?db=" + encodeURIComponent(selectedDbName()));
    const data = await res.json();
    if (!res.ok) {
      status(data.error || t("requestFail"));
      return;
    }
    spacesDto = data;
    const box = $("twinSpaceList");
    if (box) {
      box.innerHTML = "<p class='hint'>" + esc(data.note || "") + "</p>";
      (data.spaces || []).slice(0, 100).forEach(function (s) {
        const btn = document.createElement("button");
        btn.type = "button";
        btn.className = "twin-tree-item";
        btn.textContent = s.name || s.objectId;
        btn.onclick = function () {
          if (api) api.showSpaceBoxes([s]);
        };
        box.appendChild(btn);
      });
    }
    if (api) api.showSpaceBoxes((data.spaces || []).slice(0, 40));
    status("spaces " + (data.count || 0));
  }

  async function loadChanges() {
    if (!isX2m()) return;
    const days = Number(($("twinChangeDays") && $("twinChangeDays").value) || 7);
    const since = new Date(Date.now() - days * 86400000).toISOString().slice(0, 10);
    const res = await fetch(
      "/api/twin/changes?db=" +
        encodeURIComponent(selectedDbName()) +
        "&since=" +
        encodeURIComponent(since) +
        "&limit=300"
    );
    const data = await res.json();
    const box = $("twinChangeList");
    if (!box) return;
    box.innerHTML = "<p class='hint'>" + esc(data.note || "") + "</p>";
    const ids = [];
    (data.changes || []).forEach(function (c) {
      ids.push(c.objectId);
      const btn = document.createElement("button");
      btn.type = "button";
      btn.className = "twin-tree-item";
      btn.textContent = (c.opTime || "") + " · " + (c.utility || c.objectId) + " · " + (c.userName || "");
      btn.onclick = function () {
        if (api) {
          api.highlightIdsList([c.objectId]);
          api.focusTwinObject(c.objectId);
        }
      };
      box.appendChild(btn);
    });
    if (api) api.highlightIdsList(ids);
    status("changes " + (data.count || 0));
  }

  async function spareOverlay() {
    if (!isX2m()) return;
    await ensureViewer();
    const body = {
      db: selectedDbName(),
      lookupKind: ($("twinLookup") && $("twinLookup").value) || "tag",
      key: ($("twinKey") && $("twinKey").value) || "",
      offsetX: 0,
      offsetY: 0,
      offsetZ: 0,
      radiusMm: 50000
    };
    const res = await fetch("/api/spare/match", {
      method: "POST",
      headers: { "Content-Type": "application/json" },
      body: JSON.stringify(body)
    });
    const data = await res.json();
    if (!res.ok) {
      status(data.error || t("requestFail"));
      return;
    }
    const markers = [];
    (data.rows || data.matches || []).forEach(function (r) {
      const st = String(r.statusEn || r.status || r.Status || "").toLowerCase();
      const matched = st.indexOf("match") >= 0
        || String(r.status || "").indexOf("매칭") >= 0
        || r.matched === true
        || r.bdiMatched === true;
      const x = r.nozzleX != null ? r.nozzleX : r.NozzleX;
      const y = r.nozzleY != null ? r.nozzleY : r.NozzleY;
      const z = r.nozzleZ != null ? r.nozzleZ : r.NozzleZ;
      const id = r.nozzlePocId || r.NozzlePocId || r.pocId;
      markers.push({
        objectId: id ? "poc:" + id : null,
        instanceId: id,
        posX: x,
        posY: y,
        posZ: z,
        size: r.nozzleSize || r.NozzleSize || 40,
        matched: matched,
        missingCoord: !(x || y || z)
      });
    });
    if (api) api.showSpareMarkers(markers);
    status("spare markers " + markers.length + " (matcher 재사용)");
  }

  async function exportReview() {
    if (!isX2m()) return;
    const note = ($("twinReviewNote") && $("twinReviewNote").value) || "";
    if (note) reviewNotes.push({ at: new Date().toISOString(), text: note, status: ($("twinReviewStatus") && $("twinReviewStatus").value) || "open" });
    const res = await fetch("/api/twin/review-pack", {
      method: "POST",
      headers: { "Content-Type": "application/json" },
      body: JSON.stringify({
        db: selectedDbName(),
        title: "Twin Review · " + (($("twinKey") && $("twinKey").value) || ""),
        scene: sceneDto
          ? {
              equipment: sceneDto.equipment,
              health: sceneDto.health,
              limits: sceneDto.limits,
              coordinateSystem: sceneDto.coordinateSystem
            }
          : null,
        trace: traceDto
          ? { branchCount: traceDto.branchCount, branches: traceDto.branches }
          : null,
        notes: reviewNotes
      })
    });
    const data = await res.json();
    if (!res.ok) {
      status(data.error || t("requestFail"));
      return;
    }
    const blob = new Blob([data.html || ""], { type: "text/html;charset=utf-8" });
    const a = document.createElement("a");
    a.href = URL.createObjectURL(blob);
    a.download = "TwinReviewPack.html";
    a.click();
    status("review pack saved · " + (data.cacheLabel || ""));
  }

  function setToolMode(mode) {
    ["twinOrbitBtn", "twinPanBtn", "twinZoomBtn"].forEach(function (id) {
      const el = $(id);
      if (!el) return;
      el.classList.toggle("on", el.getAttribute("data-view-mode") === mode);
    });
    if (api && api.setTwinViewMode) api.setTwinViewMode(mode);
  }

  function wire() {
    const tree = $("twinTree");
    if (tree) {
      tree.addEventListener("click", function (e) {
        const b = e.target.closest("[data-oid]");
        if (!b) return;
        const oid = b.getAttribute("data-oid");
        if (api) {
          api.focusTwinObject(oid);
          api.selectTwinObject(oid);
        }
        loadObject(oid);
        syncTreeSelection(oid);
      });
    }
    if ($("twinTreeFilter")) {
      $("twinTreeFilter").oninput = function () {
        applyTreeFilter();
      };
    }
    if ($("twinSearchBtn")) $("twinSearchBtn").onclick = function () { searchEquipment().catch(function () { status(t("requestFail")); }); };
    if ($("twinSceneBtn")) $("twinSceneBtn").onclick = function () { openScene().catch(function () { status(t("requestFail")); }); };
    if ($("twinTraceBtn")) $("twinTraceBtn").onclick = function () { runTrace().catch(function () { status(t("requestFail")); }); };
    if ($("twinSpacesBtn")) $("twinSpacesBtn").onclick = function () { loadSpaces().catch(function () { status(t("requestFail")); }); };
    if ($("twinChangesBtn")) $("twinChangesBtn").onclick = function () { loadChanges().catch(function () { status(t("requestFail")); }); };
    if ($("twinSpareBtn")) $("twinSpareBtn").onclick = function () { spareOverlay().catch(function () { status(t("requestFail")); }); };
    if ($("twinReviewBtn")) $("twinReviewBtn").onclick = function () { exportReview().catch(function () { status(t("requestFail")); }); };
    if ($("twinAxesBtn")) $("twinAxesBtn").onclick = function () { if (api) api.setAxesVisible(true); };
    if ($("twinOrbitBtn")) $("twinOrbitBtn").onclick = function () { setToolMode("orbit"); };
    if ($("twinPanBtn")) $("twinPanBtn").onclick = function () { setToolMode("pan"); };
    if ($("twinZoomBtn")) $("twinZoomBtn").onclick = function () { setToolMode("zoom"); };
    if ($("twinFitBtn")) $("twinFitBtn").onclick = function () {
      if (api && api.fitTwinView) api.fitTwinView();
      else if (api && sceneDto) api.loadTwinScene(sceneDto);
    };
    if ($("twinIsolateBtn")) {
      $("twinIsolateBtn").onclick = function () {
        const btn = $("twinIsolateBtn");
        const on = btn.getAttribute("aria-pressed") !== "true";
        btn.setAttribute("aria-pressed", on ? "true" : "false");
        btn.classList.toggle("on", on);
        if (api && api.setIsolateSelection) api.setIsolateSelection(on);
      };
    }
    if ($("twinConnBtn")) {
      $("twinConnBtn").onclick = function () {
        const btn = $("twinConnBtn");
        const on = btn.getAttribute("aria-pressed") !== "true";
        btn.setAttribute("aria-pressed", on ? "true" : "false");
        btn.classList.toggle("on", on);
        if (api && api.setShowConnections) api.setShowConnections(on);
      };
    }
    if ($("twinReplayPrev")) $("twinReplayPrev").onclick = function () {
      if (!replayBranch || !replayBranch.steps) return;
      replayStep = Math.max(0, replayStep - 1);
      const step = replayBranch.steps[replayStep];
      if (api && step) {
        api.highlightIdsList(step.sceneObjectIds || [step.objectId]);
        if (step.sceneObjectIds && step.sceneObjectIds[0]) api.focusTwinObject(step.sceneObjectIds[0]);
      }
      if ($("twinReplayLabel")) $("twinReplayLabel").textContent = "step " + replayStep;
    };
    if ($("twinReplayNext")) $("twinReplayNext").onclick = function () {
      if (!replayBranch || !replayBranch.steps) return;
      replayStep = Math.min(replayBranch.steps.length - 1, replayStep + 1);
      const step = replayBranch.steps[replayStep];
      if (api && step) {
        api.highlightIdsList(step.sceneObjectIds || [step.objectId]);
        if (step.sceneObjectIds && step.sceneObjectIds[0]) api.focusTwinObject(step.sceneObjectIds[0]);
      }
      if ($("twinReplayLabel")) $("twinReplayLabel").textContent = "step " + replayStep;
    };
    if ($("twinReplayPlay")) $("twinReplayPlay").onclick = function () {
      if (!api) return;
      const play = function () {
        if (!replayBranch) {
          status(t("twinReplayHint"));
          return;
        }
        const steps = replayBranch.steps || [];
        if (!steps.length) {
          status(t("twinReplayHint") + " (steps=0)");
          return;
        }
        if (api.ensureTraceOverlay && traceDto) api.ensureTraceOverlay(traceDto);
        api.playJourney(steps, 700);
      };
      if (!replayBranch) {
        status(t("twinReplayHint") + " → Trace 실행 중…");
        runTrace()
          .then(function () { play(); })
          .catch(function () { status(t("requestFail")); });
        return;
      }
      play();
    };
    if ($("twinRangePreset")) {
      $("twinRangePreset").onchange = function () {
        const adv = $("twinRangePreset").value === "adv";
        if ($("twinAdvLimits")) $("twinAdvLimits").hidden = !adv;
      };
    }
    document.querySelectorAll(".twin-tab").forEach(function (tab) {
      tab.onclick = function () {
        const name = tab.getAttribute("data-twin-tab");
        document.querySelectorAll(".twin-tab").forEach(function (x) {
          x.classList.toggle("on", x === tab);
        });
        document.querySelectorAll(".twin-tab-panel").forEach(function (p) {
          p.hidden = p.getAttribute("data-twin-panel") !== name;
        });
      };
    });
  }

  let pendingWorkbenchPocId = "";

  function focusWorkbenchPoc(pocId) {
    const id = pocId == null ? "" : String(pocId).trim();
    pendingWorkbenchPocId = id;
    if (!id) return Promise.resolve(false);
    return ensureViewer()
      .then(function () {
        if (!api) return false;
        try {
          const ids = id.indexOf(":") >= 0 ? [id] : [id, "poc:" + id];
          if (typeof api.highlightIdsList === "function") api.highlightIdsList(ids);
          if (typeof api.focusTwinObject === "function") {
            for (let i = 0; i < ids.length; i++) api.focusTwinObject(ids[i]);
          }
          status((t("twinWbFocus") || "Workbench POC") + " · " + ids.join(" / "));
          return true;
        } catch (e) {
          status(String(e && e.message ? e.message : e));
          return false;
        }
      })
      .catch(function () {
        return false;
      });
  }

  return {
    wire: wire,
    ensureViewer: ensureViewer,
    focusWorkbenchPoc: focusWorkbenchPoc,
    consumePendingWorkbenchFocus: function () {
      if (!pendingWorkbenchPocId) return Promise.resolve(false);
      const id = pendingWorkbenchPocId;
      pendingWorkbenchPocId = "";
      return focusWorkbenchPoc(id);
    },
    setVisible: function (on) {
      if (api) api.setTwinVisible(on);
    },
    refreshGate: function (on) {
      [
        "twinSearchBtn",
        "twinSceneBtn",
        "twinTraceBtn",
        "twinSpacesBtn",
        "twinChangesBtn",
        "twinSpareBtn",
        "twinReviewBtn",
        "twinKey",
        "twinLookup"
      ].forEach(function (id) {
        const el = $(id);
        if (el) el.disabled = !on;
      });
      if ($("twinLineGuide")) $("twinLineGuide").hidden = on;
    }
  };
}
