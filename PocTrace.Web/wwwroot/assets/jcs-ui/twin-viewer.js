/**
 * Innovation Twin viewer — offline Three.js vendor.
 * P0: pause RAF, low-power, object Map, focus, axes, space boxes, replay helpers.
 */
const THREE_BASE = "/assets/jcs-ui/vendor/three/0.170.0";

let THREE = null;
let OrbitControls = null;
let renderer = null;
let scene = null;
let camera = null;
let controls = null;
let rootGroup = null;
let overlayGroup = null;
let axesHelper = null;
let gridHelper = null;
let selectables = [];
let meshById = {};
let selectedId = null;
let highlightIds = {};
let animId = 0;
let running = false;
let visible = true;
let raycaster = null;
let pointer = null;
let onSelect = null;
let lowPower = true;
let replayTimer = null;

function setStatus(text) {
  const el = document.getElementById("twinStatus");
  if (el) el.textContent = text || "";
}

async function ensureThree() {
  if (THREE && OrbitControls) return true;
  try {
    THREE = await import(THREE_BASE + "/three.module.js");
    const mod = await import(THREE_BASE + "/OrbitControls.js");
    OrbitControls = mod.OrbitControls || (mod.default && mod.default.OrbitControls) || mod.default;
    if (!OrbitControls) throw new Error("OrbitControls export missing");
    return true;
  } catch (err) {
    setStatus(
      "Three.js 없음: vendor/three/0.170.0/three.module.js · OrbitControls.js 반입 필요. (" +
        (err && err.message ? err.message : err) +
        ")"
    );
    return false;
  }
}

function disposeObject(obj) {
  if (!obj) return;
  obj.traverse(function (child) {
    if (child.geometry) child.geometry.dispose();
    if (child.material) {
      if (Array.isArray(child.material)) child.material.forEach(function (m) { m.dispose(); });
      else child.material.dispose();
    }
  });
}

function clearSceneContent() {
  if (rootGroup && scene) {
    scene.remove(rootGroup);
    disposeObject(rootGroup);
  }
  if (overlayGroup && scene) {
    scene.remove(overlayGroup);
    disposeObject(overlayGroup);
  }
  rootGroup = null;
  overlayGroup = null;
  selectables = [];
  meshById = {};
  selectedId = null;
  highlightIds = {};
}

function loop() {
  if (!running) return;
  animId = requestAnimationFrame(loop);
  if (!visible) return;
  if (controls) controls.update();
  if (renderer && scene && camera) renderer.render(scene, camera);
}

function startLoop() {
  if (running) return;
  running = true;
  loop();
}

function stopLoop() {
  running = false;
  if (animId) cancelAnimationFrame(animId);
  animId = 0;
}

function onResize() {
  const canvas = document.getElementById("twinCanvas");
  if (!canvas || !renderer || !camera) return;
  const w = Math.max(320, canvas.clientWidth || 640);
  const h = Math.max(240, canvas.clientHeight || 420);
  camera.aspect = w / h;
  camera.updateProjectionMatrix();
  renderer.setSize(w, h, false);
}

function onPointerDown(ev) {
  if (!renderer || !camera || !selectables.length) return;
  const rect = renderer.domElement.getBoundingClientRect();
  pointer.x = ((ev.clientX - rect.left) / rect.width) * 2 - 1;
  pointer.y = -((ev.clientY - rect.top) / rect.height) * 2 + 1;
  raycaster.setFromCamera(pointer, camera);
  const hits = raycaster.intersectObjects(selectables, true);
  if (!hits.length) return;
  let obj = hits[0].object;
  while (obj && (!obj.userData || !obj.userData.objectId) && obj.parent) obj = obj.parent;
  if (!obj || !obj.userData || !obj.userData.objectId) return;
  selectObject(obj.userData.objectId, true);
}

function colorFor(objectId, objectType) {
  if (selectedId && objectId === selectedId) return 0xf59e0b;
  if (highlightIds[objectId]) return 0x22c55e;
  if (objectType === "EQUIPMENT") return 0x64748b;
  if (objectType === "POC") return 0x0ea5e9;
  if (objectType === "SPARE") return 0x14b8a6;
  if (objectType === "SPARE_MATCH") return 0xeab308;
  return 0x94a3b8;
}

function applyMaterials() {
  Object.keys(meshById).forEach(function (id) {
    const m = meshById[id];
    if (!m || !m.material || !m.material.color) return;
    m.material.color.setHex(colorFor(id, m.userData.objectType));
  });
}

function selectObject(objectId, fire) {
  selectedId = objectId;
  applyMaterials();
  if (fire && typeof onSelect === "function") onSelect(objectId);
}

function setHighlight(ids) {
  highlightIds = {};
  (ids || []).forEach(function (id) {
    if (id) highlightIds[id] = true;
  });
  applyMaterials();
}

function fitToRoot() {
  if (!rootGroup || !camera || !controls) return;
  const box = new THREE.Box3().setFromObject(rootGroup);
  if (box.isEmpty()) return;
  const size = box.getSize(new THREE.Vector3());
  const center = box.getCenter(new THREE.Vector3());
  const maxDim = Math.max(size.x, size.y, size.z, 1000);
  const dist = maxDim * 1.8;
  camera.near = Math.max(1, dist / 2000);
  camera.far = Math.max(1e6, dist * 40);
  camera.updateProjectionMatrix();
  camera.position.set(center.x + dist, center.y + dist * 0.7, center.z + dist);
  controls.target.copy(center);
  controls.update();
}

function focusObject(objectId) {
  const mesh = meshById[objectId];
  if (!mesh || !camera || !controls) return false;
  selectObject(objectId, false);
  const box = new THREE.Box3().setFromObject(mesh);
  const center = box.getCenter(new THREE.Vector3());
  const size = box.getSize(new THREE.Vector3());
  const maxDim = Math.max(size.x, size.y, size.z, 500);
  const dist = maxDim * 3;
  camera.position.set(center.x + dist, center.y + dist * 0.6, center.z + dist);
  controls.target.copy(center);
  controls.update();
  return true;
}

function registerMesh(mesh, meta) {
  mesh.userData = meta;
  rootGroup.add(mesh);
  selectables.push(mesh);
  if (meta.objectId) meshById[meta.objectId] = mesh;
}

function addBox(g, meta) {
  const geo = new THREE.BoxGeometry(g.sx || 800, g.sy || 800, g.sz || 800);
  const mat = new THREE.MeshStandardMaterial({
    color: colorFor(g.objectId, meta.objectType),
    metalness: 0.1,
    roughness: 0.55
  });
  const mesh = new THREE.Mesh(geo, mat);
  mesh.position.set(g.cx || 0, g.cy || 0, g.cz || 0);
  registerMesh(mesh, meta);
}

function addSphere(g, meta) {
  const r = Math.max(15, g.radius || 40);
  const geo = new THREE.SphereGeometry(r, 12, 10);
  const mat = new THREE.MeshStandardMaterial({
    color: colorFor(g.objectId, meta.objectType),
    metalness: 0.05,
    roughness: 0.45
  });
  const mesh = new THREE.Mesh(geo, mat);
  mesh.position.set(g.cx || 0, g.cy || 0, g.cz || 0);
  registerMesh(mesh, meta);
}

function addCylinder(g, meta) {
  const ax = new THREE.Vector3(g.x1, g.y1, g.z1);
  const bx = new THREE.Vector3(g.x2, g.y2, g.z2);
  const dir = new THREE.Vector3().subVectors(bx, ax);
  const len = dir.length();
  if (len < 1e-3) return;
  const radius = Math.max(5, (g.diameterMm || 50) * 0.5);
  const geo = new THREE.CylinderGeometry(radius, radius, len, lowPower ? 8 : 12, 1, false);
  const mat = new THREE.MeshStandardMaterial({
    color: colorFor(g.objectId, meta.objectType),
    metalness: 0.15,
    roughness: 0.5
  });
  const mesh = new THREE.Mesh(geo, mat);
  mesh.position.copy(ax).add(bx).multiplyScalar(0.5);
  mesh.quaternion.setFromUnitVectors(new THREE.Vector3(0, 1, 0), dir.clone().normalize());
  registerMesh(mesh, meta);
}

function metaMap(objects) {
  const map = {};
  (objects || []).forEach(function (o) {
    if (o && o.objectId) map[o.objectId] = o;
  });
  return map;
}

function initHost(canvas) {
  if (renderer) return;
  const w = Math.max(320, canvas.clientWidth || 640);
  const h = Math.max(240, canvas.clientHeight || 420);
  renderer = new THREE.WebGLRenderer({
    canvas: canvas,
    antialias: !lowPower,
    alpha: true,
    powerPreference: lowPower ? "low-power" : "default"
  });
  renderer.setPixelRatio(lowPower ? 1 : Math.min(window.devicePixelRatio || 1, 2));
  renderer.setSize(w, h, false);
  scene = new THREE.Scene();
  scene.background = new THREE.Color(0xf3f5f7);
  camera = new THREE.PerspectiveCamera(50, w / h, 1, 5e6);
  camera.position.set(3000, 3000, 3000);
  controls = new OrbitControls(camera, canvas);
  controls.enableDamping = true;
  scene.add(new THREE.HemisphereLight(0xffffff, 0x444444, 1.0));
  const dir = new THREE.DirectionalLight(0xffffff, 0.65);
  dir.position.set(1, 2, 1);
  scene.add(dir);
  gridHelper = new THREE.GridHelper(20000, 20, 0x94a3b8, 0xcbd5e1);
  scene.add(gridHelper);
  axesHelper = new THREE.AxesHelper(2000);
  axesHelper.visible = true;
  scene.add(axesHelper);
  raycaster = new THREE.Raycaster();
  pointer = new THREE.Vector2();
  canvas.addEventListener("pointerdown", onPointerDown);
  window.addEventListener("resize", onResize);
  document.addEventListener("visibilitychange", function () {
    visible = document.visibilityState !== "hidden";
  });
  startLoop();
}

export async function mountTwinViewer(canvas, selectCb) {
  onSelect = selectCb;
  if (!(await ensureThree())) return false;
  initHost(canvas);
  onResize();
  return true;
}

export function setTwinVisible(on) {
  visible = !!on;
  if (on) startLoop();
}

export function setLowPower(on) {
  lowPower = !!on;
}

export function setAxesVisible(on) {
  if (axesHelper) axesHelper.visible = !!on;
}

export function setGridVisible(on) {
  if (gridHelper) gridHelper.visible = !!on;
}

export function loadTwinScene(sceneDto) {
  if (!THREE || !scene) {
    setStatus("뷰어 미준비");
    return;
  }
  clearSceneContent();
  rootGroup = new THREE.Group();
  overlayGroup = new THREE.Group();
  scene.add(rootGroup);
  scene.add(overlayGroup);
  const map = metaMap(sceneDto && sceneDto.objects);
  const geos = (sceneDto && sceneDto.geometry) || [];
  for (let i = 0; i < geos.length; i++) {
    const g = geos[i];
    const o = map[g.objectId] || { objectId: g.objectId, objectType: "PIPE", sourceId: "" };
    const meta = {
      objectId: o.objectId,
      objectType: o.objectType,
      sourceId: o.sourceId,
      sourceType: o.sourceType
    };
    if (g.primitive === "box") addBox(g, meta);
    else if (g.primitive === "sphere") addSphere(g, meta);
    else if (g.primitive === "cylinder") addCylinder(g, meta);
  }
  fitToRoot();
  const trust = sceneDto && sceneDto.coordinateSystem ? sceneDto.coordinateSystem.trust : "unverified";
  const partial = sceneDto && sceneDto.limits && sceneDto.limits.partialScene;
  setStatus(
    "표시 " +
      geos.length +
      " · 좌표 " +
      trust +
      (partial ? " · 일부만 표시(상한)" : "") +
      " · Pipe 직선/장비 박스 근사"
  );
}

export function showSpaceBoxes(spaces) {
  if (!overlayGroup || !THREE) return;
  while (overlayGroup.children.length) {
    const c = overlayGroup.children[0];
    overlayGroup.remove(c);
    disposeObject(c);
  }
  (spaces || []).forEach(function (s) {
    const sx = Math.max(100, s.sizeX || 1000);
    const sy = Math.max(100, s.sizeY || 1000);
    const sz = Math.max(100, s.sizeZ || 1000);
    const geo = new THREE.BoxGeometry(sx, sy, sz);
    const mat = new THREE.MeshStandardMaterial({
      color: 0x38bdf8,
      transparent: true,
      opacity: 0.12,
      depthWrite: false
    });
    const mesh = new THREE.Mesh(geo, mat);
    mesh.position.set(
      (s.posX || 0) + sx * 0.5,
      (s.posY || 0) + sy * 0.5,
      (s.posZ || 0) + sz * 0.5
    );
    mesh.userData = { objectId: s.objectId || ("space:" + s.name), objectType: "SPACE" };
    overlayGroup.add(mesh);
  });
}

export function showSpareMarkers(items) {
  if (!overlayGroup || !THREE) return;
  (items || []).forEach(function (it) {
    if (it.missingCoord) return;
    const r = Math.max(30, (it.size || 40) * 0.4);
    const geo = new THREE.SphereGeometry(r, 10, 8);
    const mat = new THREE.MeshStandardMaterial({
      color: it.matched ? 0xeab308 : 0x14b8a6,
      metalness: 0.1,
      roughness: 0.4
    });
    const mesh = new THREE.Mesh(geo, mat);
    mesh.position.set(it.posX || 0, it.posY || 0, it.posZ || 0);
    const oid = it.objectId || ("poc:" + (it.instanceId || ""));
    mesh.userData = {
      objectId: oid,
      objectType: it.matched ? "SPARE_MATCH" : "SPARE",
      sourceId: it.instanceId || ""
    };
    overlayGroup.add(mesh);
    selectables.push(mesh);
    meshById[oid] = mesh;
  });
}

export function highlightTrace(traceDto) {
  const ids = [];
  if (traceDto && traceDto.sceneObjectIds) {
    traceDto.sceneObjectIds.forEach(function (id) { ids.push(id); });
  }
  if (traceDto && traceDto.visitedObjectIds) {
    traceDto.visitedObjectIds.forEach(function (id) { ids.push(id); });
  }
  if (traceDto && traceDto.branches) {
    traceDto.branches.forEach(function (b) {
      (b.sceneObjectIds || []).forEach(function (id) { ids.push(id); });
      (b.pipeIds || []).forEach(function (p) { ids.push("pipe:" + p); });
    });
  }
  setHighlight(ids);
}

export function highlightIdsList(ids) {
  setHighlight(ids || []);
}

export function stopReplay() {
  if (replayTimer) {
    clearInterval(replayTimer);
    replayTimer = null;
  }
}

export function playJourney(steps, intervalMs) {
  stopReplay();
  const list = steps || [];
  if (!list.length) return;
  let i = 0;
  const tick = function () {
    const step = list[i];
    const ids = (step && step.sceneObjectIds) || (step && step.objectId ? [step.objectId] : []);
    setHighlight(ids);
    if (ids[0]) focusObject(ids[0]);
    i++;
    if (i >= list.length) stopReplay();
  };
  tick();
  replayTimer = setInterval(tick, intervalMs || 700);
}

export function focusTwinObject(objectId) {
  return focusObject(objectId);
}

export function selectTwinObject(objectId) {
  selectObject(objectId, false);
}

export function resize() {
  onResize();
}

export function disposeTwinViewer() {
  stopReplay();
  stopLoop();
  clearSceneContent();
  if (renderer) {
    renderer.dispose();
    renderer = null;
  }
  scene = null;
  camera = null;
  controls = null;
}
