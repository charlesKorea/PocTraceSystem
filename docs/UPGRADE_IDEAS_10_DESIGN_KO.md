# PocTrace 업그레이드 아이디어 10가지 — 반영 가능 분석·설계서

| 항목 | 내용 |
|------|------|
| 원문 | Claude 「PocTrace 업그레이드 아이디어 10가지」(업로드 HTML) |
| 기준 코드 | `main` · GraphCache v17 · Web Twin L1/L2 반영 후 |
| 작성일 | 2026-12-10 (Asia/Shanghai) |
| 성격 | **설계·우선순위 문서**. 본 문서만으로 기능 구현을 완료 처리하지 않음 |
| 검증 | Cloud VM에서 SVDI·실 Cache·Release 빌드 **미실행** |

원문은 “결과 일회성 도구 → **변경 감지·조치·비용 근거**”로 가치를 옮기자는 방향이다. 아래는 그 10항을 **현재 저장소·확정 MVP·폐쇄망 제약**에 맞춰 재평가한 설계다.

관련 확정: `docs/DIGITAL_TWIN_FEASIBILITY_KO.md` §11, `.cursor/rules/digital-twin-mvp.mdc`  
(로컬 Web.exe+JLic · DDW x2_m Twin · Vue/IIS 비대상 · 상태색 KPI 비대상 · 직선 근사 3D)

---

## 1. 원문 전제에 대한 코드 검증 (맞음/보완)

| Claude 전제 | 코드 사실 | 설계 반영 |
|-------------|-----------|-----------|
| Three vendor에 README만 있음 | `wwwroot/.../vendor/three/0.170.0/README.txt`만 Git에 있음 | Twin 스모크 전 **수동 반입** 필수 |
| 검수 이력은 발견 중심, 해결 추적 약함 | `InspectionHistory` JSONL: 사용자·시각·라인·대상·건설코드 | **이슈 원장(#2)** 이 공백을 채움 |
| `index.html` 비대 | ~3.8k+ 줄 + Twin 추가 | #7·#8 전에 **JS 분리**를 선행 권장 |
| `X-PocTrace`가 삭제에만 | `PortalServer` history delete만 헤더 검사 | **공통 POST CSRF성 헤더**를 hardening으로 묶음 (#10 부속) |
| 캐시 2세대 보관 | `CacheGenerationStore` + `CacheKeepGenerations` | #1 Diff의 출발점. GUID 세대 간 유지 **실측 필요** |
| ReverseTrace 존재 | `ReverseTraceEngine` / NozzleTrace | #4에 재사용 |
| Schema readiness | `SchemaReadinessProbe` | #10 배지에 활용 후보 |
| 단가/5D 코드 없음 | QCode·길이·구경만 있음 | #5·#6은 **외부 단가 CSV 계약** 없이는 불가 |

---

## 2. 아이디어별 반영 가능 판정

난이도: **코드 침습·데이터 의존·위험** 기준 (일정 일수 아님).

### A. 고객 가치

#### #1 설계 변경 레이더

| | |
|--|--|
| 요지 | 이전/현재 GraphCache 세대 비교 → 추가·삭제·재연결 Pipe/POC · **바뀐 설비만 재검수** |
| 가능 | **△→✅** (단계적) |
| 근거 | `CacheGenerationStore`가 live+previous를 남김. `EnumerateNodes/Pocs/Pipes`로 집합 Diff 가능 |
| 막힘 | 세대 간 InstanceId/PipeId **안정성 미검증**. S5D·DDW 스키마별 Diff 규칙 상이. 전량 로드 메모리 |
| MVP 설계 | 1) `x2_m`만 2) Diff = GUID 집합 + endpoint 쌍 해시 3) 결과: added/removed/changedPipes, affectedEquipmentTags 4) Web: “변경 설비만 Trace” 체크리스트 |
| 금지 | 운영 DB 쓰기, Diff를 위해 캐시 포맷 성급 변경 |
| 산출 API(안) | `GET/POST /api/diff/cache?db=x2_m` → summary + tag list |

#### #2 이슈 원장과 자동 종결 — **최우선 추천**

| | |
|--|--|
| 요지 | 이슈 키 = `StartPoc + RuleId + End` · 신규/담당/예외/해결/재발 · 재Trace 시 사라지면 해결 후보 |
| 가능 | **✅** |
| 근거 | Trace 결과·Rule 판정은 이미 있음. `Y:\...\PocTraceWebHistory` JSONL 패턴 재사용 가능 (`InspectionHistory`) |
| 막힘 | RuleId를 TraceIssue에 **안정적으로 노출**하는지 통일 필요. “해결”은 자동 확정이 아니라 **후보+수동 확정**이어야 함 |
| MVP 설계 | 저장소: `issue-ledger_{db}.jsonl` (공유 이력 경로). 상태 enum: `Open/Assigned/Waived/ResolvedCandidate/Resolved/Regressed`. 키 정규화 문서화. Web 탭 “이슈 원장” |
| 타 아이디어 연결 | #1·#3·#9가 **같은 이슈 키**를 재사용 |
| 산출 API(안) | `GET/POST /api/issues`, `POST /api/issues/reconcile` (이번 Trace 결과와 merge) |

#### #3 근본원인 묶기

| | |
|--|--|
| 요지 | 이슈 다건을 공통 Takeoff/Pipe/Tag로 묶어 “한 곳 수정 → N건” |
| 가능 | **✅** (#2 이후) |
| 근거 | `TraceResult.Steps` 교집합·빈도 집계는 pure C# |
| 막힘 | 대량 이슈에서 Steps 전체 로드 비용. 휴리스틱 설명 문구 필요 |
| MVP 설계 | #2 ledger 또는 최신 Trace issues 입력 → cluster top-K. UI 표만. AI 없음 |

#### #4 영향 범위 분석

| | |
|--|--|
| 요지 | Main/Damper/Takeoff 선택 → 연결 설비·POC 역추적 (Shutdown/Tie-in 검토) |
| 가능 | **✅~△** |
| 근거 | `ReverseTraceEngine` 존재. Web `/api/nozzle-traces` 유사 진입점 |
| 막힘 | 밸브·유동 방향 데이터 부족 → **“연결 범위”만** 표기 (원문과 동일). Twin 직선 3D와 혼동 주의 |
| MVP 설계 | Web “영향 범위” 패널: 시작 키 + Reverse 결과 표 + (선택) Twin highlight. 문구: 유동/차단 범위 아님 |

#### #5 5D 원가 레이어

| | |
|--|--|
| 요지 | 단가 CSV × QCode·구경·길이 → 설비별 배관 원가 |
| 가능 | **△** (데이터 계약 후) |
| 근거 | Trace/BOM에 QCode·길이·Size 있음. **단가 테이블은 코드에 없음** |
| 막힘 | 단가 출처·통화·개정·권한. 잘못된 금액을 고객 보고에 쓰면 리스크 큼 |
| MVP 설계 | 1) `UtMapping.csv`처럼 공유폴더 `CostBook.csv` 스키마 확정 2) 읽기 전용 join 3) 보고서에 “단가버전·미매칭 QCode 수” 배지 필수 |
| 사용자 확인 | 단가 CSV 컬럼·갱신 주기·공개 범위 |

#### #6 표준 경로 DNA

| | |
|--|--|
| 요지 | 동형 설비 길이·피팅·분기 비교 → 과다설계 · (#5와 합치면 절감액) |
| 가능 | **△** (#5·템플릿 정의 후) |
| 근거 | Template/BIM 쪽 sidecar·콤비 규칙 일부 존재. “표준 경로” 정의는 업무 합의 필요 |
| 막힘 | 어떤 Tag 패턴이 동형인지, 표준 길이 허용 편차 |
| MVP 설계 | 동형 키(모델/Sub1/건설코드 prefix)로 통계만 먼저. 절감액은 #5 이후 |

### B. UI/UX

#### #7 클릭형 경로 단선도 (SVG)

| | |
|--|--|
| 요지 | 이슈 행 클릭 → 설비→POC→Pipe→Takeoff SVG, 끊김 적색 |
| 가능 | **✅** (우선 권장) |
| 근거 | CDN 불필요. `TraceSketch`/HTML drawing보다 **원인 파악용 단선**에 적합. Twin 3D와 역할 분리 |
| 막힘 | `index.html` 비대 → `poc-path-svg.js` 분리 권장 |
| MVP 설계 | Trace/이슈 표 행 → 우측 또는 모달 SVG. 노드 클릭 시 기존 상세/ Twin object API 연동 가능 |

#### #8 통합 검색창 (Ctrl+K)

| | |
|--|--|
| 요지 | Tag·건설코드·Hookup·최근 작업 통합 검색 후 Trace |
| 가능 | **✅** |
| 근거 | Cache에 Tag/건설코드/Hookup(dynprops) 조회 경로 있음. 최근 작업은 localStorage·history JSONL |
| 막힘 | Hookup 검색은 PointID 매칭 이슈(인계서 미검증) 명시 |
| MVP 설계 | 전역 팔레트 UI. 엔터 → 해당 메뉴+입력 채움+Trace/Scene. 가상 스크롤은 표가 커질 때 2차 |

#### #9 담당사별 조치 패키지

| | |
|--|--|
| 요지 | 회사·작업자별 수정 목록 한·중 Excel/HTML |
| 가능 | **✅** (#2 또는 최신 Trace issues 기반) |
| 근거 | Pipe `UserName`/`CompanyName`이 TraceStep·요약에 있음. EPPlus·기존 HTML 템플릿 |
| 막힘 | **귀책 확정 아님** — UI/파일 헤더에 “확인 담당 후보” 고지 필수 |
| MVP 설계 | #2 상태=Open 이슈를 Company 그룹 → `ActionPack_{date}.xlsx` |

#### #10 검수 신뢰 배지

| | |
|--|--|
| 요지 | 캐시 시각·세대·앱버전·규칙·누락률을 화면/보고서 공통 표시 |
| 가능 | **✅** (가장 낮은 난이도·즉시 체감) |
| 근거 | `CacheFreshnessGuard`, manifest version, Viewer 버전 스탬프, Twin `coordinateSystem` 패턴 |
| 막힘 | “누락률” 정의(좌표 0,0,0 POC 비율 등) 합의 |
| MVP 설계 | Web 상단/각 패널 chip: `db · cacheSavedAt · gen · appVer · schemaHint`. Excel Summary에도 동일 블록. `SchemaReadinessProbe`는 Admin/로드 시 요약만 |

---

## 3. 추천 로드맵 (원문 순서 재조정)

확정 제약(로컬 exe·오프라인·Twin은 x2_m 근사)을 반영한 순서다.

| 단계 | 항목 | 난이도 | 효과 | 선행 |
|------|------|--------|------|------|
| **0. 기반** | `index.html` 기능 JS 분리 · POST `X-PocTrace` 공통화 · Three 반입 스모크 | 낮음 | 이후 작업 안전 | — |
| **1차 UI** | **#10** 신뢰 배지 · **#7** SVG 단선도 · **#8** Ctrl+K | 낮~중 | 즉시 체감 | 0 |
| **2차 조치** | **#2** 이슈 원장 · **#9** 조치 패키지 · **#3** 근본원인 묶기 | 중 | “발견→해결” 보고 | #10 권장 |
| **3차 절감** | **#1** 변경 레이더 · (#5 단가 CSV 확보 시) **#5→#6** | 중~높 | 재검수·원가 | #2 키 재사용 |
| **검증 후** | **#4** 영향 범위 (연결 범위만) | 중~높 | 시공 검토 | Reverse 동등성·문구 |

원문 “하나만 고르면 **#2**” — **동의**. Twin 3D와 충돌하지 않고, #1/#3/#9의 허브가 된다.

---

## 4. 목표 아키텍처 (추가 시)

```text
PocTrace.Web.exe (로컬, JLic)
  wwwroot/  (jcs-glass, twin-viewer, path-svg, command-palette)
  PortalService
    ├─ TraceEngine / ReverseTraceEngine   (기존)
    ├─ TwinSceneBuilder                   (기존 L1/L2)
    ├─ IssueLedgerStore                   (#2 신규, JSONL on Y:)
    ├─ CacheDiffService                   (#1 신규, 세대 폴더 읽기)
    ├─ CauseClusterService                (#3)
    └─ CostBookReader                     (#5, 선택 CSV)

공유
  X:\jHOOK\PocTraceData\GraphCache_*\generation\
  Y:\...\PocTraceWebHistory\  (+ issue-ledger_*.jsonl)
```

- IIS/ASP.NET Core/Vue: **여전히 비대상** (Digital Twin 확정과 동일).
- 운영 DB DDL/쓰기: **금지**.
- GraphCache 포맷 상향: Diff·원장 때문에 **하지 않음**. sidecar/JSONL만.

---

## 5. 데이터·키 설계 (핵심)

### 5.1 이슈 고유키 (#2)

권장 정규화:

```text
IssueKey = sha1( db | StartPocId | RuleId | EndType | EndPocOrNodeId )
```

- `RuleId`: 기존 검수 Rule 식별자. 없으면 `STATUS`+규칙명 문자열 fallback (문서에 fallback 표기).
- 재Trace merge: 동일 키 존재·이번 결과에 없음 → `ResolvedCandidate`.
- 수동 `Resolved` / `Waived`만 최종. 자동 종결 금지.

### 5.2 캐시 Diff (#1)

- 비교 대상: `current` vs `previous` generation 폴더.
- Pipe 변경 키: `PipeId` + sorted endpoint GUID 쌍.
- 영향 설비: 변경 Pipe에 닿는 Owner Tag 집합.
- 출력에 `fromGen`, `toGen`, `comparedAt` 필수 (#10과 동일 배지 필드).

### 5.3 단가 CSV (#5) — 미확정 스키마 초안

```text
QCode,NominalMm,UnitPrice,Currency,EffectiveFrom,Source
```

미매칭은 금액 0이 아니라 **`unpriced`** 카운트.

---

## 6. UI 배치 (사이드바)

기존 `web-portal-ui.mdc`에 맞춘 확장안:

| 그룹 | 메뉴 | 아이디어 |
|------|------|----------|
| 검수 | Pipe / 철거 / 노즐 | 기존 + #7 단선도 연동 |
| 노즐 분석 | Hitmap / Matching | 기존 |
| Digital Twin | 3D Twin | 기존 L1/L2 |
| **품질·조치** (신규) | 이슈 원장 · 변경 레이더 · 영향 범위 | #2 #1 #4 |
| 기타 | 검수 기록 · 설정 | #10 배지는 전 화면 공통 |

Ctrl+K(#8)는 사이드바 밖 **전역 오버레이**.

---

## 7. 보안·폐쇄망

| 항목 | 조치 |
|------|------|
| CDN | 금지 (기존) |
| Three | vendor 반입 후에만 Twin (#0) |
| POST | `X-PocTrace: 1` 공통 (#0/#10 부속) |
| 이슈/단가 파일 | 공유 폴더 ACL·경로 traversal 방지 (기존 PathMask 패턴) |
| 조치 패키지 | 귀책 단정 문구 금지 (#9) |

---

## 8. 사용자·현장 확인이 필요한 것

1. **#2** 이슈 상태를 공유 JSONL로 쓸지, 사용자 PC LocalAppData만 쓸지 (다중 사용자 공유 여부).
2. **#1** previous generation을 Diff에 쓰도록 Admin 보관 세대 수(`CacheKeepGenerations`) 운영 합의.
3. **#5** 단가 CSV 제공 가능 여부·컬럼·갱신 주체.
4. **#6** “동형 설비” 업무 정의.
5. **#4** 화면 명칭을 “연결 범위”로 고정할지 고객 커뮤니케이션.
6. RuleId 목록·이름 표 (이슈 키 안정성).

---

## 9. 하지 않을 것 (이 설계 범위에서)

- Vue3 / IIS 중앙 포털 / Twin 설계상태 색상 KPI (이미 비확정·비대상).
- 중심선·Elbow 실형상·GLB (Twin MVP 확정과 동일).
- AI/외부 SaaS 분석.
- 운영 DB에 이슈 테이블 자동 생성.
- “유동 차단 범위”·“확정 귀책” 표현.

---

## 10. 다음 구현 착수 단위 (설계 승인 후)

문서만 반영한 뒤, 구현은 아래 **작은 PR**로 쪼갠다.

1. **P0** 신뢰 배지(#10) + POST 헤더 공통화  
2. **P1** SVG 단선도(#7) + JS 파일 분리  
3. **P2** Ctrl+K(#8)  
4. **P3** 이슈 원장(#2) JSONL + reconcile API + Web 패널  
5. **P4** 조치 패키지(#9) · 클러스터(#3)  
6. **P5** 캐시 Diff(#1) — x2_m 파일럿  
7. **P6** Reverse 연결 범위(#4) · 단가(#5)는 CSV 확보 시

---

## 11. 미검증 명시

- 캐시 세대 간 GUID 안정성·Diff 오탐률: **미실측**
- 이슈 원장 다중 사용자 동시 기록: **미설계 세부 (file lock)**
- ReverseTrace = “영향 범위” 고객 수용 문구: **미확인**
- 단가·표준 DNA: **데이터 없음**
- 본 설계 구현체 Release/SVDI 스모크: **해당 없음 (문서만)**
