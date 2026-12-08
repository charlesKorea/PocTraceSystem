# VOC 분석: 설비 POC ↔ 가장 가까운 빈 노즐 (x2_m 캐시)

작성일: 2026-12-08. 구현 전 **추가 확인·결정** 목록이다. Cloud VM에서는 현장 `GraphCache_x2_m`·DDW DB를 직접 검증하지 못했다.

## 1. VOC 요약

| # | 요구 |
|---|------|
| 1 | 기반: X2-M DDW 스키마 → 운영 캐시 `GraphCache_x2_m` |
| 2 | 입력: 설비정보 `eqpid` 또는 건설코드 |
| 3 | 입력 설비의 **각 POC UT**와 일치하는 **가장 가까운 빈 노즐**까지 3D 직선거리 `(x,y,z)` |
| 4 | 빈 노즐: Connection Tag가 `spare`(대소문자 무시 포함 여부 확인)이거나 **비어 있음** |
| 5 | HTML 3D 도면(필요 시 JS/CSS를 저장소에 벤더) + 표 + Excel 다운로드. UT Group에 `exhaust` 또는 `foreline`이 있으면 연결 대상이 아님(별도 처리) |
| 6 | 기초 VOC 위 혁신 아이디어(본 문서 7절) |

기존 `PocTrace.NozzleTrace`(노즐 → 설비 **역추적**)과 방향이 반대다. 새 기능은 **설비 → 빈 노즐 공간 매칭**이다.

## 2. 캐시로 이미 갖춘 것 (코드 기준)

| 데이터 | 위치 | 버전·비고 |
|--------|------|-----------|
| 설비 Tag 조회 | `FindNodesByTag` / `FindStartPocs` | O(1) 인덱스 |
| BimId / InstanceNumericId | `TryGetNodeByBimId` 등 | NozzleTrace 입력과 동일 |
| 건설코드 필드 | `NodeInfo.ConstructionCode` | 속성 `Construction-code` → 캐시. **조회 인덱스 없음** |
| 설비·노드 좌표 | `NodeInfo.PosX/Y/Z` | v14+, DDW `tb_modelinstances`, 소수 1자리 |
| POC 좌표 | `PocData.PosX/Y/Z` | v15+, DDW `tb_pocinstances` |
| UT / UT Group | `PocData.UtilityName`, `UtilityGroupName` | 인스턴스 우선, 없으면 템플릿 |
| Connection Tag | `PocData.ReferenceTag` | 속성 `ConnectionTag` |
| 연결 여부 | `PocData.Outlet` | 연결된 배관/상대 POC id. 비면 미연결 |
| 노즐 노드 | `NodeType.Nozzle` | `model_type` / 이름 `노즐`/`nozzle` / TAKE-OFF 규칙 |
| 전체 스캔 API | `EnumeratePocs` / `EnumerateNodes` | Rule03 등과 동일 |
| HTML 3D 스케치 패턴 | `TraceSketch` (canvas) | 삽입점 스케치. Three.js 아님 |
| Excel | EPPlus (`TraceExcelReportService` 등) | 오프라인 가능 |

전제: 읽는 캐시가 **v15 full save**된 `GraphCache_x2_m`이어야 POC 좌표가 의미 있다. v14 이하면 POC XYZ=0.

## 3. 요건별 갭 · 반드시 확인할 항목

### 3.1 스키마·캐시 (VOC-1)

| ID | 확인 질문 | 왜 필요한가 | 제안 검증 |
|----|-----------|-------------|-----------|
| C-01 | 현장 `GraphCache_x2_m` manifest가 **v15**인가? | POC XYZ 없으면 거리 불가 | Admin 로그 / `manifest.bin` section version |
| C-02 | 노즐 노드·노즐 owner POC가 캐시에 몇 건인가? | 전수 brute-force vs 공간 인덱스 | `EnumerateNodes` Type=Nozzle 수, 소유 POC 수 |
| C-03 | `(0,0,0)`·NaN POC 비율은? | 배치 전·미기입과 실제 원점 구분 | XYZ 모두 0인 POC 집계, 샘플 Tag |
| C-04 | 좌표 단위는 mm인가? 축 방향은 Plant와 동일한가? | 거리 표기·도면 스케일 | 알려진 두 객체 실측 vs `sqrt(dx²+dy²+dz²)` |
| C-05 | S5D 캐시까지 범위인가, **x2_m만**인가? | S5D 로더는 과거 XYZ 미충전 이슈 | 제품 범위 확정 |

### 3.2 입력 키 (VOC-2)

| ID | 확인 질문 | 현재 코드 | 결정 필요 |
|----|-----------|-----------|-----------|
| I-01 | `eqpid` = 설비 **Tag**? **BimId(Element ID_Number)**? 둘 다? | Tag·BimId·GUID·numeric는 있으나 건설코드 인덱스는 없음 | UI 라벨·매칭 우선순위 |
| I-02 | 건설코드로 설비가 **여러 건**이면? | 선형 스캔만 가능 | 전부 매칭 / 첫 건 / 오류 |
| I-03 | Tag 부분일치·콤마 다중 Tag(`dama01,dama02`) 허용? | Viewer는 partial, Admin 일배치는 exact | 이 VOC 기본값 |
| I-04 | Delete 건설코드·미배치 설비 입력 시? | 노드 분류에서 Delete는 Unknown 쪽 | 거부 vs 경고 후 진행 |

**구현 시 최소 추가:** `ConstructionCode` → `List<Guid>` 인덱스(로드 시). 캐시 포맷 버전 상향은 불필요(메모리 인덱스만).

### 3.3 거리·매칭 대상 (VOC-3)

VOC 문장: 「설비의 **배치된 좌표** 기반 · **각 POC의 UT**와 일치 · 가장 가까운 빈 노즐 좌표」.

| ID | 확인 질문 | 후보 해석 |
|----|-----------|-----------|
| D-01 | 거리의 **시작점**은? | (A) 각 설비 **POC** XYZ (권장: UT·포트별 의미) (B) 설비 **노드** XYZ 한 점 (C) 둘 다 표에 표기 |
| D-02 | 끝점은 **노즐 노드** XYZ인가, 노즐 **연결 POC** XYZ인가? | 노즐도 POC에 ConnectionTag·UT가 있으므로 **노즐 POC**가 자연스럽다 |
| D-03 | 「UT 일치」는 `UtilityName` exact? contains? `UtilityGroupName`? `UtMapping.csv` 매핑 후? | Exhaust/foreline은 Group 이름 기준이므로, 매칭도 Group vs Name을 통일해야 함 |
| D-04 | 후보 노즐 집합 범위는? | 전체 라인 / 같은 Division·Module / 같은 BIM Group / 반경 R m 이내 |
| D-05 | Top-1만? Top-K? 동률(같은 거리) 처리? | InstanceId·Tag 2차 정렬 규칙 |
| D-06 | 입력 설비 **자기 소유** 노즐/POC는 제외? | 동일 Instance·동일 Module 제외 여부 |
| D-07 | Size(구경)도 맞출까? | VOC에는 없으나 현장 연결 가능성에 영향 |

**성능:** SpatialCache는 **미구현**. 후보가 수천~수만이면 POC×후보 전수는 가능 범위일 수 있으나, 전 라인 수백만 POC면 UT별 버킷 + XY 타일(또는 기존 SpatialCache 설계의 축소판)이 필요하다. C-02 건수 확인이 선행이다.

### 3.4 빈 노즐 정의 (VOC-4) — 기존 로직과 **반대**

| ID | 확인 질문 | 충돌·주의 |
|----|-----------|-----------|
| E-01 | ConnectionTag `spare` / `SPARE` / `Spare-1` — **equals** vs **contains**? | `Util.예외대상이름여부`는 UT 이름에 spare **contains**면 검수 예외. ConnectionTag 규칙과 혼동 금지 |
| E-02 | 공백·`NULL`·`-`·`N/A`·`未使用`도 「비어 있음」인가? | `IsEmptyValue` 기존 유틸과 맞출지 |
| E-03 | ConnectionTag가 spare/empty여도 **`Outlet`이 채워져 배관이 연결**돼 있으면? | (A) Tag만 본다(VOC 문면) (B) Outlet 비어 있어야 함(실질 미연결) (C) Tag 조건 + Outlet 조건 AND |
| E-04 | 후보 owner는 `NodeType.Nozzle`만? Information∋nozzle POC? Takeoff 제외? | 기존 `NozzleStartResolver`는 Information∋nozzle **그리고** ConnectionTag **비어 있지 않음** → **이 VOC와 정반대**. 공유 헬퍼를 그대로 쓰지 말 것 |
| E-05 | DDW에서 노즐 ConnectionTag owner는 **노즐 연결 POC id**다. 캐시 `ReferenceTag` 충전율이 충분한가? | 샘플: 노즐 POC 중 Tag 공백 / spare / 설비 Tag 비율 |
| E-06 | 「빈 노즐」을 **설비 POC가 아직 배관 없는 emp**와 같은 말로 쓰지 않는가? | Trace status `emp`와 UI 용어 정리 |

### 3.5 exhaust / foreline 별도 처리 (VOC-5 일부)

| ID | 확인 질문 |
|----|-----------|
| X-01 | 제외 기준 열이 `UtilityGroupName`인가 `UtilityName`인가? (문서·Hookup은 Group에 exhaust/vac) |
| X-02 | `foreline` / `fore-line` / `fore line` / `FORE LINE` 표기 실데이터는? |
| X-03 | 해당 UT의 **입력 POC만 스킵**인가, 후보 노즐에서도 제외인가, 결과에 「비대상」행으로 **남기는가**? |
| X-04 | Water/MainLine 특수 규칙 대상 UT도 이 VOC에서 동일 취급인가? |

### 3.6 HTML 3D · Excel (VOC-5)

| ID | 확인 질문 | 권고 |
|----|-----------|------|
| H-01 | SVDI PC가 **오프라인**인가? | CDN 금지. Three.js/OrbitControls 등 **저장소 `Templates/assets` 벤더 + HtmlReportGenerator 복사 목록** |
| H-02 | 기존 `TraceSketch` canvas로 충분한가, Three.js가 필요한가? | 점·선·라벨·Top-K면 canvas 확장으로도 가능. 메시·충돌 시각화면 Three.js |
| H-03 | 도면에 넣을 객체 | 입력 설비(노드+POC), 매칭 노즐, 거리 선, (옵션) 반경 구, exhaust 제외 POC 회색 |
| H-04 | Excel 시트 열 | Eqp Tag, ConstructionCode, PocId, UT, UT Group, Nozzle Tag, Nozzle ConnTag, XYZ×2, Distance, Rank, ExcludeReason |
| H-05 | 실행 위치 | Web 포털 신규 메뉴 vs 단독 exe vs Viewer 탭. 공유 폴더·동일 Core.dll 규칙 유지 |
| H-06 | 라이선스 | Three.js MIT 등 벤더 시 LICENSE 파일 동봉 |

## 4. 권장 확정 기본안 (미확정 시 구현 가정)

현장 답이 오기 전 프로토타입만 할 때의 **가정**. 확정 전 제품 반영 금지.

1. 라인: `x2_m` only, 캐시 v15+.
2. 입력: Tag exact → 실패 시 BimId → 실패 시 ConstructionCode(다중이면 전부 행 분리).
3. 시작점: 설비 각 POC XYZ. 끝점: 후보 노즐의 **해당 UT POC** XYZ.
4. UT 일치: `UtilityName` trim + OrdinalIgnoreCase exact. 매핑 CSV는 1차 제외.
5. 빈 노즐: owner `NodeType.Nozzle`이고 (`ReferenceTag` empty **또는** equals `spare`) **그리고** `Outlet` null/empty.
6. exhaust/foreline: `UtilityGroupName` contains → 결과 행 `Excluded`, 거리 계산 안 함.
7. Top-1 + 거리순 Top-5 부표. 자기 설비 소유 제외.
8. HTML: `TraceSketch` 계열 canvas 우선(오프라인). 고도화 시 Three.js 벤더.
9. 인덱스: 로드 시 ConstructionCode 인덱스 + UT별 빈 노즐 리스트(메모리). SpatialCache는 건수 보고 결정.

## 5. 현장 SVDI에서 바로 돌릴 확인 SQL·집계 (스케치)

고객 SSMS 규칙: `TRY_CONVERT`/`TRY_CAST` 금지. 아래는 **의도**만 적는다. 실제 문은 ID 형 확인 후 작성.

1. `GraphCache_x2_m` 로드 후(또는 Admin 진단): Nozzle 노드 수, 노즐 소유 POC 수, ConnTag empty/spare/기타, Outlet 유무 교차표.
2. POC XYZ 모두 0 비율, 설비 Tag 샘플 1건의 POC UT·Group·ConnTag·XYZ.
3. `TB_ATTRIBUTES`에서 `ConnectionTag` 값 상위 빈도(spare 표기).
4. `TB_UTILITY_GROUPS.UTILITY_GROUP_NM`에 exhaust/foreline 포함 행 샘플.
5. 건설코드 중복 owner 수.

## 6. 구현 영향 범위 (확정 후)

| 영역 | 내용 | 위험 |
|------|------|------|
| Core 신규 서비스 | NearestSpareNozzleMatcher + 결과 DTO | 기존 Trace/NozzleTrace와 분리 |
| Cache | ConstructionCode·spare 후보 인덱스(메모리) | 포맷 v 상향 불필요 가능 |
| 보고 | HTML/Excel/Web API | UiAssets 복사 목록 |
| 문서 | 인계서·사용자 매뉴얼 | |
| 금지 | `NozzleStartResolver` 조건 재사용, Pipe-owner POC 제거와 묶기 | 동등성 깨짐 |

Cloud에서 Release·실캐시 검증은 불가 → PR/요약에 **미검증** 명시.

## 7. 혁신 아이디어 (기초 VOC 위)

우선순위는 현장 가치 × 캐시 실현 가능성.

1. **연결 가능성 스코어**  
   거리만이 아니라 Size 차이, UT Group 매핑, 같은 Module/BIM Group, Outlet 미연결, 층(PZ) 차이를 가중해 0~100점. 「가장 가깝지만 구경 불일치」를 경고.

2. **Spare 용량 히트맵**  
   XY 타일(또는 추후 SpatialCache)에 빈 노즐 밀도·UT별 잔여 포트 수. 신규 설비 배치 전 「이 구역에 GN2 spare가 부족한가」를 Web에서 봄.

3. **What-if 배치**  
   입력 설비를 드래그(또는 XYZ 오프셋)하면 재계산. 실제 DB 쓰기 없이 「이 자리면 평균 거리·미매칭 POC」를 보여 레이아웃 검토.

4. **양방향 검증 묶음**  
   이 VOC(설비→빈 노즐) + 기존 NozzleTrace(노즐→설비) + ConnectionTag≠설비Tag 검수 규칙을 한 리포트에. 「비어 있다고 표시됐는데 역추적하면 다른 설비에 붙는」모순 탐지.

5. **자동 추천 배관 경로 길이 하한**  
   매칭 쌍의 직선거리 × 여유계수와, 인근 동일 UT 배관 평균 길이를 비교해 「비현실적으로 짧은/긴 추천」필터.

6. **변경 감지 알림**  
   Admin 캐시 세대마다 spare 후보 집합 해시. 어제 대비 사라진 spare·새 spare를 Web 이력에 남겨 설계 변경 리뷰.

7. **모바일 표 우선 모드**  
   3D는 선택, 기본은 거리순 표+Excel(중국 VPN·모바일 Cursor 환경 고려).

8. **UT별 SLA**  
   예: 공정가스는 15 m 이내 spare 필수. 초과 POC만 붉은 행·대시보드 KPI.

아이디어 1·4·7은 현재 캐시 필드만으로 PoC 가능. 2·3·5는 SpatialCache 또는 상호작용 UI가 선행되면 효과가 크다.

## 8. 결정 체크리스트 (담당자·현장)

- [ ] I-01 eqpid 정의
- [ ] I-02 건설코드 다중 매칭
- [ ] D-01/D-02 거리 시작·끝 좌표
- [ ] D-03 UT 일치 규칙
- [ ] D-04 검색 범위·반경
- [ ] E-01~E-04 빈 노즐 판정 최종식
- [ ] X-01~X-03 exhaust/foreline 처리 UX
- [ ] H-01/H-05 오프라인·실행면
- [ ] C-01~C-03 캐시 v15·건수·(0,0,0)

위가 닫히면 구현 브랜치에서 Core 서비스 → HTML/Excel → Web/UI 순이 안전하다.
