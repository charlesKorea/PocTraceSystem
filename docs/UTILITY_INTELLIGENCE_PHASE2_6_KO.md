# Utility Intelligence Phase 2–6 — 서비스 분리

| 항목 | 내용 |
|------|------|
| 범위 | Core SpareNozzle 분석 레이어 분리만. Matching 규칙·API JSON 계약 유지 |
| API | `POST /api/spare/workbench` → `UtilityWorkbenchAnalyzer.Analyze` (façade) |
| 빌드 | Cloud VM에 MSBuild 없음 → **Release 빌드 미검증** |

## 서비스 맵

| Phase | 클래스 | 책임 |
|-------|--------|------|
| 2 | `EquipmentDiscoveryService` | Tag/건설코드 그룹 (Preview 시드) |
| 2 | `FloorClassificationService` | Z-band 층 (`FloorBandConfig`) |
| 3 | `UtilityDemandAnalysisService` | Size→SLPM 수요 · equipment map |
| 4 | `UtilitySupplyAnalysisService` | local spare/connected · map |
| 5 | `UtilityBalanceAnalysisService` | UT행 · Deficit · 층 KPI · Overall |
| 6 | `UtilityNozzleRecommendationService` | Top3 · 시나리오 예약 |
| — | `WorkbenchAnalysisSupport` | 공유 키/상태/버킷 타입 |
| — | `UtilityWorkbenchAnalyzer` | 오케스트레이션 façade |

## 비목표

- Matching/`NearestSpareNozzleMatcher` 로직 변경
- GraphCache 버전·DDW 스키마·DB write
- Phase 7–10 UI/릴리즈

## 테스트 전략 (단위 프로젝트 없음)

1. **계약 스모크 (SVDI)**: 동일 키로 workbench 호출 → KPI·floors·deficits·recommendations 필드 존재.
2. **회귀 비교**: 분리 전 커밋과 JSON 수치 비교(가능 시).
3. **정적**: 신규 `.cs`가 `PocTrace.Core.csproj` `<Compile Include>`에 있는지 확인.
4. 향후: Core 테스트 프로젝트 추가 시 `ClassifyStatus` · FloorUtKey · 빈 키/미발견 경로부터.

## 신뢰도 라벨 (유지)

- Floor = ESTIMATED · Demand/Spare = Size→SLPM · SystemSupply = UNAVAILABLE
- Warnings: `FLOOR_CLASSIFICATION_ESTIMATED_Z_BAND`, `SUPPLY_SCOPE_LOCAL_NOZZLE_NOT_SYSTEM`
