Place offline three.js build files here (SVDI / closed network).

Required (shipped in repo for 0.170.0):
  three.module.js     <- npm three@0.170.0 build/three.module.js
  OrbitControls.js    <- examples/jsm/controls/OrbitControls.js (same version)
  LICENSE

OrbitControls.js must import from './three.module.js' (not bare 'three')
so SVDI browsers without import-map fallback still resolve offline.
index.html also keeps an importmap for "three" as backup.

Portal serves:
  /assets/jcs-ui/vendor/three/0.170.0/

Do not use CDN URLs.
