# Utility Intelligence — Phase 1 UX Spec

| 항목 | 내용 |
|------|------|
| 단계 | Phase 1 (프론트 UX · Matching 로직 변경 없음) |
| 기준 | `docs/UTILITY_INTELLIGENCE_AUDIT.md` |
| 테마 | Premium Industrial Engineering · 기존 CSS 변수 + Workbench 토큰 |
| 언어 | ko / zh (i18n). 기술어 Utility·Nozzle·POC·SLPM·BDI·What-if는 영문 유지 |

---

## 1. Information architecture

```
#panel-what-if (ATM)
  Step1 Cache
  Step2 Work
    #spareMatchJobCard          Loading (analyze / match)
    #wbShell                    Utility Intelligence
      Search header             Equipment ID + ANALYZE
      Model note                LOCAL / ESTIMATED 고지
      #wbEmptyState             분석 전 empty
      #wbDashboard              분석 후
        KPI summary
        Floor balance
        Deficit | Recommendations
        Utility table
        Compare
        Floor map (2D)
        What-if Before/After
      Expandables               Equipment · Data quality
    #spareMatchDetail           기존 Matching 엔지니어링 (유지)
```

Progressive disclosure: 전체 상태 → 층 → UT/Deficit → 추천 → 맵/시뮬 → 상세 표.

---

## 2. Wireframe (요약)

**Viewport 1**
- 좌/상: 제품명 UTILITY INTELLIGENCE + 부제
- 검색: Lookup(Tag/건설코드) + Equipment ID + ANALYZE
- 상태 한 줄 (idle / loading / error / done)
- 모델 배지: floor=Z-band ESTIMATED · supply=local spare

**Viewport 2 (분석 후)**
- KPI 6칩: Equipment · Demand · Spare · Margin · Deficit count · Status
- Floor 카드 1F/2F/3F (+ All)
- 2열: Deficit 리스트 | Recommendation 카드
- Utility 표 (compact)
- Compare / Map / What-if (접히지 않되 아래로)
- details: Equipment · Quality

**Matching 블록**은 하단 유지 (Preview · ΔXYZ · Match · Excel/HTML · 표).

---

## 3. Component hierarchy

| Logical | DOM |
|---------|-----|
| UtilityIntelligencePage | `#wbShell` |
| EquipmentSearchPanel | `#wbSearch` |
| UtilitySummaryCards | `#wbKpis` |
| FloorBalancePanel | `#wbFloorCards` |
| SupplyDeficitPanel | `#wbDeficitList` |
| NozzleRecommendationPanel | `#wbRecPanel` |
| UtilityBreakdownPanel | `#wbUtilTable` |
| NozzleComparisonPanel | `#wbCompareSection` |
| FloorMapPanel | `#wbMapSection` |
| WhatIfSimPanel | `#wbSimPanel` |
| EngineeringDetailPanel | `#wbExpandables` + `#spareMatchDetail` |

---

## 4. Color system

기존 `jcs-glass` 토큰 우선. Workbench 강조:

| 역할 | Light | Dark |
|------|-------|------|
| Surface | `--card` / `--card-solid` | 동일 변수 |
| Accent | `--primary` / sky | `--primary` |
| Sufficient | `--ok` | `--ok` |
| Warning | `--warn` | `--warn` |
| Deficit | `--danger` | `--danger` |
| Insufficient/Unknown | `--muted` + `--chip` | 동일 |
| Map spare | `#38BDF8` 계열 (CSS `--wb-spare`) | 동일 |
| Map recommend | `#E8A23B` (`--wb-rec`) | 동일 |

과한 glass/glow/게임풍 금지.

---

## 5. Typography

| 용도 | 크기 |
|------|------|
| Page title `.wb-title` | 24–28px |
| Section `.wb-panel-title` | 16–18px |
| KPI value | 26–32px |
| Body | 13–14px |
| Meta / note | 11–12px |

폰트: 기존 Pretendard/앱 스택.

---

## 6. Responsive

- ≥1100px: deficit|rec 2열, KPI wrap
- &lt;1100px: 1열 스택, map canvas `width:100%`
- 긴 ko/zh 라벨: chip wrap, `min-width:0`

---

## 7. Interaction

| 행동 | 결과 |
|------|------|
| ANALYZE | `POST /api/spare/workbench` · jobcard loading · dashboard 표시 |
| Floor card | 클라이언트 필터 (재요청 없음) |
| Deficit / FIND ALT | 추천 패널 포커스 |
| VIEW LOCATION | map highlight |
| COMPARE | 최대 3 · matrix |
| SIMULATE CONNECTION | 읽기 전용 하이라이트 (DB 미기록) |
| RUN SIMULATION | ΔXYZ로 workbench 재호출 · Before/After |
| Open Twin | `data-nav=twin` (로드 강제 없음) |

APPLY / CONNECT 쓰기 버튼 **없음**.

---

## 8. States

| State | UI |
|-------|-----|
| Empty | `#wbEmptyState` — Cache·키 안내 |
| Loading | `#spareMatchJobCard` + ring |
| Error | `#wbStatus` 오류 문구 |
| Done | `#wbDashboard` + expandables |
| No deficit | Deficit 패널 empty hint |
| No rec | Rec 패널 empty hint |
| DATA INSUFFICIENT | 회색 pill · green 금지 |

---

## 9. Localization

- 모든 신규 라벨 `data-i18n` / `t("wb*")`
- Technical terms English where appropriate
- 숫자 `fmtNum` · 단위 SLPM 노출
- zh 줄바꿈으로 카드 깨짐 방지 (flex-wrap)

---

## 10. Mock vs production

| 모드 | 조건 | 동작 |
|------|------|------|
| Production (기본) | 항상 | 실 API `/api/spare/workbench` |
| UI mock | `localStorage.wbUiMock === "1"` | ANALYZE 시 고정 스키마 mock **한 번** 렌더. 배지 `MOCK DATA` 표시. Matching API는 그대로 실호출 |

Mock은 프로토타입 전용. 기본 OFF. 예시 수치를 코드 상수로 하드코딩해 production 경로에 넣지 않음.

---

## 11. Phase 1 non-goals

- Matching/Core 규칙 변경
- 신규 API
- GraphCache/DB write
- 신규 3D 엔진
- Phase 2+ 서비스 분리

---

## 12. Validation checklist (Phase 1 + 7–10)

- [x] Matching Preview/Match/Excel/HTML ID 유지 (로직 미변경)
- [x] Workbench ANALYZE → 실 API (mock 분리)
- [x] Compare 행렬 · APPLY 없음 문구
- [x] Map empty · Twin Open focus 훅
- [x] What-if ΔXYZ · SIMULATED disclaimer
- [x] ko / zh 키 추가
- [x] JS 파싱 (에이전트)
- [ ] light / dark · 콘솔 · SVDI 실기동 — **미검증**
