# Utility Intelligence — Phase 0 Technical Audit

| 항목 | 내용 |
|------|------|
| 작성 | 2026-12-15 |
| 범위 | 분석 전용 (애플리케이션 코드 미변경) |
| 기준 브랜치 | `main` (Workbench 선행 커밋 포함: `0fd0df9`~`671d1eb`) |
| 검증 | Cloud VM 코드·문서 열람. **SVDI 실기동·실캐시 미검증** |

---

## 1. Current architecture

```
Admin (D:\PocAdmin) → GraphCache_{db}/ (SharedCachePath, 기본 X:\jHOOK\PocTraceData)
                              ↓ 읽기 전용
PocTrace.Web (HttpListener 127.0.0.1:5088)
  PortalServer → PortalService
    → GraphCacheManager / NearestSpareNozzleMatcher / UtilityWorkbenchAnalyzer
  wwwroot/index.html + assets/jcs-ui/ (offline, no CDN)
```

| 층 | 역할 |
|----|------|
| Web UI | `#panel-what-if` ATM + `#wbShell` Workbench + Matching 표 |
| Web API | `/api/spare/*` (Admin 라이선스 게이트) |
| Core Spare | Rules · Matcher · SlpmFlowConfig · FloorBandConfig · UtilityWorkbenchAnalyzer |
| Core Cache | nodes/pocs/pipes + BDI(v16) + spaces(v16, DDW) + composite(v17) + utcompat(v18) |
| Twin | `#panel-twin` Three.js vendor 로컬 · x2_m · TraceEngine 재사용 |

참고 문서: `AGENTS.md`, `DEVELOPER_HANDOFF_KO.md`, `SPARE_NOZZLE_KO.md`, `UTILITY_WORKBENCH_KO.md`, `DIGITAL_TWIN_*`, `Web_Table_Layout_Guide_KO.md`, `PocTrace.Web/README.md`.  
VOC 초안(`VOC_Nearest_*`, `VOC_Spare_*`, `VOC_Web_UX_Review_KO.md`)은 **SPARE_NOZZLE / Workbench 문서로 대체**된 참고용.

---

## 2. Existing Nozzle Matching workflow

1. ATM Step1: Line Cache 로드 (`EnsureLoaded` / 기존 job ring).
2. ATM Step2: Tag 또는 건설코드 입력 → Preview(main 좌표) → Matching 실행.
3. Matching: BDI 우선 → 반경 내 UT 호환 spare → Size capacity · 유량NG · 더나은조건 열.
4. Excel/HTML 다운로드.
5. **추가(선행)**: `#wbAnalyzeBtn` → `POST /api/spare/workbench` → KPI/층/Deficit/추천/맵/What-if UI.

Hitmap(`#panel-spare-heatmap`)은 **x2_m만**. Matching/Workbench는 **x1/x2/x2_2/x2_m**.

---

## 3. Reusable frontend components

| 자산 | 경로 / ID | 재사용 |
|------|-----------|--------|
| ATM shell | `.panel.atm`, `#pipeNextBtn`, cache-mount | 유지 |
| Matching panel | `#panel-what-if`, `#spareMatchStepCache/Work` | 유지 |
| Workbench shell | `#wbShell`, `#wbDashboard`, KPI/floor/deficit/rec | Phase 1에서 정리·분리 가능 |
| Floor map | `#wbFloorMap` Canvas | Phase 8 확장 베이스 |
| Compare / Sim | `#wbCompareMatrix`, `#wbSimPanel` | Phase 7/9 정리 |
| Twin | `#panel-twin`, `twin-viewer.js`, Three vendor | Phase 8 연동 |
| Hitmap canvas | `#spareHeatCanvas` | 패턴 참고 |
| i18n | `I18N.ko` / `I18N.zh` | 필수 |
| Theme | CSS vars light/dark | 필수 |
| Table guide | `Web_Table_Layout_Guide_KO.md` | 상세 표 |

---

## 4. Reusable backend services

| 서비스 | 파일 | 비고 |
|--------|------|------|
| `NearestSpareNozzleMatcher` | `Engine/SpareNozzle/NearestSpareNozzleMatcher.cs` | Matching 본체. **교체 금지** |
| `SpareNozzleRules` | `SpareNozzleRules.cs` | spare 자격·UT·거리·SizeCapacity |
| `SlpmFlowConfig` | `SlpmFlowConfig.cs` | Size→SLPM · margin · Admin JSON |
| `FloorBandConfig` | `FloorBandConfig.cs` | Z밴드 층 · **ESTIMATED** |
| `UtilityWorkbenchAnalyzer` | `UtilityWorkbenchAnalyzer.cs` | Phase 2–6 façade (서비스 조합) |
| `SpareNozzleExcel/HtmlReport` | 보고 | Matching 전용 |
| TwinSceneBuilder | Twin | Scene/spaces |
| `NozzleStartResolver` | ReverseTrace | **Spare에 재사용 금지** |

---

## 5. Existing API contracts

| Method | Path | PortalService | 비고 |
|--------|------|---------------|------|
| POST | `/api/spare/preview` | `PreviewSpareEquipment` | Matching |
| POST | `/api/spare/match` | `RunSpareMatch` | Matching |
| POST | `/api/spare/what-if` | `RunSpareMatch` (동일) | 프론트 Matching 호출 |
| POST | `/api/spare/workbench` | `RunUtilityWorkbench` | Workbench 통합 |
| POST | `/api/spare/excel` · `/html` | 보고 | |
| GET | `/api/spare/heatmap` · `/meta` | Hitmap | **x2_m** |
| Twin | `/api/twin/*` | Twin | **x2_m** · Admin |

Workbench 응답 요약: `equipmentCount`, `totalDemandSlpm`, `localSpareSlpm`, `supplyMarginSlpm`, `overallStatus`, `floors[]`, `utilities[]`, `deficits[]`, `recommendations`, `mapPoints[]`, `dataQuality`, `warnings`, `supplyModelScope=LOCAL_NOZZLE_CAPACITY`.

권장(Part 19): 신규 `/api/utility-intelligence/*`는 **기존 workbench 계약으로 충분한지 먼저 판단** 후, 필요 시 얇은 별칭만.

---

## 6. Available fields (GraphCache)

### Equipment (`NodeInfo`)
Tag, Name, ConstructionCode, Sub1/Sub2, Division/DivisionName, ModelType, PosX/Y/Z, PZ(S5D legacy), CompositeYn, ParentInstanceId, BimId, BimGroupName(노드 SQL 미적재 가능), InstanceId/NumericId.

### POC (`PocData`)
InstanceId, OwnerId, Outlet, ReferenceTag, Tag, PocName, Size, UtilityName, UtilityGroupName, PosX/Y/Z, BimDesignInfo, ConnectionOrder, PointID, ModuleName.

### Utility
이름·그룹은 POC. 호환: UtMapping.csv + `CompatibleUtilityNames`(v18).

### Coordinates
설비 Node XYZ · POC XYZ(mm). Matching/Workbench 거리는 **POC 기준 3D 직선**.

### Floor
**Floor 열 없음.** `FloorBands.json` Z컷만 (ESTIMATED). SpaceName(DDW spaces)은 Hitmap/Twin용, 층 enum 아님.

### Supply capacity
| 종류 | 가용 |
|------|------|
| Size (mm) | 있음 |
| Size→SLPM | `SlpmTables.json` (엔지니어링 프록시) |
| Outlet empty / connected | 있음 |
| Spare 판정 | Rules (BDI/ConnTag) |
| Remaining after allocation | 시나리오 내 예약만 |
| Upstream / network supply | **없음** |

---

## 7. Data availability matrix

| Required Information | Available | Source | Confidence | Action |
|----------------------|-----------|--------|------------|--------|
| Equipment ID | Yes | Tag / ConstructionCode / InstanceId | CONFIRMED | 재사용 |
| Equipment hierarchy | Partial | CompositeYn / ParentInstanceId; BIM Group **members 미캐시** | ESTIMATED | 그룹=Tag/건설코드 정책 유지. BIM 멤버십은 별 승인 |
| Floor assignment | Partial | `FloorBands.json` Z mm | ESTIMATED | 설정 레이어 유지·UNKNOWN 표시. Floor DB 열 금지 |
| Equipment coordinates | Yes | NodeInfo Pos* (v14+) | CONFIRMED* | *좌표계 trust Twin과 동일 주의 |
| Equipment POC coordinates | Yes | PocData Pos* (v15+) | CONFIRMED* | Matching/거리 기준 |
| Utility name | Yes | PocData.UtilityName | CONFIRMED | 동적 목록 |
| Utility demand flow | Partial | Size→SLPM (`SlpmFlowConfig`) | ESTIMATED | **실수요 필드 아님** — UI에 ESTIMATED |
| Connected nozzle | Yes | Outlet non-empty | CONFIRMED | 연결 여부만 |
| Nozzle Size | Yes | PocData.Size | CONFIRMED | |
| Nozzle nominal capacity | Partial | Size→SLPM | ESTIMATED | 공칭 추정 |
| Nozzle remaining capacity | Partial | 시나리오 예약 − SLPM | ESTIMATED | DB 잔량 필드 없음 |
| Upstream supply capacity | **No** | — | UNAVAILABLE | 주장 금지 · DATA INSUFFICIENT |
| Spare status | Yes | SpareNozzleRules | CONFIRMED | 규칙 변경 시 승인 |
| Utility compatibility | Yes | exact + UtMapping + utcompat | CONFIRMED | |

\*좌표는 캐시에 있으나 Twin 문서상 architectural trust는 unverified일 수 있음.

---

## 8. Missing data for demand/supply

1. **검증된 설비 Utility 수요(설계 유량)** — Size→SLPM만 존재.
2. **Upstream / 공통 배관 공급 용량·토폴로지**.
3. **공식 Floor / Level 메타데이터**.
4. **BIM Group → Instance 멤버십**.
5. **노즐 잔여 용량 실측/설계 필드** (시나리오 추정만).
6. **배관 경로 길이** (3D 직선 ≠ pipe route).

---

## 9. Technical risks

| 위험 | 영향 | 완화 |
|------|------|------|
| Size→SLPM을 실수요로 오인 | 잘못된 SUFFICIENT | ESTIMATED / DATA INSUFFICIENT 강제 |
| 노즐 SLPM 합 = 계통 공급 | 과대 공급 판정 | `LOCAL_NOZZLE_CAPACITY` 고정 문구 |
| Z밴드 ≠ 실제 층 | 층 KPI 오류 | FloorBands 설정 + UNKNOWN |
| WorkbenchAnalyzer 단일 거대 클래스 | Phase 위반·테스트 어려움 | Phase 2–6에서 서비스 분리 **완료** |
| 선행 UI가 Phase 순서 앞섬 | 리팩터 비용 | Phase 1은 **시각·IA 정리**, 로직은 단계 게이트 |
| GraphCache 전체 POC 스캔 | VDI 성능 | 인덱스/캐시 세션 재사용 · map 상한 |
| Matching 규칙 변경 | 회귀 | Rules 변경은 문서+승인 |
| GraphCache 버전 상향 | 전 제품 영향 | Phase 0–10에서 **불필요 시 금지** |

---

## 10. Recommended incremental architecture (align to Part 17)

| Phase | 목표 | 현재 상태 | Phase 진입 시 원칙 |
|-------|------|-----------|-------------------|
| **0** | Audit | **본 문서** | 코드 변경 없음 |
| **1** | UX shell only | `#wbShell` 존재 | Matching API 유지 · mock 분리 · UX_SPEC |
| **2** | Equipment + floor | **분리됨** | `EquipmentDiscoveryService` / `FloorClassificationService` |
| **3** | Demand | **분리됨** | `UtilityDemandAnalysisService` · 실수요 아님 명시 |
| **4** | Supply | **분리됨** | `UtilitySupplyAnalysisService` · upstream UNAVAILABLE |
| **5** | Balance + deficit | **분리됨** | `UtilityBalanceAnalysisService` · 상태 4종 |
| **6** | Recommend | **분리됨** | `UtilityNozzleRecommendationService` · Matcher 규칙 재사용 |
| **7** | Rec UI compare | cards/compare 존재 | APPLY 없음 · 문구 정리 |
| **8** | Map / Twin | 2D map + Twin link | TraceSketch/Twin 재사용 · 3D 신엔진 금지 |
| **9** | What-if | ΔXYZ re-analyze | 기존 what-if Matching 유지 · 시뮬 read-only |
| **10** | QA / release | 미완 | handoff + RELEASE_NOTES · SVDI 미검증 명시 |

**안전 원칙:** Matching/`NearestSpareNozzleMatcher` 불변. DDW 스키마·DB write·Cache 버전 상향 금지(승인 전). Offline only.

---

## 11. Proposed UI component structure (logical)

```
UtilityIntelligencePage (#panel-what-if / #wbShell)
  EquipmentSearchPanel
  UtilitySummaryCards (#wbKpis)
  FloorBalancePanel (#wbFloorCards)
  UtilityBreakdownPanel (#wbUtilTable)
  SupplyDeficitPanel (#wbDeficitList)
  NozzleRecommendationPanel (#wbRecPanel)
  NozzleComparisonPanel (#wbCompareMatrix)
  FloorMapPanel (#wbFloorMap)
  WhatIfSimPanel (#wbSimPanel)
  EngineeringDetailPanel (#wbExpandables + #spareMatchDetail)
```

---

## 12. Performance considerations

- 활성 GraphCache 세션 재사용 (추가 full load 금지).
- Workbench 분석당 POC 열거 **1회** (mapPoints 상한 유지).
- 층 필터·COMPARE는 클라이언트 재사용 (`wbReport`).
- Twin/Hitmap과 DOM 대량 재생성 분리 · lazy detail.
- 새 CDN/라이브러리 금지.
- VDI: Canvas 2D 우선, 3D는 기존 Twin만.

---

## 13. Files likely to need modification (after approval)

### Phase 1 (예상)
- `PocTrace.Web/wwwroot/index.html`
- `PocTrace.Web/wwwroot/assets/jcs-ui/jcs-glass.css`
- `docs/UTILITY_INTELLIGENCE_UX_SPEC.md` (신규)
- `.cursor/rules/web-portal-ui.mdc` (필요 시)

### Phase 2–6 (완료 · 코드)
- `EquipmentDiscoveryService` · `FloorClassificationService`
- `UtilityDemandAnalysisService` · `UtilitySupplyAnalysisService`
- `UtilityBalanceAnalysisService` · `UtilityNozzleRecommendationService`
- `WorkbenchAnalysisSupport` · `UtilityWorkbenchAnalyzer` façade
- 문서: `docs/UTILITY_INTELLIGENCE_PHASE2_6_KO.md`
- PortalService 계약 유지 · Release/SVDI **미검증**

### Phase 7–10
- Web UI · Twin 연동 · `DEVELOPER_HANDOFF_KO.md` · `UTILITY_INTELLIGENCE_RELEASE_NOTES_KO.md`

### 건드리지 말 것 (기본)
- Trace/Demolition/NozzleTrace 본체
- GraphCache manifest 버전
- DDW 테이블 스키마
- `NozzleStartResolver`를 spare에 연결

---

## 14. Phase 0 conclusion

### Confirmed data
Equipment Tag/Code, POC UT/Size/XYZ/Outlet/BDI, spare rules, UT compatibility, Size→SLPM config, Z-band floor config, Matching engine, Workbench API/UI skeleton.

### Missing / estimated
Official floor, BIM group membership, true demand flow, upstream supply, residual capacity field, pipe route length.

### Safest plan
1. **승인 후 Phase 1**: UX_SPEC + UI 구조 정리(로직 변경 최소).  
2. Phase 2–6: Analyzer를 서비스로 분리하며 테스트·신뢰도 라벨 강화.  
3. Phase 7–9: 기존 UI/맵/시뮬 다듬기.  
4. Phase 10: 품질·문서·SVDI 미검증 명시.

### Phase 0 STOP
**애플리케이션 코드는 변경하지 않았다.**  
**Phase 1은 명시적 승인 후에만 시작한다.**
