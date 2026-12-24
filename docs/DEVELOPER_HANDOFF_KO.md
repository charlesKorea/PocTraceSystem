# PocTrace 개발 인계서

| 항목 | 내용 |
|------|------|
| 기준 커밋 | `78bea18` (이후 작업은 `git log`로 확인) |
| 스택 | .NET Framework 4.8 · C# 7.3 |
| 검증 상태 | Windows MSBuild 환경 draft 검증됨(Save 후 신규 Agent). 현장 드라이브·실 DB·SVDI 실기동은 **미검증** |

에이전트·새 채팅은 코드를 고치기 전에 이 문서와 `docs/README.md` 색인, `.cursor/rules/*.mdc`를 본다.

## 프로젝트 목적

PocTrace는 S5D 및 DDW 설계 DB에서 설비 Tag를 시작점으로 POC·배관 연결을 추적하고 검수 결과를 UI/Web/Excel/HTML로 제공한다. 철거검수, 노즐 역추적, 삭제 배관 길이, DDW 검증 도구도 같은 도메인 모델과 추적 엔진을 사용한다.

| 항목 | 현재 기준 |
|------|-----------|
| 저장소/솔루션 | `charlesKorea/PocTraceSystem` · `PocTraceSystem.sln` |
| 프로젝트 | Core, Admin, UI(Viewer), Web, Demolition, NozzleTrace, JLic.Core (`docs/REMOVED_PROJECTS_REVISION.txt`에 제외분 복구 SHA) |
| Admin | `D:\PocAdmin` |
| UI/Web/철거/노즐 | 동일 공유 폴더, **동일 빌드**의 `PocTrace.Core.dll` |
| GraphCache | `X:\jHOOK\PocTraceData` |
| Web 공용 이력 | `Y:\sds\999. data\PocTraceWebHistory` |
| Web | `127.0.0.1:5088` |

## 시스템 아키텍처 (요약)

```
S5D SQL ─ S5dGraphQueryProvider ─┐
DDW SQL ─ DdwGraphQueryProvider ─┼─ Admin ─ BinaryCacheRepository
                                  ▼
GraphCache_{db}/current.txt → generation/
  manifest.bin (PTCH, v19)
  nodes.bin | pocs.bin | pipes.bin | takeoffs.bin | dynprops.bin
  BimGroupCache / TemplateEqpCache sidecar
  GraphCache v16: spaces.bin (TB_SPACE)
  GraphCache v18: utcompat.bin (TB_UTILITY_COMPATIBLE)
  GraphCache v19: takeoffs.Size mm
                                  │ 읽기 전용
                                  ▼
GraphLoaderRepository → GraphCacheManager
  ├─ TraceEngine / TraceAlgorithm / S5dRules / DdwRules
  ├─ TraceExcelReportService / HTML templates
  ├─ Viewer / Web PortalService
  ├─ Demolition / Nozzle reverse
  └─ SpareNozzle (Hitmap / Matching)
```

- `SchemaKind`는 S5d/TbStar/WebDdw 중 하나이며 실패 시 **자동 전환하지 않는다**.
- DDW 캐시 키는 `x2_m`이며 S5D 캐시 폴더와 섞지 않는다.
- Admin만 공유 GraphCache를 쓰고 나머지 프로그램은 읽기만 한다.
- 현재 캐시 CurrentVersion은 **19**이다 (v18 + takeoff `Size` mm).
- DDW/Spare 요약: `docs/DDW_OVERVIEW_KO.md`, `docs/SPARE_NOZZLE_KO.md`.
- Pipe Trace Web: EQPID↔건설코드 조회 선택. 콤비는 부속 POC를 부모에 합쳐 Trace.
- `TB_UTILITY_COMPATIBLE` (`Utility_id_a`↔`b`) → 이름 쌍 캐시 → Matching·Pipe UT 상이 동의어.

## DB·데이터 구조

### S5D

| 도메인 | 테이블/뷰 | 키 관계 |
|--------|-----------|---------|
| Node | ObjectInstanceLog, ObjectLog, SubdivisionLog | InstanceID → NodeInfo.InstanceId |
| POC | ConnectionPointInstanceLog, ConnectionPointLog, UtilityLog | InstanceID, OwnerID, Outlet; PocID → PointID |
| Pipe | PipeLog | PipeID; Outlet1~3 → PipeEndpoint 3개 슬롯 |
| Takeoff | TakeoffLog | TakeoffID, PipeID, diameter(m)→Size mm (v19) |
| Dynamic Property | W5D_DYNAMICPROPERTIESINSTANCELOG_{db} | OWNERID → PointID; HookupNumber/PocNo/ConnectorUse |

### DDW / TbStar

| 도메인 | 테이블 | 키·조건 |
|--------|--------|---------|
| Model | TB_MODELINSTANCES, TB_MODELTEMPLATES, TB_DIVISION | INSTANCE_ID varbinary(16); live `version_sequence < 1000000000` |
| Model POC | TB_POCINSTANCES | OWNER_TYPE=768; pocs.bin |
| Pipe POC | TB_POCINSTANCES | OWNER_TYPE=256, poc_template_id=0; Pipe endpoint |
| Pipe | TB_PIPEINSTANCES | length2(mm), pipe_type, diameter1 |
| 사용자/버전 | TB_VERSIONS, TB_NEW_USERS | Pipe version_sequence로 작업자 연결 |
| 속성 | TB_ATTRIBUTES | owner_id; tag, Construction-code, ConnectionTag 등 |
| Utility | TB_UTILITIES, TB_UTILITY_GROUPS | POC utility_id 체인 |
| UT 호환 | TB_UTILITY_COMPATIBLE | Utility_id_a↔b → utcompat.bin (v18) |

### DDW SQL (필수)

고객 SSMS에서 `TRY_CONVERT`와 `TRY_CAST`를 **사용하지 않는다**. 확인된 binary ID만 GUID로 변환한다. `TB_DIVISION.DIVISION_ID`는 `uniqueidentifier` 후 `nvarchar(36)`로 바꿔 문자 ID와 trim/lower 비교한다. 상세는 `.cursor/rules/ddw-sql-legacy-convert.mdc`.

## 최근 반영된 기능 (인계 시점)

### Trace Cap (S5D·DDW)

- blind+flange Cap: `DdwCapRule.IsBlindFlange` 공유. Name·QCode 모두 검사.
- DDW 원인: `INSTANCE_NM`(bulk-060)이 Name이면 Cap 실패 → Loop ING. **DISPLAY_NM 우선**으로 Name/QCode 저장 (`DdwSql`/`DdwGraphMapping`). **Admin DDW Cache 재생성 필수**.
- ING 사후보정: blind+flange는 S5D·DDW 공통. 그 외 S5D 보정은 S5D만. SVDI **미검증**.

### Excel / 결과서

- Summary B7 이후 설비 Name 왼쪽 정렬, Error POC 0건 green·오류 red.
- 유효 셀 검정 테두리, 수량·길이 천 단위 콤마 (ID 열 제외).
- POC 시트 설비 전환 행 연회색 배경.
- BOM을 Web/UI 옵션으로 제공; UT Group별 Fitting 사용량과 Pipe 길이(m) 내림차순.
- Pipe 최좌측 Very First Start Poc InstanceId; 같은 출발 POC 그룹 동일 값.
- Hookup Number를 Dynamic Property PointID 기준 조회로 보정.
- Trace 끝점: Num뿐 아니라 Pipe 행 전체 orange font + bold.
- Summary E1 설비 수량, B7 표 시작, V1 앱 버전; **Core/UI/Web 빌드 시** `build/stamp-version.ps1 -Bump`로 0.001 증가 (`build/AppVersion.txt` → `TraceAppVersion.Generated.cs`).

### Web / HTML

- 검수 기록에 건설코드 저장·검색·표시.
- 한글/중문 사용자 필터: UTF-8 Base64URL `user64` + Unicode NFC.
- Admin 권한 사용자 검수 기록 제외.
- 상위 2개 오류 추이: 최신 이력일 기준 최근 1개월; 1,000 이상 3.8k 형식.
- **Spare Nozzle Hitmap / Nozzle Matching** (GraphCache **v18**): 노즐 분석. **Hitmap=x2_m만**, Matching=Cache 있는 전 Line. Matching UT map·`TB_UTILITY_COMPATIBLE`·더나은조건/SLPM/유량NG 열·헤더 정렬·상태 필터·HTML top view. 콤비 부모+부속 POC 집계. 확정: `docs/SPARE_NOZZLE_KO.md`.
- **Digital Twin**: Scene BFS가 Outlet뿐 아니라 배관 endpoint 역인덱스도 사용(DDW `connected_poc_id`). Open POC는 진짜 미연결만 warn/info. Journey는 Trace 없으면 자동 Trace 후 재생.
- **Web ATM 위저드**: Pipe·노즐검수·Hitmap·Matching이 `.panel.atm` Step1(Cache)+Step2(작업). Pipe는 Cache→Tag(batch)→원형 Progress→**KPI+이슈표 동일 화면**→HTML 3D. Matching 실행 중 `#spareMatchJobCard`. ZIP UI 없음. 결과저장=`D:\HookupResult_{user}_yyyyMMdd`에 설비별 `jHook_{EQ}_{건설코드}_{user}_yyyyMMdd_HHmmss` + Summary 1개. 미배치·미설계는 개별 파일 제외·설비/POC 수량 **0**. 미배치 진단은 `D:\jHookLog\jHooklog_{user}_yyMMdd.log`. Export는 `DetailResults`로 설비별 개별 Excel. SVDI 미검증.
- **Utility Intelligence Workbench**: `#wbSearch` → workbench API → KPI(클릭 상세)·층 할당표·추천·Nozzle Compare Simulation. 부족(Deficit) 패널은 할당 표와 겹쳐 제거. Overall·층 만족율=층×UT **BDI 수요 충족**. 지정노즐 표의 노즐 SLPM·만족율은 **맵핑된 노즐 공급 합(BDI+Use Better)**. 화면의 Use Better=반경 내 비BDI 지정(내부 상태 RADIUS). 할당 표 상단 UT 버튼은 해당 UT만 표시. Simulation 건수는 BDI 노즐보다 가까운 후보만. Mapping UT는 `미사용` 제외, `UT Group BIM` 우선. `test.lock`은 exe·작업폴더·상위·`test.lock.txt`이며 메뉴는 Nozzle Matching만(훅업설계사). 비교 표의 삼우 지정 노즐 점수는 후보와 같은 ConnectionScore(BDI +25). 구형 `JLic.Core.dll`이 옆에 있어도 시연 Admin. APPLY 없음. SVDI·Release **미검증**.
- **HTML 3D 길이**: 선은 삽입점 직선, 선 옆 숫자는 GraphCache `pipe.Length`(화면 거리 아님). 길이는 Pipe 스텝에만 붙임(앞뒤 Pipe 길이 빌려붙이기 금지). POC STATUS에 경로 배관 길이 합(`Length(m)`) 표시. SVDI HTML 재생성 미검증.
- **Web 대화 1차 (2026-12-21)**: `#chatDock` + `POST /api/chat`. 의도만 키워드·FuzzySharp 2.0.2, 숫자는 GraphCache·Job·검수 기록. `EnsureCacheReady`를 타지 않는다. FuzzySharp는 Costura. 2차 모델 계획은 `docs/WEB_CHAT_ASSIST_PLAN_KO.md`. **SVDI 미검증.**
- **Web 대화 답 보강 (2026-12-22)**: 답에 Sub·BIM·ERR·길이·Feedback. 세션 Tag·목록으로 “그 설비/첫 번째”. 진행·미배치·수량·48시간. ONNX 반입·실행은 `docs/WEB_CHAT_ONNX_EMBED_KO.md`. Cloud VM에서 MiniLM INT8 CPU 실행은 확인했으나 짧은 한국어 의도 점수가 불안정해 코드는 아직 규칙형. **SVDI 미검증.**
- **HTML 3D 형상·BIM Group 시트 (2026-12-20)**: 설비는 모서리가 둥근 파란 정육면체이고 앞면에 Sub1 글자 `MAIN=M`, `SUB=S`, `GCS=G`, `environment=E`, `PCS=P`를 쓴다. 설비 이름은 `#1B3A5A`, 옆 Division은 `#8A6232`. 배관 사이 컴포넌트는 주황 원(`#E3924A`). TOF Tag·NOZ ConnectionTag가 설비 Tag와 `EquipmentTagMatcher`로 다르면 호박색. Pipe 검수 완료의 이슈 설비 수량은 `--warn` 노랑. Excel에 `Group` 시트를 추가한다. 설비 Tag로 그룹을 찾고, 추적 객체가 그룹에 없으면 누락, 그룹에만 있는 캐시 객체는 추가로 적는다. 멤버는 GraphCache가 아니라 sidecar **v3** `members.bin`이다. Admin이 DDW `TB_INSTANCEGROUPMEMBERS`를 다시 저장해야 한다. 멤버 조회가 실패하면 v2만 남기고 시트는 `멤버캐시없음`이다. 멤버 테이블 live 열과 S5D `ConfigurationGroupLog.InstanceID`는 현장 미확인. GraphCache 버전은 올리지 않는다. **SVDI·실DB 미검증.**
- **Twin UI 1·2단계**: `docs/SCS_POC_TRACE_UI_DESIGN_KO.md`. `#panel-twin` navy/cyan·KPI·속성·하단 Replay·트리 필터·Isolate/Connections. 근사 형상·API 불변. SVDI WebGL **미검증**.

### DDW SQL / 캐시 연구

- Pump POC·Middle Foreline: X/Y `decimal(19,2)` 비교 SQL (`docs/queries/MiddleForeline*.sql`).
- Division binary ID 조인·구버전 SSMS 변환 규칙.
- 기 배치 설비 목록·최초 배치시각: live∪`TB_MODELINSTANCES_HIST` 최소 `version_sequence` (`docs/queries/AllPlacedEquipment.sql`, `docs/AllPlacedEquipment_KO.md`).
- 기간 내 middle foreline + 같은 건설코드 1-MAIN TOOL의 Sub1/Sub2: `docs/queries/MiddleForelinePlacedPeriod.sql`, `docs/MiddleForelinePlacedPeriod_KO.md`.
- 건설코드 설비 삭제자·삭제 시각: `docs/queries/DeletedConstructionCode.sql`, `docs/DeletedConstructionCode_KO.md`. 삭제 행은 `version_sequence >= 1000000000`, 시각은 `LAST_UPDATE`.
- S5D/DDW 캐시 행 집합·레코드 비용·v16 경량화 후보 (`docs/CACHE_SIZE_AND_BOUNDARY_STUDY_KO.md`).
- Boundary box: GraphCache 확장이 아니라 SpatialCache + AABB + 2단계 packed BVH 설계.

## 수정 파일 참조 (핵심)

| 파일 | 핵심 변경 |
|------|-----------|
| `PocTrace.Core/Engine/Reporting/ExcelLook.cs` | 공통 테두리·숫자·상태 색 |
| `PocTrace.Core/Engine/Reporting/TraceExcelReportService.cs` | Summary/BOM/POC 서식, UT Group Fitting, 끝점 행 강조 |
| `PocTrace.Core/Engine/Reporting/DdwTraceSheet.cs` | Very First Start POC, Hookup, Pipe 행 |
| `PocTrace.Core/Engine/Cache/GraphCacheManager.cs` | Dynamic Property/Hookup 조회 보조 |
| `PocTrace.Core/Infrastructure/Data/S5dGraphQueryProvider.cs` | Hookup OWNERID 매칭 감사 로그 |
| `PocTrace.Web/InspectionHistory.cs` | ConstructionCodes 역호환, NFC, 건설코드 검색, 조회 조기 필터 |
| `PocTrace.Web/PortalService.cs` | 건설코드 수집, Admin 기록 차단 |
| `PocTrace.Web/PortalServer.cs` | user64 디코딩, `POST /api/chat`, 파일 스트리밍 전송 |
| `PocTrace.UI/MainForm.cs` | 배치 Excel 백그라운드 읽기, RichTextBox 비활성, Binding 복구 |
| `PocTrace.Core/Engine/Reporting/EqCodeSheet.cs` | `Read(Stream)` 추가, 기존 `Read(byte[])` 유지 |
| `PocTrace.Web/ChatAssist.cs` | 대화 의도(키워드+FuzzySharp)와 Cache/Job 답변 |
| `PocTrace.Web/wwwroot/history.html`, `WebExcel.cs` | 건설코드 열·필터 |
| `PocTrace.Core/Templates/assets/js/poc-charts.js` | 최근 1개월 오류 추이, k 약어 |
| `PocTrace.Core/Engine/Reporting/DailyReportModuleRegistry.cs` | Daily Report 모듈 등록 |
| `docs/DailyReport_Architecture_KO.md` | Shell·Registry·신규 검수 추가 절차 |

### UI·Web 메모리/I/O (2026-12-23)

- Viewer `MainForm`: 배치 Excel은 `FileStream`+`EqCodeSheet.Read(Stream)`을 `Task.Run`으로 읽고, `_formBusy`·`IsBusy`·`spinnerLoading`으로 중복 실행을 막는다. `txtBatchInput`은 RichTextBox라 TextBox 캐스팅을 쓰지 않는다. 배치 성공·실패 모두 `finally`에서 BindingSource를 복구한다. 폼 종료 뒤에는 UI를 만지지 않는다.
- Web `PortalServer.WriteFile`: 파일 전체를 `byte[]`로 올리지 않고 64KB `CopyTo`로 보낸다. 헤더를 보낸 뒤 연결이 끊기면 Abort만 하고 JSON을 이어 붙이지 않는다.
- Viewer 배치 Trace: `ConcurrentBag.ToList()`를 병렬 종료 후 한 번만 만들어 Summary/HTML/그리드에 재사용한다. 병렬도는 기존 `MaxParallelTrace`를 유지한다.
- 검수 이력: `EnumerateFiles`, 월 파일 선필터 유지, 조회 조건은 행을 만들 때 적용한다. 사용자·Method·Line 목록은 필터 전 집합과 같다. **SVDI 공유 드라이브 실측 미검증.**

## 해결된 문제 (요약)

Excel 서식·BOM 옵션, Pipe 끝점 행 강조, Hookup PointID 조회, Web 건설코드·사용자 필터·Admin 제외, 오류 추이 기간·가독성, Foreline SQL Division/decimal 비교, S5D/DDW 캐시 용량 차이 원인(포맷 버전이 아닌 행 집합). Viewer 배치 Excel UI 멈춤, Web 대용량 파일 전체 적재, 배치 결과 중복 `ToList`.

## 미해결·현장 검증 필요

- Release 전체 빌드와 공유 폴더 배포 후 Web/UI/철거/노즐 동시 실행.
- Hookup Number 실데이터·`hookupOwners=0` 시 원본 뷰 공백 여부.
- 기존 JSONL에 `ConstructionCodes` 없음 → 과거 이력 건설코드 빈 값.
- 캐시 count·unique·bytes/row·중복·빈 endpoint·Pipe-owner POC 비율 **계측 미구현**.
- SpatialCache 설계만 완료; S5D 캐시에 정확 AABB용 좌표 부족.
- Pipe-owner POC 제거·dynprops dedup은 Trace/철거/노즐 **동등성 검증 전 적용 금지**.
- DDW 전체 설비 일배치, Water/MainLine, Takeoff, 남은 SVDI 조회.
- **Takeoff size ↔ Damper POC size (v19)**: S5D `TakeoffLog.diameter`(m)→mm. DDW Takeoff·Damper는 모두 `TB_POCINSTANCES.DIAMETER`(mm). TOF에서 연결 Damper POC Size와 다르면 연결정보상이. Admin 캐시 재생성 필수. 구 캐시 Size=0은 건너뜀. v19 `takeoffs.bin` 끝에 Size가 붙으므로 Core.dll·UI·Web·철거·노즐을 같은 빌드로 올린다. **SVDI 재캐시·실연결 Damper POC 미검증.**
- 캐시 v16 문자열 사전·presence bit·3슬롯 압축 미구현.
- **Spare / GraphCache v16**: 코드 반영. **SVDI에서 Admin DDW Cache(v16) 재생성·Hitmap/Matching 스모크 미검증**. 혁신 4·5·6 미완. `NozzleStartResolver` 금지.
- **Admin S5D full sync 시간 초과**: POC 행마다 돌던 `W5D_NOZZLEDATA` 상관 서브쿼리를 `GetSelectNozzleBdi` 1회 조회로 바꿨다. S5D 조회 `CommandTimeout=0`, 실패 로그에 단계 이름. **SVDI에서 full sync·Cache Only 재실행과 Matching BDI 미검증.**
- **X2-M 일배치**: Start(02:00)·Run Full은 `TargetDatabases`와 `x2_m`을 돌린다. `x2_m`은 monami(DDW)로 읽고 캐시 키는 `x2_m`, 보고서 표시는 **X2-M**. Cache Only는 라인 선택. 일일 보고서 검수 규칙·설계 진척은 `?admin=1` 브라우저만. Run Full·Start는 JobData에 `Lines`가 없다. `GetString("Lines")`는 키가 없으면 `Key Lines not found`로 죽으므로, 키가 없을 때만 전체 스케줄 라인으로 본다. **SVDI 스케줄·index.html 미검증.**
- **설비 범위**: EQP ID 목록은 Sub1 `1-`·`6-`만 (`GetSelectAllEquipments`, `SelectDdwDailyEquipments`). 그 Tag의 POC는 `EquipmentSub1Scope.IsPocLookup`으로 Sub1 `1-`부터 `7-`까지, x1부터 X2-M까지 같다. Web·UI에 Tag를 직접 넣으면 DDW는 캐시 `Type=Equipment` 또는 설비 `model_type`(50594049 등)을 시작 설비로 본다. Sub1 `environment`처럼 접두사가 없어도 미배치로 두지 않는다. GRATING·BIM은 제외. S5D 시작 설비는 계속 Sub1 `1-`부터 `7-`다. **SVDI x2_m 실Tag 미검증.**
- **Web 포털**: 밝은 화면은 크림 바탕과 파스텔 하늘·민트·복숭아다. `#panel-twin` 색은 그대로다. 보기 전환은 헤더의 요약/작업이며 사이드바 탭이 아니다. 요약은 Pipe 옵션 패널을 접는다. Cache 로드 중 단계 알약, 오류는 한 줄과 다시 실행 버튼. 커맨드 팔레트와 `index.html`·`PortalService.cs` 분리는 아직 없다. **SVDI 미검증.**
- **C레벨 보고서**: 연결율 기준은 같다. 상위 2개 오류 카드가 스크롤 영역 높이 100%로 늘어나 그래프 아래가 비어 있었다. 카드는 내용 높이, 그래프는 168px다. 색은 파스텔 하늘·복숭아·버터·라일락이다. **생성 HTML·SVDI 미검증.**
- **Daily Report VOC (2026-12-20)**: index·라인 추세 기본은 최근 1주. 1달은 주 평균, 1년은 월 평균이며 %를 붙인다. 연결율 추세는 전폭, 그 아래 검수 설비 모수 순서는 EQPID, 9대공정, GCS, Infra, 총 설비, 총 POC. 각 수량에 전일 대비 증감과 %를 붙인다. 9대공정은 Sub1 `6-` GCS를 넣지 않는다. 파이 라벨은 `58%(35k)`. 라인 보고서 공정 차트 아래: 설비 배관 마지막 수정 연도(2020년부터, 0건 연도 생략)별 상위 2개 오류 점유율(그해 건수/현재 그 오류 전체). 수량은 표시하지 않는다. 배관 날짜는 Trace Step의 Pipe `OpTime` 최대값이다. GraphCache 버전은 올리지 않는다. 다크모드 차트 글자색을 배경과 분리. Admin **HTML Only**는 공유 GraphCache를 읽고 Trace·HTML만 다시 만든다. DB 그래프 조회, 캐시 저장, Excel은 하지 않는다. Daily Report `index.html`은 저장소 파일이 아니라 Admin이 `DailyReportPath`에 만든다. **Admin Full·HTML Only·생성 HTML·SVDI 미검증.**
- **UI·Web 메모리/I/O (2026-12-23)**: Viewer 배치 Excel 백그라운드 읽기, Web `WriteFile` 스트리밍, 배치 `ToList` 1회, 이력 `EnumerateFiles`·조기 필터. Trace/SQL/GraphCache/결과서 형식은 그대로다. `PortalService.cs` 전면 분리는 하지 않았다. 기존 `GC.Collect`는 유지했다. **SVDI 대용량 Excel·ZIP·공유 이력 실측과 Viewer UI 실기동은 미검증.**
- **Daily Report 모듈 기반 (2026-12-23)**: 연결율은 검수 모듈 `connection`으로 등록했다. Shell·Registry·공통 UI 헬퍼만 추가했고, 연결율 판정·History·H/U 주석 화면은 그대로다. 새 검수 수식은 넣지 않았다. 상세는 `docs/DailyReport_Architecture_KO.md`. **Admin HTML 재생성·SVDI file:// 화면 미검증.**
- **Daily Report Dashboard Shell (2026-12-24)**: Header는 PocTrace / Overview / 정합성 검수 드롭다운 / Admin 메뉴다. 검수 메뉴는 Registry에서 만들고 미구현 모듈은 숨긴다. 필터는 URL → localStorage → 기본값. 즐겨찾기·최근 사용은 브라우저 로컬. 연결율 판정과 H/U 주석은 그대로다. **Admin HTML 재생성·SVDI file:// 화면 미검증.**
- **Daily Report Overview·connectivity (2026-12-24)**: 첫 화면 `index.html`은 Overview다. 연결율 모듈 Id는 `connectivity`이고 본문은 `connectivity.html`, 라인은 기존 `report_{db}.html`과 별칭 `connectivity_{db}.html`이다. Overview는 `data_overview.js`만 읽고, 연결율 KPI는 기존 산술평균을 유지한다. 이전 Id `connection`과 옛 Summary `index.html`은 호환한다. H/U 주석은 그대로다. **Admin HTML 재생성·SVDI file:// 화면 미검증.**
- **Daily Report Theme Engine (2026-12-24)**: 기본 테마 `poc-classic`이 기존 라이트·다크 원형이다. `arctic-blue`, `graphite`, `ocean-teal`, `midnight`를 설정에서 고른다. 테마와 Light/Dark/System은 따로 저장한다. 토큰은 `tokens.css`, 테마 CSS는 `assets/css/themes/`. 테마 변경은 새로고침 없이 필터·검색을 유지하고 차트를 다시 칠한다. 연결율 판정과 H/U 주석은 그대로다. **Admin HTML 재생성·SVDI file:// 화면 미검증.**
- **Daily Report Settings Center (2026-12-24)**: 모든 보고서 화면 우측 상단 설정 아이콘이 Side Drawer를 연다. 테마 카드는 같은 합성 Dashboard 미리보기를 쓰고, 카드 클릭은 현재 화면에 임시 적용, 적용은 저장, 취소·ESC는 이전 설정으로 되돌린다. Light/Dark/System, 밀도, 글자 크기, 시작 화면, 즐겨찾기, 언어, 모션 최소화는 브라우저 localStorage에만 둔다. `file://`에서는 테마 ID 등 UI 설정만 링크에 붙인다. 설정 변경은 보고서 데이터 재로딩과 Grid 재생성을 하지 않는다. **Admin HTML 재생성·SVDI 공유 폴더 file:// 미검증.**
- **Daily Report Module Template (2026-12-24)**: 개발용 `example` 모듈을 넣었다. `DevOnly`라서 운영 메뉴·Overview·즐겨찾기에는 나오지 않는다. 합성 DTO·HTML·KPI·필터·차트 4종·페이지 Grid·Drill-down은 `example.html`에서 본다. 이력 파일은 읽기 실패 시 원본을 유지하고, 저장은 임시 파일 교체다. 추가 절차는 `docs/DailyReport_Module_Development_KO.md`, 테마는 `docs/DailyReport_Theme_Guide_KO.md`. 연결율 판정과 GraphCache는 그대로다. **Admin HTML 재생성·SVDI 공유 폴더 file:// 미검증.**

## 다음 작업 우선순위

| 순위 | 작업 | 완료 조건 |
|------|------|-----------|
| 1 | 현장 빌드·스모크 | Excel 각 시트, Hookup, 끝점 행, Web 한·중 필터, 1개월 그래프 |
| 2 | Admin 캐시 계측 | x1/x2_m count·unique·bytes/row·중복·빈 endpoint·Pipe-owner POC |
| 3 | Hookup 원천 판정 | OWNERID 분포·PointID lookup 성공 샘플 |
| 4 | DDW 운영 마감 | x2_m 전체 설비 배치 SQL, SVDI 쿼리, TraceBench 대조 |
| 5 | SpatialCache 파일럿 | 1만~10만 객체 float64 AABB, brute-force 대비 false negative 0 |
| 6 | 캐시 v16 확정 | 계측 ROI 후 reader/writer·Admin full save 계획 |
| 7 | VOC 빈 노즐 매칭 | Impl Guide Step A→F: Core matcher → 보고 → Web API(히트맵/What-if) → 혁신 → SVDI 스모크 |
| — | Digital Twin Innovation (코드) | **Admin 전용**(메뉴·`/api/twin/*`·`/api/spare/*`). Workbench: Scene(POC 중심 박스)·Health·Replay overlay·Space/Change/Spare/Review. 기능 목록 `docs/DIGITAL_TWIN_CAPABILITIES_KO.md`. TraceEngine/GraphCache **불변**. P2 미구현. SVDI WebGL **미검증**. |
| — | 업그레이드 10안 설계 | Claude 아이디어 분석·로드맵: `docs/UPGRADE_IDEAS_10_DESIGN_KO.md`. 구현은 Innovation Upgrade 계획으로 이관. |
| — | Pipe Web ATM UX | VOC+수정: 라인4버튼·다음·chip·사이즈원복·다크모드·양식테두리·자동저장폴더/파일명·Drawing제외·이슈표/HTML전체화면. SVDI **미검증**. |
| — | Twin 작업면 UI | **1·2단계 코드 반영** (`docs/SCS_POC_TRACE_UI_DESIGN_KO.md`). 3단계 ATM 미리보기 색·SVDI WebGL 미검증. |

## 로그·버전·배포 (2026-12-14)

| 항목 | 내용 |
|------|------|
| 버전 | `build/AppVersion.txt` + `build/stamp-version.ps1`. Core/UI/Web `BeforeBuild`에서 `-Bump`(60초 내 중복 방지). 표시는 `TraceAppVersion.Display()` / Web `lic.version`. |
| 로직 로그 | `D:\jHookLog\jHooklog_{라이선스User}_yyMMdd.log` |
| Web 실행 로그 | exe `\log\web-yyyyMMdd.log`만. `open\` 삭제. 7일 지난 로그 시작 시 삭제. |
| config | `AppConfigBootstrap`: `config\{exe}.config` 우선. `db.secret`·`memory-load.path.txt`는 `config\`. `user_settings.json`은 LocalAppData. |
| 업데이트 중 | `Y:\jHook\Maintenance.lock` → 비Admin Web/UI/철거/노즐 팝업 후 종료. Admin 통과. |
| jHook 업무 로그 | `D:\jHookLog\jHooklog_{user}_yyMMdd.log` — `stage=` MemoryLoad 진단은 `memory-load_*.log`로 분리. |
| Excel 저장 | 설비 1대면 Summary.xlsx 생략(개별만). Pipe 날배관 `S: Model Name`=`pipe`. |
| DDW Hookup | `HookNumber`가 훅업·pipe number. `S5_LATERAL_NUMBER`는 1차 BIM lateral. exhaust는 Sub1 무관, vac는 Main·Sub. module·poc no는 대조하지 않는다. 공백은 `훅업넘버 미입력`, 접두 불일치는 `훅업넘버 불일치`. 같은 배관 번호가 다르면 `동일배관 훅업넘버상이`. 같은 설비의 다른 POC가 poc no 포함 같은 번호를 쓰면 `훅업넘버 중복`. Poc 엑셀 C·D열은 이슈 2개 이상이면 쉼표 뒤 줄바꿈. Admin 재캐시. |
| HTML 3D 층선 | Z=`300/5400/12950/23450` → 1F~4F. 기본 Front. POC Status에 Issues(적/녹). 배관 길이 라벨 없음. 설비는 둥근 파란 육면체와 Sub1 글자, 피팅은 주황 원. |
| BIM Group sidecar | v3 `members.bin`. Excel `Group` 시트가 추적 객체와 그룹 멤버를 대조한다. Summary에 Group 오류 수량을 적는다. Admin 재저장 필요. |
| DDW TOF Tag | Takeoff POC의 `TB_POCINSTANCES.tag` 열을 캐시 tags map에 보강. 속성만 보면 Damper[] 공백·연결정보누락. |
| DDW TOF 판정 | PocId=damper/duct 쪽만. 훅업 배관 쪽 ByPoc 금지. 날배관→17301768 스텁은 반대쪽 일반 배관으로 통과. |
| Takeoff Size v19 | S5D `TakeoffLog.diameter`(m)×1000 반올림 mm. DDW Takeoff·Damper POC는 `TB_POCINSTANCES.DIAMETER`(mm). Size가 다르면 연결정보상이. Admin 재캐시. |
| assets | three/leaflet 바이너리 Git 생략. `docs/ASSETS_OFFLINE_KO.md`. |
| 미배치 0/0 | `EquipmentSummaryBuilder`에서 미배치·미설계는 설비/POC 수량 0. |
| 미배치 원인 | `TraceEngine.LogPlacementMiss` → jHookLog. `model_type=50594049`+`sub1=environment`는 Fitting으로 잘못 분류되던 문제 → Classify 순서 수정. 이후 `IsRealEquipment`가 Sub1 `1-`~`7-`만 보게 바뀌어 environment 설비가 다시 미배치가 됐다. DDW는 `Type=Equipment`와 설비 ModelType을 다시 인정한다. |

## 반드시 유지할 개발 규칙

| 영역 | 규칙 |
|------|------|
| Git | `docs/WORKFLOW_KO.md`, `.cursor/rules/git-workflow.mdc`, `.cursor/rules/conversation-requirements-main.mdc` — 작업 브랜치 commit/push/PR 후 **별도 요청 없이** `git push origin HEAD:main` (fast-forward만). 강제 push 금지. 새 대화에도 `alwaysApply`로 적용. |
| 컴파일 | `.cursor/rules/compile-no-basic-errors.mdc` — 커밋·main 전 기본 컴파일 오류 금지. |
| SVDI | `docs/SVDI-SHARED-RUN.md`, `.cursor/rules/svdi-shared-run.mdc` — Admin `D:\PocAdmin`, 나머지 동일 공유 폴더·동일 Core.dll. 사용자별/exe별 캐시 복사 금지. Costura·`config/db.secret`. |
| DDW SQL | `.cursor/rules/ddw-sql-legacy-convert.mdc` |
| C# | `.cursor/rules/csharp-same-name.mdc` — 안쪽 블록에 바깥과 같은 지역변수명 금지 (`segmentUt` 등). |
| csproj | `.cursor/rules/csharp-csproj-compile-include.mdc` (`alwaysApply`) — 비-SDK csproj에 새 `.cs` 추가 시 `<Compile Include>` 필수. 누락 시 CS0246·CS0518 연쇄. |
| 캐시 포맷 | section version 동시 상향, generation 원자 전환, Admin full save. |
| Web 이력 | Admin 권한 검수 기록 안 함; JSONL 역호환. |
| 답변 | `.cursor/rules/reply-mobile-ko.mdc` — 한국어, 코드·경로 중심, 대용량 이미지·녹화 제외. |

## 문서 갱신

아키텍처·미해결 목록·우선순위가 바뀌면 이 파일을 같은 PR에 갱신한다. `docs/README.md` 색인에 이 파일이 등록되어 있다.