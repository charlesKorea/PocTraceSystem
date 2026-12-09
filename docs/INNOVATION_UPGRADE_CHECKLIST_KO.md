# Innovation Upgrade — 검증 체크리스트

| 항목 | Cloud Agent | SVDI 현장 |
|------|-------------|-----------|
| Three vendor 파일 존재 | 확인 | 확인 |
| OrbitControls `./three.module.js` import | 확인 | WebGL 로드 |
| `/api/twin/search|scene|trace|spaces|changes|review-pack` 라우트 | 코드 확인 | 스모크 |
| Scene Tree / Health / Replay UI | 마크업·JS 확인 | 클릭·Locate |
| Coordinate Trust `unverified` 표시 | 코드 확인 | 배지 문구 |
| Spare overlay = `/api/spare/match` 재사용 | 코드 확인 | 매칭 색 |
| TraceEngine / GraphCache v17 변경 없음 | diff 확인 | 기존 Trace 회귀 |
| What-if Simulator / Congestion Heatmap | **미구현(P2)** | 구현 금지(검증 전) |
| Scene 50/100/400 pipe 로드 ms · FPS · 외부망 0 | 불가 | 측정 후 기록 |

## 수동 스모크 (SVDI)

1. Web → Twin · x2_m Cache 로드
2. Tag 검색 → MAIN 후보 선택 → Scene
3. Health 이슈 클릭 → 3D focus
4. Trace → Branch 선택 → Replay ▶
5. Space / Change(OpTime) / Spare overlay / Review HTML 저장
6. DevTools Network: CDN·외부 three 요청 0건

미검증: WebGL 성능, 좌표축 실측, Space Diff Change Radar.
