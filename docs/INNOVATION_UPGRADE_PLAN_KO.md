# Innovation Upgrade — 갭 분석·구현 계획

| 항목 | 내용 |
|------|------|
| 원문 | SCS PocTrace 혁신 업그레이드 10가지 코드분석 |
| 기준 | Twin L1/L2 MVP (`TwinSceneBuilder`, `twin-viewer.js`, `/api/twin/*`) |
| 작성 | 2026-12-10 Asia/Shanghai |
| 상태 | Phase A–C 코드 반영 · P2 미구현 · SVDI WebGL **미검증** |
| 원칙 | TraceEngine·GraphCache v17 불변 · 오프라인 · 추측 좌표/완료율 금지 · 미검증 명시 |
| 체크 | `docs/INNOVATION_UPGRADE_CHECKLIST_KO.md` |

---

## 1. 설계서 vs 실제 코드 갭

| 영역 | 설계/Innovation | 현재 코드 | 조치 |
|------|-----------------|-----------|------|
| API | scene/object/trace/spaces | 구현됨 | 유지·확장 |
| UI | Workbench(트리·속성·이슈·Branch) | Toolbar + Canvas + JSON `<pre>` | **P0 개편** |
| Object ID | 단일 규칙 | Scene=`equipment/poc/pipe`, Trace에 `node:` 혼재 | **정규화** |
| Quality | 설명 가능 이슈+Locate | seed POC 집계 + JSON | **Health Radar** |
| 좌표 | Trust/Calibration | `unverified` 문자열만 | **배지+Preview** |
| Trace | Journey Replay | 일괄 highlight + branch 버튼 | **단계 Replay** |
| BFS/Owner | 인덱스·방문맵 | 전 Node 스캔·재큐 가능 | **성능 수정** |
| Multi-EP | 명시 | 첫 2 endpoint만 | **경고·메타** |
| Viewer | pause·저사양·Map | 상시 RAF·metaFor O(N²) | **수정** |
| Three vendor | 필수 | README만 | **반입 시도·문서** |
| Space 3D | Navigator | JSON spaces만 | **P1** |
| Change | Radar | 없음 (OpTime 필드는 Pipe에 있음) | **P1 1단계 OpTime** |
| Spare 3D | Finder | Matching API만 | **P1 연결** |
| Review | Evidence | 없음 | **P1 HTML pack** |
| What-if / Congestion | P2 | 없음 | **검증 후 (이번 PR 미구현)** |

### 재사용 가능 (변경 금지)

- `TraceEngine` / Trace 결과 · `NearestSpareNozzleMatcher` · `InspectionHistory` · GraphCache 읽기 · jcs-glass KO/ZH

### 회귀 위험

| 위험 | 완화 |
|------|------|
| Twin API 필드 추가가 기존 클라이언트를 깨뜨림 | 필드 **추가만**, 기존 키 유지 |
| index.html Twin 패널 DOM 교체 | `data-panel="twin"`만 교체, 다른 메뉴 비터치 |
| Spare/Trace 엔진 | Twin 전용 코드만 수정 |
| GraphCache | 포맷/버전 **변경 없음** |

---

## 2. 단계별 구현

### Phase A (이번 작업 포함) — Correctness
- Owner 자식 인덱스 1회 구축, BFS 방문맵
- ObjectId 정규화 (Trace→Scene)
- Quality 이슈 목록 확장, near-zero를 `coordinateSuspect`로 표기
- Multi-endpoint 메타/경고
- Viewer: object Map, RAF pause, pixelRatio 기본 1, dispose 유지
- Three vendor 확보 시도

### Phase B — P0
1. Guided Workbench UX  
2. Coordinate Trust 배지 + 축/Grid Preview (승인 프로필은 localStorage만, 기본 미적용)  
3. Connection Health Radar (이슈 리스트 + 3D 찾기)  
4. Trace Journey Replay (branch·step·재생)

### Phase C — P1 (이번 작업에 골격)
- Space 박스 + 목록 선택 Fit  
- Change: Scene 내 Pipe OpTime 필터(스냅샷 Diff는 후속)  
- Spare 후보 overlay (기존 `/api/spare/match` 결과 소비)  
- Review Room: 메모·이슈 체크 + self-contained HTML export

### Phase D — P2
- What-if / Congestion: **구현하지 않음** (문서·플래그만)

---

## 3. 영향 파일

| 파일 | 변경 |
|------|------|
| `PocTrace.Web/TwinSceneBuilder.cs` | 성능·Quality·ID·search/health |
| `PocTrace.Web/PortalService.cs` | twin search 등 |
| `PocTrace.Web/PortalServer.cs` | 라우트 |
| `PocTrace.Web/PocTrace.Web.csproj` | Compile Include |
| `wwwroot/.../twin-viewer.js` | Workbench viewer |
| `wwwroot/.../twin-workbench.js` | UI 로직 분리(신규) |
| `wwwroot/index.html` | Twin 패널 마크업 |
| `wwwroot/.../jcs-glass.css` | Workbench 레이아웃 |
| `docs/INNOVATION_*` | 본 계획·갭 |
| `vendor/three/0.170.0/*` | 가능 시 바이너리 |

---

## 4. 테스트·성능 (Cloud 한계)

- MSBuild/SVDI WebGL **불가** → 논리 검증용 소형 fixture 문서 + 수동 체크리스트
- 측정 항목(현장): Scene 50/100/400 pipe 로드 ms, FPS, heap, 외부 네트워크 0건
