# VOC 분석: 설비 POC ↔ 가장 가까운 빈 노즐 (x2_m 캐시)

> **통합·최신 기준:** Spare는 `docs/SPARE_NOZZLE_KO.md`, DDW는 `docs/DDW_OVERVIEW_KO.md`, 인계는 `docs/DEVELOPER_HANDOFF_KO.md`. 이 파일은 초안·참고용이며 현재 코드와 다를 수 있다.


작성일: 2026-12-08.  
개정: 2026-12-08 — 담당자 확인 답변을 **§9 확정 규칙**에 반영.  
개정: 2026-12-08 — **§7 혁신 아이디어 전부 제품 범위**로 확정. What-if·Spare 용량 히트맵은 **Web 사이드바 메뉴**로 제공.  
개정: 2026-12-08 — 입력 설비는 Sub1에 **main/sub** 포함만(S-01). UX는 **기존 Web 통합** 권고(§10). 구현·테스트는 `VOC_Spare_Nozzle_Impl_Guide_KO.md`. Cloud에서는 현장 캐시·API 미검증.

## 1. VOC 요약

| # | 요구 |
|---|------|
| 1 | 기반: X2-M DDW 스키마 → 운영 캐시 `GraphCache_x2_m` |
| 2 | 입력: 설비정보 `eqpid`(**= 설비 Tag**) 또는 건설코드. 대상 설비는 Sub1에 **main 또는 sub** 포함만 |
| 3 | 입력 설비의 **각 POC UT**와 일치하는 **가장 가까운 빈 노즐**까지 3D 직선거리 `(x,y,z)` |
| 4 | 빈 노즐: Connection Tag가 `spare`(**contains**)이거나 **비어 있음**(공백·null), **그리고** Outlet 미연결 |
| 5 | HTML 3D(canvas 확장, 오프라인) + 표 + Excel. **1순위 UX=기존 PocTrace.Web 통합**(§10). UT Group exhaust/foreline이면 POC 스킵·후보 제외 |
| 6 | 혁신 아이디어 **전부 구현 범위**(§7). **Spare 용량 히트맵**·**What-if 배치**는 Web 사이드바 메뉴 |

기존 `PocTrace.NozzleTrace`(노즐 → 설비 **역추적**)과 방향이 반대다. 새 기능은 **설비 → 빈 노즐 공간 매칭**이다. 설비와 노즐은 **완전 별개 객체**다.

## 2. 캐시로 이미 갖춘 것 (코드 기준)

| 데이터 | 위치 | 버전·비고 |
|--------|------|-----------|
| 설비 Tag 조회 | `FindNodesByTag` / `FindStartPocs` | O(1) 인덱스. **부분일치(콤마 토큰) 사용** |
| BimId / InstanceNumericId | `TryGetNodeByBimId` 등 | 이 VOC 입력 키는 아님(eqpid=Tag) |
| 건설코드 필드 | `NodeInfo.ConstructionCode` | 속성 `Construction-code` → 캐시. **조회 인덱스 없음 → 구현 시 추가** |
| 설비·노드 좌표 | `NodeInfo.PosX/Y/Z` | v14+. 거리 시작점은 **POC** XYZ |
| POC 좌표 | `PocData.PosX/Y/Z` | v15+, 소수 1자리 |
| UT / UT Group | `PocData.UtilityName`, `UtilityGroupName` | Name=매칭, Group=exhaust/foreline 제외 |
| Size | `PocData.Size` | 용량·수용 판정에 사용(§9.3) |
| Connection Tag | `PocData.ReferenceTag` | spare **contains** 또는 공백/null |
| 연결 여부 | `PocData.Outlet` | 빈 노즐은 Outlet도 비어 있어야 함 |
| 노즐 노드 | `NodeType.Nozzle` | 후보 owner는 Nozzle만 |
| UT 매핑 | `UtilityMaps` / `UtMapping.csv` | Name exact + 매핑 허용 |
| 전체 스캔 API | `EnumeratePocs` / `EnumerateNodes` | |
| HTML 3D 스케치 | `TraceSketch` (canvas) | **확장**으로 사용. CDN/Three.js 불필요 |
| Excel | EPPlus | 오프라인 |

전제: 읽는 캐시가 **v15 full save**된 `GraphCache_x2_m`이어야 POC 좌표가 의미 있다. v14 이하면 POC XYZ=0.

## 3. 요건별 확인 상태

### 3.1 스키마·캐시 (VOC-1) — **현장 계측 남음**

| ID | 확인 질문 | 상태 |
|----|-----------|------|
| C-01 | `GraphCache_x2_m` manifest **v15**? | 미검증(현장) |
| C-02 | 노즐 노드·노즐 owner POC 건수 | 미검증(현장) |
| C-03 | `(0,0,0)`·NaN POC 비율 | 미검증(현장) |
| C-04 | 좌표 단위·축 (50 m 반경과 동일 단위인지) | 미검증. 구현 가정: 캐시 좌표 mm이면 반경 **50000** |
| C-05 | 범위 `x2_m` only | 문서·VOC 기준 **x2_m** (S5D 제외로 유지) |

### 3.2 입력 키 (VOC-2) — **확정**

| ID | 질문 | 확정 답 |
|----|------|---------|
| I-01 / 3.2.1 | eqpid | **설비 Tag** |
| I-02 / 3.2.2 | 건설코드·eqpid 다중 건 | **전부 매칭** (건설코드도 Tag도 동일) |
| I-03 / 3.2.3 | 부분일치 | **같은 설비로 간주** (Viewer식 콤마 토큰·부분일치) |
| I-04 / 3.2.4 | 건설코드 Delete | **제외** |

구현: `ConstructionCode` → `List<Guid>` 메모리 인덱스. Delete는 `ConstructionCode`에 `Delete` 포함(기존 분류와 동일, 대소문자 무시)이면 입력·결과에서 뺀다.  
**S-01:** `Sub1Name`에 `main` 또는 `sub` **contains**(OrdinalIgnoreCase)가 아니면 노즐 매칭 대상 설비가 아니다(Skipped).

### 3.3 거리·매칭 (VOC-3) — **확정**

| ID | 질문 | 확정 답 |
|----|------|---------|
| D-01 / 3.3.1 | 시작점 | **각 설비 POC XYZ** |
| D-02 / 3.3.2 | 끝점 | **노즐 POC XYZ** |
| D-03 / 3.3.3 | UT 일치 | **`UtilityName` trim + 대소문자 무시 exact**, **`UtMapping` 허용** |
| D-04 / 3.3.4 | 범위 | **같은 라인**, 반경 **50 m** 이내. 그중 최근접 1건을 고르면 그 POC에 대한 탐색 **종료** |
| D-05 / 3.3.5 | 순위 | **Top-1만** |
| D-06 / 3.3.6 | 「자기 소유 노즐」 | **해당 없음**. 설비와 노즐은 별개 객체라 설비에 노즐이 달리지 않음 |
| D-07 / 3.3.7 | Size | **수용 용량** 규칙. 보통 큰 Size ≈ 다음 작은 Size의 **약 4배**. 예: 노즐 100 → 설비 POC 25를 **4개**까지 받을 수 있음. 즉 잔여 슬롯 ≈ `NozzleSize / EquipPocSize`(정수 나눗셈·반올림은 구현 전 샘플로 고정) |

**동률:** 거리 동일 시 `NozzlePoc.InstanceId` 오름차순(구현 기본).  
**50 m:** C-04 확인 전 코드 상수는 mm 가정 시 `50000.0`.  
**Size·용량:** 여러 설비 POC가 같은 노즐 Top-1을 고르면 용량을 소비한다. 용량 초과 시 다음 후보(반경 내 2번째 최근접)로 넘길지 = **구현 시 기본은 용량 초과면 해당 POC는 Unmatched(또는 Next)** 로 두고, 현장 한 샘플로 조정.

### 3.4 빈 노즐 (VOC-4) — **확정** (E-05만 현장 시도)

| ID | 질문 | 확정 답 |
|----|------|---------|
| E-01 / 3.4.1 | spare | **contains** (대소문자 무시) |
| E-02 / 3.4.2 | 비어 있음 | **공백·null**까지. (`-`/`N/A` 등은 이번 확정에 없음 → 1차는 공백·null만) |
| E-03 / 3.4.3 | Outlet | **(C) Tag 조건 AND Outlet 미연결** |
| E-04 / 3.4.4 | owner | **`NodeType.Nozzle`만** |
| E-05 / 3.4.5 | ConnTag 충전율 | **현장에서 시도** (구현 전·후 집계) |
| E-06 / 3.4.6 | 용어 | 노즐·설비 **완전 별개**. Trace `emp`와 혼동하지 않음 |

최종식(의사코드):

```
IsSpareOrEmptyConn(tag) =
  tag is null/whitespace
  OR tag.IndexOf("spare", OrdinalIgnoreCase) >= 0

IsEmptyNozzlePoc(poc, cache) =
  owner = cache.GetNode(poc.OwnerId) is NodeType.Nozzle
  AND IsSpareOrEmptyConn(poc.ReferenceTag)
  AND (poc.Outlet is null OR poc.Outlet == Guid.Empty)
  AND NOT IsExcludedUtGroup(poc.UtilityGroupName)
```

`NozzleStartResolver`와 **반대**이므로 공유 금지.

### 3.5 exhaust / foreline (VOC-5) — **확정**

| ID | 질문 | 확정 답 |
|----|------|---------|
| X-01 / 3.5.1 | 제외 열 | **`UtilityGroupName`** |
| X-02 / 3.5.2 | foreline 표기 | **`foreline` / `fore-line` / `fore line` / `FORE LINE` 모두** (contains·공백·하이픈 정규화 후 비교 권장) |
| X-03 / 3.5.3 | 처리 | 해당 UT **입력 POC 스킵** + **후보 노즐에서도 제외** |
| X-04 / 3.5.4 | Water/MainLine 특수 | **미적용** |

`exhaust`도 Group 이름 contains(대소문자 무시).

### 3.6 HTML · Excel · 배포 (VOC-5) — **확정**

| ID | 질문 | 확정 답 |
|----|------|---------|
| H-01 / 3.6.1 | 네트워크 | **오프라인** (CDN 금지) |
| H-02 / 3.6.2 | 3D | **`TraceSketch` canvas 확장** |
| H-03 / 3.6.3 | 그릴 것 | 입력 설비, 찾은 노즐, 거리 선. **제외 POC는 회색** |
| H-04 / 3.6.4 | Excel 열 | 문서 초안 열 **문제없음** (그대로) |
| H-05 / 3.6.5 | 실행 | **단독 exe + HTML viewer**. SVDI 공유 폴더 어딘가, **동일 `PocTrace.Core.dll`** |
| H-06 / 3.6.6 | 벤더 라이선스 문구 | **무시**(요청). canvas만 쓰면 외부 라이브러리 불필요 |

## 4. 구현 스펙 (확정 규칙 요약) — 구 §4 가정 대체

1. 라인 `x2_m`, 캐시 v15+.  
2. 입력: Tag(부분일치·다중 전부) 또는 건설코드(다중 전부). Delete 건설코드 설비 제외.  
3. 설비마다 각 POC: Group이 exhaust/foreline이면 스킵(회색 표시).  
4. 후보: Nozzle owner POC + spare/empty ConnTag + Outlet 비어 있음 + Group 비제외 + UT Name exact(또는 UtMapping 동등) + 3D거리 ≤ 50 m.  
5. Top-1 최근접. Size 용량 `NozzleSize/EquipPocSize` 소비.  
6. 단독 exe → Excel + HTML(canvas). Core.dll 공유.

## 5. 현장 SVDI에서 돌릴 확인 (남음)

1. C-01~C-04, E-05: 캐시 v15, 노즐·spare·Outlet 교차표, (0,0,0), ConnTag 충전, 좌표 단위.  
2. Size 샘플: 노즐 100 / 설비 POC 25 쌍이 실데이터에 있는지, 용량 정수 나눗셈이 맞는지.  
3. UtMapping `x2_m`(없으면 `x2`)로 Name이 달라 매핑되는 쌍 샘플.  
4. 건설코드·Tag 다중 매칭 건수.

고객 SSMS: `TRY_CONVERT`/`TRY_CAST` 금지.

## 6. 구현 영향 범위

| 영역 | 내용 | 위험 |
|------|------|------|
| Web (1순위) | 기존 `PocTrace.Web`에 매칭·히트맵·What-if·Excel/HTML 다운로드 | `web-portal-ui.mdc` |
| CLI/exe (2순위) | 배치·무인 Excel만 필요할 때 동일 Core 호출 | 필수 아님 |
| Core 서비스 | NearestSpareNozzleMatcher, Size 용량, UtMapping, 50 m, 스코어·SLA·경로하한 | Trace/NozzleTrace와 분리 |
| Cache | ConstructionCode 인덱스, UT·XY 타일(히트맵·50 m) | SpatialCache 전면 없이도 타일 집계 가능 |
| 보고 | canvas HTML + Excel + Web 패널 | `HtmlReportGenerator` / wwwroot |
| 금지 | `NozzleStartResolver` 재사용 | ConnTag 조건 반대 |

## 7. 혁신 아이디어 — **전부 확정 제품 범위**

담당자 지시(2026-12-08): 아래 8항을 **모두 반영**한다. What-if·Spare 용량 히트맵은 **Web.exe 좌측 사이드바 메뉴**로 사용자에게 제공한다 (`.cursor/rules/web-portal-ui.mdc`).

| # | 기능 | 제공면 | 요약 |
|---|------|--------|------|
| 1 | 연결 가능성 스코어 | Core 매칭 결과·Excel/HTML·Web(히트맵/What-if 공통) | 거리 + Size 잔여 용량 + 층(PZ) 등으로 0~100. 「가깝지만 구경·용량 불일치」경고 |
| 2 | **Spare 용량 히트맵** | **Web 사이드바** `data-nav="spare-heatmap"` | XY 타일(또는 축소 Spatial)에 빈 노즐 밀도·UT별 **잔여 슬롯**(Size 용량). 신규 배치 전 구역 부족 여부 |
| 3 | **What-if 배치** | **Web 사이드바** `data-nav="what-if"` | 설비 드래그/XYZ 오프셋 후 재매칭. DB 쓰기 없음. 평균 거리·미매칭 POC |
| 4 | 양방향 모순 탐지 | 단독 exe·Excel/HTML (+ Web 결과 연계) | 설비→빈 노즐 + NozzleTrace + ConnTag≠Tag 검수를 한 리포트 |
| 5 | 경로 길이 하한 | Core 매칭 필터 | 직선거리×여유 vs 인근 동일 UT 배관 평균 — 비현실 추천 걸러냄 |
| 6 | spare 변경 감지 | Web(검수 기록·히트맵 배너) | Admin 캐시 세대마다 spare 집합 해시, 증감 표시 |
| 7 | 모바일 표 우선 | Web·HTML | 기본은 거리순 표+Excel, 3D canvas는 선택 |
| 8 | UT별 거리 SLA | 매칭 결과 + 히트맵 오버레이 | 기본 SLA=50 m(§3.3.4). 초과 POC 붉은 행·KPI |

사이드바 구성(검수 아래 **Spare 노즐** 그룹):

| 메뉴 | `data-nav` | 비고 |
|------|------------|------|
| Spare 용량 히트맵 | `spare-heatmap` | Spare Nozzle Hitmap 그림 + UT 필터·열 도움말 |
| 노즐 매칭 시뮬레이터 | `what-if` | 표시명 변경. main Sub1 좌표 기본·Δ오프셋·한글 표·HTML 3D |

메뉴 셸은 wwwroot에 두고, 매칭·타일 API는 Core 서비스 연동 후 채운다. Size 용량(3.3.7)이 히트맵 잔여 슬롯·스코어의 공통 분모다.

## 8. 체크리스트

### 닫힘 (담당자 2026-12-08)

- [x] I-01 eqpid = Tag  
- [x] I-02/I-03 전부 매칭 + 부분일치  
- [x] I-04 Delete 제외  
- [x] D-01/D-02 POC→노즐 POC XYZ  
- [x] D-03 UT Name exact + UtMapping  
- [x] D-04/D-05 50 m · Top-1  
- [x] D-06 설비≠노즐(자기소유 N/A)  
- [x] D-07 Size 약 4배·용량  
- [x] E-01~E-04·E-06 빈 노즐 식  
- [x] X-01~X-04 exhaust/foreline  
- [x] H-01~H-06 오프라인·canvas·단독 exe  
- [x] §7 혁신 8항 전부 제품 범위  
- [x] What-if·Spare 히트맵 = Web 사이드바 메뉴  
- [x] S-01 Sub1 main/sub 한정  
- [x] Web 통합 권고(§10)·구현 가이드  

### 열림 (현장·구현 직전)

- [ ] C-01~C-04 캐시 v15·건수·(0,0,0)·단위  
- [ ] E-05 ConnTag 충전율 시도  
- [ ] Size 용량 나눗셈·동률·용량 초과 시 Next 여부 샘플 확정  
- [ ] UtMapping 적용 방향(설비→노즐 / 양방향) 샘플  
- [ ] 히트맵 타일 크기(예 1 m / 5 m)·What-if 드래그 UX 상세  
- [ ] Core 매칭 API ↔ Web 패널 연동  

## 9. 확정 규칙 원문 대응표

| 질의 ID | 담당자 답 (요약) |
|---------|------------------|
| 3.2.1 | eqpid = 설비 tag |
| 3.2.2 | 건설코드·eqpid 모두 다중 가능 → **전부** 매칭 |
| 3.2.3 | 부분일치도 같은 설비 |
| 3.2.4 | 건설코드 delete 설비 **제외** |
| 3.3.1 | 각 설비 POC XYZ |
| 3.3.2 | 노즐 POC XYZ |
| 3.3.3 | UT name 정확 일치 + UtMapping 허용 |
| 3.3.4 | 같은 라인 반경 50 m, 최근접 찾으면 탐색 종료 |
| 3.3.5 | Top-1만 |
| 3.3.6 | 설비에 노즐 없음(별개 객체) → 「자기 소유」질문 해당 없음 |
| 3.3.7 | 큰 Size≈다음 작은 Size×4; 노즐 100 → POC 25 ×4 수용 |
| 3.4.1 | spare **contains** |
| 3.4.2 | 공백·null = 비어 있음 |
| 3.4.3 | ConnTag 조건 **and** Outlet 미연결 |
| 3.4.4 | Nozzle만 |
| 3.4.5 | ConnTag 충전율 **시도** |
| 3.4.6 | 노즐·설비 완전 별개 |
| 3.5.1 | 제외 열 = UtilityGroupName |
| 3.5.2 | foreline 표기 4종 모두 |
| 3.5.3 | 후보 노즐 제외 + POC 스킵 |
| 3.5.4 | 특수 규칙 미적용 |
| 3.6.1 | 오프라인 |
| 3.6.2 | canvas 확장 |
| 3.6.3 | 설비·노즐·거리, 제외 POC 회색 |
| 3.6.4 | Excel 열 OK |
| 3.6.5 | 단독 exe + HTML, SVDI·Core.dll 공통 |
| 3.6.6 | 라이선스 무시(요청) |
| §7 전부 | 혁신 8항 제품 반영. What-if·Spare 용량 히트맵 = **Web 사이드바** |
| S-01 | 입력 설비 Sub1에 **main 또는 sub** contains만 |
| §10 | **기존 Web 통합** 권고(단독 UI 분리 비권장) |

## 10. Web 통합 결정

상세 비교·Step·테스트·트러블슈팅: `docs/VOC_Spare_Nozzle_Impl_Guide_KO.md`.

**결정:** 기존 POC Trace Web(`PocTrace.Web`)에 통합. Cache·사이드바·라이선스·오프라인을 재사용하고 Core에 matcher만 둔다. 단독 Spare UI/exe는 기본 경로가 아니다.
