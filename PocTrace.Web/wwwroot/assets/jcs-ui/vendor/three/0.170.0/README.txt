three.js 0.170.0 — Git에는 바이너리 생략 (용량).

현장 SVDI / 로컬 wwwroot에 아래를 둔다 (이미 있으면 유지, 갱신 시에만 덮어쓰기):
  three.module.js      <- npm three@0.170.0 build/three.module.js
  OrbitControls.js     <- examples/jsm/controls/OrbitControls.js
                         import 는 './three.module.js' (bare 'three' 금지)
  LICENSE

Portal URL:
  /assets/jcs-ui/vendor/three/0.170.0/three.module.js
  /assets/jcs-ui/vendor/three/0.170.0/OrbitControls.js

없으면 Twin 메뉴만 실패. C# 빌드는 영향 없음.
CDN 금지. 상세: docs/ASSETS_OFFLINE_KO.md
