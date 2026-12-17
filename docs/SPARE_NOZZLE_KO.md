# Spare Nozzle Hitmap / Nozzle Matching

기준: 2026-12-15 확정 (훅업설계 사전 배관검토 UX).

## 범위

| 기능 | Line | 비고 |
|------|------|------|
| **Hitmap** | **`x2_m`만** | Space·SPARE BDI 밀도. S5D 미사용. |
| **Nozzle Matching** | **x1 / x2 / x2_2 / x2_m** | GraphCache 유지. S5D는 `W5D_NOZZLEDATA`를 한 번 읽어 POC에 BDI를 붙인 뒤 Cache 재생성. |
| GraphCache | Matching **v16+** BDI, Hitmap **spaces** | 기존 full GraphCache. 온디맨드 라이트 캐시 없음. |

- `NozzleStartResolver` 재사용 금지.
- Web ATM: Cache 단계 → 검색/실행 단계 (이전/다음). Matching 실행 중 원형 Progress, 완료 시 숨김.

## Hitmap

- SPARE 판정: POC `BIM_DESIGN_INFO`의 건설코드 부분이 `SPARE` (형식 `SPARE_012`).
- outlet 미연결, exhaust/foreline UT Group 제외, 좌표 0,0,0 제외.
- 필터: **UT Group 단일 선택 → 그 Group 안 UT 단일 선택**. Filter 목록에서 **empty 제외**.
- 구역: `TB_SPACE` → GraphCache `spaces.bin` (mm). **S5D Hitmap 없음.**

## Nozzle Matching

### 설비 대상

- Subdivision1이 **`3-template`이 아니면** 대상.
- Name에 **`template` 포함** 제외 유지.
- ConstructionCode **`delete`** 제외 유지.
- Sub1 main/sub 필수 **삭제**.
- UT Group 제외(POC): **exhaust / foreline / electric / 5d-vac** 동일 유지.
- 기타: POC XYZ `0,0,0`, POC Name **미사용**, 설비 POC 없음.

### BDI · 더 나은 조건

- 1차 매칭: BDI(설비 건설코드 = 노즐 BDI 건설코드) 우선, 없으면 반경 내 최근접.
- BDI로 잡힌 뒤에도 **동일 UT·미사용 spare**가 더 가까우면 표 **더나은조건** 열에 노즐정보·직선거리 표시(본매칭은 유지).

### 유량 (JExporter 호환)

- 매칭 행: 설비POC Size→SLPM vs 노즐 Size→SLPM.
- `설비SLPM > 노즐SLPM × margin` → **유량NG** (기본 margin **1.2**).
- 표·여유율: `SharedCachePath\SlpmTables.json`. Admin **SLPM 설정**에서 수정.

### 기타

- UT 일치: 동일 이름 + UtMapping.csv + v18 `TB_UTILITY_COMPATIBLE`.
- BDI 일치 시 거리 제한 없음. 반경(비-BDI): 기본 50000 mm.
- KPI: 매칭/제외/미매칭/SLA/유량NG.

### Workbench 층 맵핑

- 설비·노즐 **동일층 필수 아님**. 인접층(1F↔2F, 2F↔3F) 허용.
- **1F↔3F만 맵핑 불가** (`FloorBandConfig.AreFloorsMappable`).
- 층별 맵핑 만족도: 설비 사각형(Sub1 첫글자) · 수요/노즐공급 막대 · Simulation은 BDI 노즐보다 가까운 후보만 집계.
- 설비 층·수량 집계는 **설비 InstanceId + 설비 좌표**. POC 좌표로 층을 나누지 않음.
- Matching 대상 **설비 POC 수 0**인 인스턴스는 설비 수·층 집계·설비목록·수요·할당 등 **모든 Workbench 표에서 제외**.
- 설비 목록에 **설비 InstanceId** 열. 다운로드 파일 확장자는 **`.xlsx`**.
- 지정노즐/부족 UT 표의 spare 노즐 수는 해당 층·호환 UT 중 BDI가 `SPARE`인 노즐. Mapping UT는 `TB_UTILITY_COMPATIBLE`과 UT alias.
- 할당 Web 표는 InstanceId를 빼고, Excel에 설비·설비POC·노즐·노즐POC Id를 넣는다. 대안찾기 열은 Excel에서 뺀다.
- `PocTrace.Web.exe` 옆·상위·작업 폴더 `test.lock`이면 라이선스 없이 Admin. 구형 `JLic.Core.dll`이 옆에 있으면 지운다.
- 할당 Find는 후보 없을 때 disable. UNMATCHED는 노즐 증설 필요. 부족 패널은 할당 표와 겹쳐 제거.
- 할당 Excel: Object Name 옆 설비POC InstanceId, 동일 오브젝트 내 맵핑 O 우선. UT×Size 집계열 없음.

## S5D Admin SQL

- `SqlQueries.GetSelectNozzleBdi`: `WEBDB.WEBDEV5D.W5D_NOZZLEDATA`를 한 번 읽는다. `S5dGraphQueryProvider`가 `COMPONENT_BIMID` 또는 `IDX` 괄호 안 36자 GUID를 POC `InstanceId`에 붙여 `PocData.BimDesignInfo`에 넣는다. POC SELECT 안의 상관 서브쿼리는 쓰지 않는다.
- S5D 그래프·설비·BIM Group·Template 조회는 `CommandTimeout=0`이다. 실패 로그의 단계 이름은 nodes, pocs, nozzle BDI, pipes, takeoffs, hookup, equipment다.
- Cache Only 재실행 후 Matching에서 BDI 사용. 조인 키(COMPONENT_BIMID/IDX)는 현장 스키마에 따라 조정 가능.

## 운영

1. Admin Cache Only(x1/x2…) 또는 DDW Cache(x2_m).
2. (선택) Admin SLPM 설정 저장.
3. Web ATM: Line Cache → 다음 → 키 입력 → 매칭.
