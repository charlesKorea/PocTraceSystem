/**
 * Digital Twin MVP viewer (Three.js local vendor).
 * Expects:
 *   /assets/jcs-ui/vendor/three/0.170.0/three.module.js
 *   /assets/jcs-ui/vendor/three/0.170.0/OrbitControls.js
 */
const THREE_BASE = "/assets/jcs-ui/vendor/three/0.170.0";

let THREE = null;
let OrbitControls = null;
let renderer = null;
let scene = null;
let camera = null;
let controls = null;
let rootGroup = null;
let selectables = [];
let selectedId = null;
let highlightIds = {};
let animId = 0;
let raycaster = null;
let pointer = null;
let onSelect = null;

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
      "Three.js 파일을 찾지 못했습니다. wwwroot/assets/jcs-ui/vendor/three/0.170.0/ 에 three.module.js 와 OrbitControls.js 를 두세요. (" +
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
      if (Array.isArray(child.material)) {
        for (let i = 0; i < child.material.length; i++) child.material[i].dispose();
      } else child.material.dispose();
    }
  });
}

function clearScene() {
  if (!rootGroup || !scene) return;
  scene.remove(rootGroup);
  disposeObject(rootGroup);
  rootGroup = null;
  selectables = [];
  selectedId = null;
  highlightIds = {};
}

function initHost(canvas) {
  if (renderer) return;
  const w = Math.max(320, canvas.clientWidth || 640);
  const h = Math.max(240, canvas.clientHeight || 420);
  renderer = new THREE.WebGLRenderer({ canvas: canvas, antialias: true, alpha: true });
  renderer.setPixelRatio(Math.min(window.devicePixelRatio || 1, 2));
  renderer.setSize(w, h, false);
  scene = new THREE.Scene();
  scene.background = new THREE.Color(0xf3f5f7);
  camera = new THREE.PerspectiveCamera(50, w / h, 1, 5e6);
  camera.position.set(3000, 3000, 3000);
  controls = new OrbitControls(camera, canvas);
  controls.enableDamping = true;
  const hemi = new THREE.HemisphereLight(0xffffff, 0x444444, 1.0);
  scene.add(hemi);
  const dir = new THREE.DirectionalLight(0xffffff, 0.65);
  dir.position.set(1, 2, 1);
  scene.add(dir);
  const grid = new THREE.GridHelper(20000, 20, 0x94a3b8, 0xcbd5e1);
  grid.position.y = 0;
  scene.add(grid);
  raycaster = new THREE.Raycaster();
  pointer = new THREE.Vector2();
  canvas.addEventListener("pointerdown", onPointerDown);
  window.addEventListener("resize", onResize);
  loop();
}

function loop() {
  animId = requestAnimationFrame(loop);
  if (controls) controls.update();
  if (renderer && scene && camera) renderer.render(scene, camera);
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
  return 0x94a3b8;
}

function applyMaterials() {
  for (let i = 0; i < selectables.length; i++) {
    const m = selectables[i];
    if (!m.userData) continue;
    const c = colorFor(m.userData.objectId, m.userData.objectType);
    if (m.material && m.material.color) m.material.color.setHex(c);
  }
}

function selectObject(objectId, fire) {
  selectedId = objectId;
  applyMaterials();
  if (fire && typeof onSelect === "function") onSelect(objectId);
}

function setHighlight(ids) {
  highlightIds = {};
  if (ids && ids.length) {
    for (let i = 0; i < ids.length; i++) highlightIds[ids[i]] = true;
  }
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

function addBox(g, meta) {
  const geo = new THREE.BoxGeometry(g.sx || 800, g.sy || 800, g.sz || 800);
  const mat = new THREE.MeshStandardMaterial({ color: colorFor(g.objectId, "EQUIPMENT"), metalness: 0.1, roughness: 0.55 });
  const mesh = new THREE.Mesh(geo, mat);
  mesh.position.set(g.cx || 0, g.cy || 0, g.cz || 0);
  mesh.userData = meta;
  rootGroup.add(mesh);
  selectables.push(mesh);
}

function addSphere(g, meta) {
  const r = Math.max(15, g.radius || 40);
  const geo = new THREE.SphereGeometry(r, 12, 10);
  const mat = new THREE.MeshStandardMaterial({ color: colorFor(g.objectId, "POC"), metalness: 0.05, roughness: 0.45 });
  const mesh = new THREE.Mesh(geo, mat);
  mesh.position.set(g.cx || 0, g.cy || 0, g.cz || 0);
  mesh.userData = meta;
  rootGroup.add(mesh);
  selectables.push(mesh);
}

function addCylinder(g, meta) {
  const ax = new THREE.Vector3(g.x1, g.y1, g.z1);
  const bx = new THREE.Vector3(g.x2, g.y2, g.z2);
  const dir = new THREE.Vector3().subVectors(bx, ax);
  const len = dir.length();
  if (len < 1e-3) return;
  const radius = Math.max(5, (g.diameterMm || 50) * 0.5);
  const geo = new THREE.CylinderGeometry(radius, radius, len, 10, 1, false);
  const mat = new THREE.MeshStandardMaterial({ color: colorFor(g.objectId, "PIPE"), metalness: 0.15, roughness: 0.5 });
  const mesh = new THREE.Mesh(geo, mat);
  mesh.position.copy(ax).add(bx).multiplyScalar(0.5);
  mesh.quaternion.setFromUnitVectors(new THREE.Vector3(0, 1, 0), dir.clone().normalize());
  mesh.userData = meta;
  rootGroup.add(mesh);
  selectables.push(mesh);
}

function metaFor(objectId, objects) {
  if (!objects) return { objectId: objectId, objectType: "PIPE", sourceId: "" };
  for (let i = 0; i < objects.length; i++) {
    if (objects[i].objectId === objectId) {
      return {
        objectId: objects[i].objectId,
        objectType: objects[i].objectType,
        sourceId: objects[i].sourceId,
        sourceType: objects[i].sourceType
      };
    }
  }
  return { objectId: objectId, objectType: "PIPE", sourceId: "" };
}

export async function mountTwinViewer(canvas, selectCb) {
  onSelect = selectCb;
  if (!(await ensureThree())) return false;
  initHost(canvas);
  onResize();
  return true;
}

export function loadTwinScene(sceneDto) {
  if (!THREE || !scene) {
    setStatus("뷰어가 준비되지 않았습니다.");
    return;
  }
  clearScene();
  rootGroup = new THREE.Group();
  scene.add(rootGroup);
  const geos = (sceneDto && sceneDto.geometry) || [];
  const objects = (sceneDto && sceneDto.objects) || [];
  for (let i = 0; i < geos.length; i++) {
    const g = geos[i];
    const meta = metaFor(g.objectId, objects);
    if (g.primitive === "box") addBox(g, meta);
    else if (g.primitive === "sphere") addSphere(g, meta);
    else if (g.primitive === "cylinder") addCylinder(g, meta);
  }
  fitToRoot();
  const unit = sceneDto && sceneDto.coordinateSystem ? sceneDto.coordinateSystem.unit : "mm";
  const up = sceneDto && sceneDto.coordinateSystem ? sceneDto.coordinateSystem.upAxis : "unverified";
  setStatus(
    "표시 " +
      geos.length +
      " · 단위 " +
      unit +
      " · 축 " +
      up +
      (sceneDto && sceneDto.warnings && sceneDto.warnings.length ? " · 경고 " + sceneDto.warnings.length : "")
  );
}

export function highlightTrace(traceDto) {
  const ids = [];
  if (traceDto && traceDto.visitedObjectIds) {
    for (let i = 0; i < traceDto.visitedObjectIds.length; i++) ids.push(traceDto.visitedObjectIds[i]);
  }
  if (traceDto && traceDto.branches) {
    for (let b = 0; b < traceDto.branches.length; b++) {
      const pipes = traceDto.branches[b].pipeIds || [];
      for (let p = 0; p < pipes.length; p++) ids.push("pipe:" + pipes[p]);
    }
  }
  setHighlight(ids);
}

export function resize() {
  onResize();
}

export function disposeTwinViewer() {
  if (animId) cancelAnimationFrame(animId);
  animId = 0;
  clearScene();
  if (renderer) {
    renderer.dispose();
    renderer = null;
  }
  scene = null;
  camera = null;
  controls = null;
}
