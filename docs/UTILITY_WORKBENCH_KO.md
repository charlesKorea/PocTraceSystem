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

인접층 허용(동일층 필수 아님) · **1F↔3F만 맵핑 불가** · 타설비 Construction-code(BDI)가 붙은 노즐 제외 · UT 호환·SizeCapacity·반경. Top-N, 시나리오 내 용량 예약(DB 미기록). 거리는 3D 직선.

## UI (VOC 반영 · Matching 2026-12)

- What-if Before/After · Floor map(2D) · **상세 엔지니어링 표 제거**(Workbench로 통합)
- KPI: 설비 수 / 수요 SLPM / **지정노즐수량** / 부족 UT / 상태 · 클릭 상세 + Excel(`nozzle_matching_{코드}_{lic}_yymmdd.xlsx`)
- 지정노즐·부족 UT 상세: 설비 POC UT, Mapping UT(호환·alias), 층, 설비POC수량, 상태, 지정노즐수량, 수요SLPM, 노즐SLPM, 만족율, spare 노즐 수(해당 층·BDI=SPARE). 부족 UT는 상태 부족 행만.
- 층별 맵핑: 게이지 문구는 설비 수요 유량 / 노즐 공급 유량. 더나은 노즐 왼쪽에 층별 유량 만족도(소수 1자리).
- 층별 균형 카드 오른쪽 절반에 만족율 원형 그래프. 할당 Web 표는 층·오브젝트·UT·POC·맵핑·노즐번호·유량·BDI원문·거리·상태·대안찾기. InstanceId와 대안찾기는 Excel에서만/제외.
- 후보 비교: 설비 UT 열을 삼우 지정 노즐 왼쪽에 고정. 맨 오른쪽은 후보를 더했을 때 수요 충족 여부.
- Web.exe 옆 `test.lock`이면 라이선스 생략·Admin(시연). 조회 반경 칸 없음.
- Matching 대상 **POC 0** 설비는 수량·목록·수요·할당·층 집계에서 제외
- 설비 목록: **설비 InstanceId** · Subdivision1/2 · 수요SLPM · 수요 상세에서 size→slpm source 열 삭제
- 배치노즐 클릭: 층×UT BDI 충족/부족 + 설비POC수량·코드지정노즐수
- `#wbDiagram`: 설비 사각형(Subdivision1 첫글자 M/S…) · 수요/BDI공급 가로 막대(솔리드) · 더나은 노즐 클릭→추천후보
- 층별 균형: 설비수·POC수량·UT수량·수요량·만족율% · 설비 0이면 `-` · 전체 층 합계
- 할당 표: 설비층=설비 좌표(POC Z 아님) · Object Name 옆 설비POC InstanceId · UT×Size 요약/열 제거 · 맵핑 O 우선 정렬 · 대안찾기 disable · Excel
- 부족: 노랑 계열 · 후보 없으면 대안찾기 disable · COMPARE에 기존 BDI 점수·거리 우위 배너
- 종합 리포트: `POST /api/spare/workbench/excel|html` (시트/섹션 구분)

상태 변수: `wbReport`, `wbCompareSet`, `wbCompareBaseline`, `wbSelectedRecKey`.

## 미구현 (후속)

3D Connection Explorer, donut·스택 차트 고도화, upstream 배관 용량, DB write APPLY.
