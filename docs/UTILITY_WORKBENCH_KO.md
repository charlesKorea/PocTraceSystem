# Utility Intelligence Workbench

기준: 2026-12-15. Matching 엔진을 교체하지 않고 **분석 레이어**로 추가.

## 위치

- Web: `#panel-what-if` ATM Step2 · `#wbShell` / `POST /api/spare/workbench`
- Core: `UtilityWorkbenchAnalyzer` façade + Phase 2–6 서비스 (`EquipmentDiscovery` · `FloorClassification` · Demand/Supply/Balance/Recommend) · `FloorBandConfig` · `NearestSpareNozzleMatcher` / `SlpmFlowConfig`
- 분리 상세: `docs/UTILITY_INTELLIGENCE_PHASE2_6_KO.md`

## 정의 (검증된 범위)

| 지표 | 의미 |
|------|------|
| Design demand | 그룹 설비 Matching 대상 POC Size→SLPM 합 |
| Local spare | 층·UT별 **미연결 spare** 노즐 Size→SLPM 합 |
| Local connected | 연결 노즐 Size→SLPM (참고). **계통 공급 아님** |
| Supply margin | local spare − demand |
| Verified system supply | **없음** → UI에 `LOCAL_NOZZLE_CAPACITY` / DATA INSUFFICIENT 가능 |

## 설비 그룹

검색 시드와 **같은 Tag 또는 같은 건설코드** 설비(부모만).

## 층

`SharedCachePath\FloorBands.json` Z(mm) 밴드. 기본: 1F&lt;5400, 2F&lt;12950, 3F≥12950.  
`confidence=estimated` — Floor DB 열 없음.

## 추천

기존 spare 자격·UT 호환·반경/BDI 유지. Top 3, 시나리오 내 용량 예약(DB 미기록). 거리는 3D 직선(배관 경로 길이 아님).

## Phase 1 UX · Phase 7–10 마무리

- 스펙: `docs/UTILITY_INTELLIGENCE_UX_SPEC.md` · 릴리즈: `docs/UTILITY_INTELLIGENCE_RELEASE_NOTES_KO.md`
- 검색: `#wbSearch` · Empty: `#wbEmptyState` · Mock: `localStorage.wbUiMock=1`
- Rec/Compare: APPLY 없음 · Compare 최대 3
- Map: Canvas 2D · Open Twin → 기존 Twin + POC 강조 시도
- What-if: ΔXYZ 재분석 · Matching what-if와 분리 · SIMULATED only
- Matching 상세: `#spareMatchDetail` (동일 Equipment ID)

## UI (Parts 10–16)

`#wbDashboard` 안 (floors/deficits 이후):

| ID / 영역 | 역할 |
|-----------|------|
| `#wbRecPanel` · `.wb-rec-card` | Rank·Nozzle·UT·Floor·Distance·Available/Required/Remaining·Score·Eligibility + VIEW LOCATION / COMPARE / SIMULATE CONNECTION (읽기 전용, **APPLY/CONNECT 없음**) |
| `#wbCompareMatrix` · `#wbCompareClear` | 후보 최대 3개 비교 행렬 (Utility/Distance/Capacity/Floor/Status) |
| `#wbFloorMap` | Canvas 2D XY · `mapPoints` + `wbFloorFilter` · equipment 녹/적, spare 청, connected 회, 선택 amber 점선 · `#wbTwinLink`는 Twin 내비만 (로드 강제 없음) |
| `#wbSimPanel` · `#wbSimRun` | What-if: 현재 ΔXYZ로 workbench 재POST · `wbBaselineReport` vs 현재 · SIMULATED 배지 · DB 미기록 |
| `#wbExpandables` · `#wbEqDetails` · `#wbQualityDetails` | 설비 목록 · dataQuality/warnings 배지 (CONFIRMED/ESTIMATED/UNAVAILABLE) |
| `#spareMatchDetail` | Matching 엔지니어링 표 (기존 ID 유지, `#spareMatchEngDetails`로 접기 가능) |

상태 변수: `wbReport`, `wbBaselineReport`, `wbCompareSet`, `wbSelectedRecKey`, `wbSimConnectRec`. 층 필터는 재조회 없이 클라이언트 필터·맵 재그림.

## 미구현 (후속)

3D Connection Explorer, donut·스택 차트 고도화, upstream 배관 용량, DB write APPLY.
