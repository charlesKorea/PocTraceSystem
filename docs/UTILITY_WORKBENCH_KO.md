# Utility Intelligence Workbench

기준: 2026-12-15. Matching 엔진을 교체하지 않고 **분석 레이어**로 추가.

## 위치

- Web: `#panel-what-if` ATM Step2 · `#wbShell` / `POST /api/spare/workbench`
- Core: `UtilityWorkbenchAnalyzer` + `FloorBandConfig` + 기존 `NearestSpareNozzleMatcher` / `SlpmFlowConfig`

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

## 미구현 (후속)

Floor map / 3D Connection Explorer, donut·스택 차트 고도화, upstream 배관 용량.
