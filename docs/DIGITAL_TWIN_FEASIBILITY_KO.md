# SCS Piping Digital Twin 설계서 — 현재 코드 대비 실현 가능성

| 항목 | 내용 |
|------|------|
| 기준 | `PocTraceSystem` main · GraphCache **v17** · Web `HttpListener` `127.0.0.1:5088` |
| 원문 | ChatGPT Master Prompt (`SCS_Piping_Digital_Twin_Cursor_Master_Prompt.md`) |
| 작성일 | 2026-12-09 (Asia/Shanghai) |
| 검증 | Cloud VM에서 SVDI·실 DB·MSBuild Release **미실행**. 코드·문서 대조만. |

이 문서는 설계서를 **구현하지 않고** 난이도·가능 여부·확인 필요 사항·폐쇄망 반입 패키지를 정리한다.

---

## 1. 한 줄 결론

설계서의 **POC Trace 중심 운영 포털** 방향은 현재 시스템과 맞다. 다만 설계서가 가정한 **ASP.NET Core + Vue 3 + Three.js + SQL 직조회 중심 Scene API**는 현행 **.NET Framework 4.8 + GraphCache + Web.exe(정적 HTML)** 과 스택이 다르다.

**지금 캐시만으로 가능한 3D**는 DDW의 **설비·POC 삽입점(XYZ) + 직경/길이**로 Pipe를 **POC↔POC 직선(또는 TraceSketch식 스케치)** 으로 그리는 수준이다. **배관 중심선 vertex / Fitting 실형상 / 장비 GLB / S5D 전면 XYZ**는 코드에 없거나 로더가 비어 있어, 사용자·DB 확인 전에는 MVP를 “실형상 Digital Twin”으로 약속하면 안 된다.

---

## 2. 설계서 가정 vs 현재 저장소

| 설계서 가정 | 현재 코드 사실 | 영향 |
|-------------|----------------|------|
| WinForms + .NET 4.8 가능 | **전부 .NET Framework 4.8** (Core/Admin/UI/Web/Demolition/Nozzle). UI는 **WPF Viewer** | WinForms 마이그레이션 전제 폐기 |
| ASP.NET Core Web API | **PocTrace.Web** = `HttpListener` 로컬 포털, Costura exe | Core API 신규 프로젝트는 **별 프로세스·별 TF** 결정 필요 |
| Vue 3 + Vite | **vanilla HTML/JS** + `jcs-glass.css`, CDN 없음 | Vue 도입 = 빌드 파이프·오프라인 npm 신규 |
| Three.js Viewer | **없음**. `TraceSketch` canvas/PNG “삽입점 스케치” (중심선 아님). Spare는 Leaflet·canvas | Three.js는 **신규 벤더링** |
| SQL을 Scene 소스로 직조회 | Web/UI는 **GraphCache 읽기 전용**. Admin만 DB→캐시 | Scene은 **캐시 우선**이 운영과 일치 |
| Pipe centerline XYZ | `PipeData`: Outlet·Length·`PipeSizeMm`. **vertex 배열 없음** | 직선=POC 양끝 근사만 즉시 가능 |
| Equipment/POC 좌표 | **DDW**: `NodeInfo.Pos*` v14, `PocData.Pos*` v15. **S5D**: SQL이 XYZ 미조회(PY→`PZ`만) | Twin MVP는 **DDW(x2_m) 우선** |
| ConnectionPointInstanceLog / PipeLog | S5D에 존재·사용. DDW는 `TB_*` | 설계서 테이블명은 **S5D 쪽**; 스키마 혼동 주의 |
| 900만 건 메모리 적재 금지 | GraphCache 세대 스냅샷 + 장비 단위 Trace. SpatialCache는 **설계만** | 설계서 성능 원칙과 대체로 일치 |
| 폐쇄망·CDN 금지 | Web README·VOC가 CDN/Three 금지·로컬 asset 명시 | Three 도입 시에도 **로컬 vendor 필수** |

### 재사용 가능한 핵심 (새로 만들지 말 것)

- `TraceEngine` / Trace 규칙 / GraphCache 로더
- Web `POST /api/traces`, 검수 이력, Spare Hitmap/Matching
- DDW 좌표·직경·길이 캐시 필드
- `TraceSketch`의 좌표→선분 근사 아이디어 (품질 한계 명시)

### 중복 구현 금지

- Web 전용 Trace 엔진 재작성
- GraphCache와 별도 전량 JSON/SQLite 상주
- 운영 DB DDL 자동 적용

---

## 3. 난이도 분류 (쉬움 → 어려움)

난이도는 **현재 코드·데이터로 착수 가능한 정도**다. 일정(일/주)이 아니라 침습성·데이터 의존·위험이다.

### L1 — 쉬움 (문서·계약·얇은 API, 데이터 신규 거의 없음)

| # | 항목 | 가능 | 근거 / 비고 |
|---|------|------|-------------|
| L1-1 | repository-audit / data-mapping / assumptions 문서 | ✅ | Phase 0. 본 문서가 초안 역할 |
| L1-2 | 기존 Trace 결과 → branch/edge JSON DTO 어댑터 | ✅ | `TraceEngine` 출력 래핑. Web `/api/traces` 확장 |
| L1-3 | 객체 상세(캐시 Node/POC/Pipe 필드) API | ✅ | GraphCache 조회만 |
| L1-4 | 연결 품질 목록(미연결 POC, 한쪽 endpoint 등) | ✅~△ | Trace/캐시 판정 재사용. “신규 품질규칙”은 이름 분리 |
| L1-5 | 상태→색상 Theme 설정 파일 골격 | △ | **설계/검수 상태 컬럼 출처 확인 전** 색만 준비 |
| L1-6 | 오프라인 의존성·라이선스 목록 초안 | ✅ | NuGet 고정 + (도입 시) npm lock |
| L1-7 | Trace 회귀 fixture 골격(합성) | ✅ | 실 DB 없이도 구조 가능 |

### L2 — 보통 (기존 Web.exe 확장 또는 캐시 기반 Scene)

| # | 항목 | 가능 | 근거 / 비고 |
|---|------|------|-------------|
| L2-1 | Equipment 주변 Scene DTO (POC 좌표·Pipe 양끝 GUID·직경) | ✅ DDW | v15+ 캐시 필수. S5D는 좌표 공백 |
| L2-2 | Zone/Space 네비 (`spaces.bin` / TB_SPACE) | ✅ DDW | 이미 Spare·캐시에 사용 |
| L2-3 | **기존 Web 사이드바에 Twin 메뉴** + vanilla JS Viewer | ✅ 권장 경로 | `web-portal-ui.mdc` 유지, Vue 없이도 MVP |
| L2-4 | Three.js: 직선 Pipe(Cylinder/Tube) + Raycaster 선택 | ✅ | POC↔POC + `PipeSizeMm`. placeholder 장비 박스 명시 |
| L2-5 | Trace 결과 3D Highlight / 패널 동기화 | ✅ | L1-2 + Mesh `userData.sourceId` |
| L2-6 | KPI: Trace·이력 기반 건수 | △ | “설계 완료율”은 DB 상태값 없으면 N/A |
| L2-7 | Coordinate metadata 설정(단위 mm 가정 표시) | △ | **축·원점 미검증** → UI에 “미검증” 표시 |

### L3 — 어려움 (스택 분기·캐시/포맷·형상 데이터)

| # | 항목 | 가능 | 근거 / 비고 |
|---|------|------|-------------|
| L3-1 | 별도 **ASP.NET Core** API + IIS Hosting Bundle | △ 정책 | .NET 4.8 Core.dll 재사용 불가에 가깝다. 어댑터 프로세스 또는 동등성 테스트 복제. **SVDI 승인 필요** |
| L3-2 | **Vue 3 + Vite** 전면 UI | △ | 가능하나 현 Web UX·오프라인 빌드 비용↑. 필수는 아님 |
| L3-3 | S5D GraphCache에 Node/POC XYZ 적재 | △~❌ | SQL에 PX/PY 등 **미사용**. 원천 컬럼·단위 확인 후 로더·캐시 버전↑ (**고위험**) |
| L3-4 | Pipe **중심선 multi-vertex** / Elbow·Tee 실bend | ❌→△ | 현재 모델·쿼리 없음. DB/5D export 존재 여부 **확인 필수** |
| L3-5 | SpatialCache + AABB/BVH 파일럿 | △ | 설계 문서만 있음. DDW POC envelope로 근사 가능, 정확 AABB는 추가 원천 |
| L3-6 | Equipment **실메시/GLB** + manifest 매핑 | ❌→△ | 저장소에 GLB/솔리드 파이프라인 없음. BIM/외부 export 정책 필요 |
| L3-7 | 사전생성 GLB 타일·버전 관리 | ❌ 후순위 | 측정 근거 후. 폐쇄망 asset 배포 추가 |

### L4 — 매우 어려움 / 후속 Digital Twin (MVP 밖)

| # | 항목 | 가능 | 근거 / 비고 |
|---|------|------|-------------|
| L4-1 | 설계 변경 이력·모델 버전 diff | △ | DDW `TB_VERSIONS` 등은 있으나 “과거 3D 복원” ≠ 작업자 스탬프 |
| L4-2 | 3D Clash Detection | ❌ 단기 | 외경·보온·실메시·검증된 좌표계 선행 |
| L4-3 | 2D Drawing / P&ID 링크 | △ | Drawing ID 필드 존재 여부 미확인 |
| L4-4 | Fab 전체 900만 객체 동시 WebGL | ❌ | 설계서도 금지. Equipment/Zone 범위만 |
| L4-5 | SignalR 실시간 | 보류 | 요구 확인 전 비도입 (설계서와 동일) |

---

## 4. 권장 구현 경로 (현실적 MVP)

설계서 Phase를 **현 스택에 맞게 재해석**한다.

```text
A. 문서·가정 고정 (L1)
B. GraphCache Scene API를 기존 PocTrace.Web에 추가 (L2-1)
C. wwwroot Twin 뷰: Three.js vendor 또는 TraceSketch 고도화 (L2-3~5)
D. TraceEngine 어댑터 + 3D highlight (L2-5)
E. (선택) SpatialCache 파일럿 · S5D 좌표 조사 (L3)
F. ASP.NET Core / Vue / GLB 는 운영·형상 원천 확정 후 (L3~L4)
```

**기본 추천:** 설계서의 Vue+ASP.NET Core를 **1차 MVP 필수로 두지 않는다.**  
이유: 이미 폐쇄망용 Web.exe·사이드바·Trace/Spare API가 동작한다. Twin은 사이드바 메뉴 + Scene/Trace API 확장으로 넣는 편이 회귀·배포 위험이 낮다.

**3D 엔진 선택:**

| 옵션 | 장점 | 단점 |
|------|------|------|
| A. Three.js 로컬 vendor | 설계서와 정합, 선택/하이라이트 풍부 | npm 반입, SVDI GPU/WebGL, 번들 크기 |
| B. TraceSketch canvas 확장 | 이미 오프라인, CDN 불필요 | “실배관” 품질 한계, Digital Twin 기대치 관리 |

MVP는 **A를 목표**로 하되, Three 반입 전 **B로 POC↔POC 검증**도 가능하다.

---

## 5. 사용자(또는 현장) 확인이 필요한 항목

구현 전 **나(에이전트)에게 확답이 필요한 것**과 **현장에서만 확인 가능한 것**을 나눈다.

### 5.1 제품·아키텍처 결정 (사용자 확인)

1. **배포 형태:** 계속 `PocTrace.Web.exe` 로컬(127.0.0.1)인가, IIS 중앙 포털인가?
2. **UI 스택:** 기존 `jcs-glass` 유지 vs Vue 3 신규?
3. **1차 대상 DB:** DDW `x2_m`만으로 Twin MVP를 시작하는가? (코드상 권장)
4. **3D 품질 정의:** POC 연결 직선 근사로 MVP OK인가, 중심선·Elbow 실형상 필수인가?
5. **장비 외형:** placeholder 박스 허용인가, GLB/BIM 필수인가?
6. **설계 상태 색상:** 원천 컬럼/코드표가 있는가? 없으면 KPI는 Trace·검수 이력만?

### 5.2 현장 DB·좌표 확인 (SVDI/SSMS)

1. S5D `ObjectInstanceLog` / POC에 **실제 XYZ 컬럼** 이름·단위·채움 비율
2. DDW `TB_PIPEINSTANCES` 외에 **중심선·vertex·transform** 테이블 존재 여부
3. Fitting(Elbow/Tee) bend radius·angle 저장 여부
4. Up axis (Y vs Z), handedness, 원점 (Fab 로컬 vs 세계좌표)
5. `diameter1`이 내경/외경/공칭 중 무엇인지
6. Drawing/P&ID 연계 키 존재 여부
7. SVDI 브라우저 WebGL·메모리(4~8GB)에서 Three.js 허용 여부
8. IIS / .NET Hosting Bundle 설치·보안 승인 가능 여부

### 5.3 코드로 이미 확인된 좌표 한계

- `TraceSketch` 주석: **삽입점 스케치, 배관 중심선 아님**
- S5D `GetSelectNodes`/`GetSelectPocs`: **PosX/Y/Z SELECT 없음**
- `CACHE_SIZE_AND_BOUNDARY_STUDY_KO.md`: S5D 캐시만으로 정확 Pipe AABB 불가
- DDW POC/Node 좌표는 **mm·소수 1자리**로 캐시 (단위는 문서 가정, 축은 미검증)

---

## 6. 폐쇄망 반입·사전 다운로드가 필요한 것

런타임 CDN 금지. **인터넷 되는 PC에서 받아 USB/승인 반입**할 목록이다.

### 6.1 Three.js 경로를 택할 경우 (필수 후보)

| 패키지 / 파일 | 용도 | 비고 |
|---------------|------|------|
| `three` (버전 고정, MIT) | WebGL 엔진 | `package-lock` + `node_modules` 오프라인 또는 `vendor/three.min.js` + addons |
| `three/addons` OrbitControls 등 | 카메라 | CDN import 금지, **같은 버전**의 jsm 동봉 |
| (선택) `draco_decoder.wasm` / gltf-transform | 압축 GLB | GLB 도입 시에만 |
| 로컬 폰트·아이콘 | UI | 이미 `wwwroot/assets` 패턴 있음. Google Fonts 금지 |

빌드 도구(개발 PC): Node.js LTS 설치 미디어, `npm` cache tar, Vite(Vue 선택 시).

### 6.2 Vue 3 경로를 택할 경우 추가

| 패키지 | 용도 |
|--------|------|
| `vue`, `vue-router`, `pinia`(선택) | UI |
| `vite`, `typescript`, `@vitejs/plugin-vue` | 빌드 |
| 관련 lockfile 전체 | 운영 서버에서 `npm install` 금지 → **dist만 반입** |

운영 SVDI에는 **빌드 결과 `dist/` + vendor**만 두고, Node는 개발/CI PC에만 둔다.

### 6.3 ASP.NET Core 경로를 택할 경우 추가

| 항목 | 용도 |
|------|------|
| .NET (LTS) **Hosting Bundle** 오프라인 설치파일 | IIS |
| 해당 TF용 NuGet 패키지 폴더 / `nuget.exe` offline | restore 없이 publish 산출물만 반입 권장 |
| 내부 TLS 인증서 절차 | HTTPS |

**.NET 4.8 Web.exe만 확장하면** Hosting Bundle은 MVP에 불필요.

### 6.4 현재 이미 오프라인인 것 (재반입 불필요에 가깝음)

- Costura로 exe에 넣는 NuGet: Dapper, Serilog, EPPlus, Newtonsoft, JLic 등
- `leaflet.js` 로컬 복사 (Templates)
- `wwwroot` CSS/SVG/폰트

### 6.5 라이선스 주의 (설계서와 동일)

- Three.js: MIT → 사내 사용 용이, 고지 권장
- **xeokit / HOOPS 등**: 상용·AGPL 검토 없이 채택 금지
- EPPlus 등 기존 NuGet 라이선스 유지

---

## 7. 설계서 Phase 매핑

| 설계서 Phase | 현재 기준 해석 | 즉시 착수? |
|--------------|----------------|------------|
| 0 Baseline audit | 본 문서 + 추후 `repository-audit.md` 보강 | ✅ |
| 1 Architecture & data contract | DDW 좌표 계약 고정, S5D는 open question | ✅ 문서 |
| 2 Minimal Web/API | **기존 Web에 Scene API** 우선. ASP.NET Core는 결정 후 | ✅ 조건부 |
| 3 3D Viewer MVP | Three vendor 또는 TraceSketch. **직선 Pipe** | ✅ 조건부 (반입·좌표) |
| 4 POC Trace 통합 | TraceEngine 어댑터 — **가장 안전·가치 큼** | ✅ |
| 5 Monitoring | 검수 이력·오류 KPI. 설계상태 히트맵은 컬럼 확인 후 | △ |
| 6 SVDI packaging | 현 Web 배포 문서 확장 + Three vendor 해시 | ✅ |

---

## 8. 위험·금지 (현행 인계서와 합치)

- GraphCache **manifest/section 버전** 상향은 고위험. Twin용 필드는 가능하면 **sidecar(Spatial/Scene)** 검토
- Pipe-owner POC 제거·dynprops dedup은 Trace 동등성 검증 전 금지
- 운영 DB 쓰기·자동 마이그레이션 금지
- 좌표 미확인 상태에서 임의 XYZ 생성 금지 (설계서 원칙 유지)

---

## 9. 다음 권장 작업 (우선 5)

1. **사용자 확인:** MVP=DDW+POC직선+기존 Web.exe 여부 (본 문서 §5.1)
2. **Scene DTO 초안**을 GraphCache 필드만으로 문서화 (`data-mapping` Twin절)
3. **Three.js 버전 고정 + vendor 반입 절차** 초안 (`offline-dependencies`) — 도입 결정 시
4. **`POST/GET` Trace DTO**를 branch/edge 포함형으로 확장 설계 (엔진 재작성 없음)
5. 현장 SSMS: S5D XYZ·Pipe vertex·상태코드 **확인 SQL만** 작성 (실행은 현장)

---

## 10. 미검증 명시

- Release 빌드·SVDI 브라우저 WebGL·실제 x2_m Scene 로딩: **미검증**
- Three.js 번들 크기·4GB VDI heap: **미측정**
- 설계서의 ConnectionPointInstanceLog 컬럼 의미가 S5D와 1:1인지는 코드상 사용 중이나, Digital Twin용 추가 geometry 컬럼은 **미탐색(실DB)**
