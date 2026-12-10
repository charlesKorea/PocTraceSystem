# SCS Piping Digital Twin 설계서 — 현재 코드 대비 실현 가능성

| 항목 | 내용 |
|------|------|
| 기준 | `PocTraceSystem` main · GraphCache **v17** · Web `HttpListener` `127.0.0.1:5088` |
| 원문 | ChatGPT Master Prompt (`SCS_Piping_Digital_Twin_Cursor_Master_Prompt.md`) |
| 작성일 | 2026-12-09 (Asia/Shanghai) |
| 갱신 | 2026-12-09 — §11 사용자 확정 반영 |
| 검증 | Cloud VM에서 SVDI·실 DB·MSBuild Release **미실행**. 코드·문서 대조만. |

이 문서는 설계서를 **구현하지 않고** 난이도·가능 여부·확인 필요 사항·폐쇄망 반입 패키지를 정리한다. **§11 확정 결정**이 이후 MVP 범위의 기준이다.

---

## 1. 한 줄 결론

설계서의 **POC Trace 중심 운영 포털** 방향은 현재 시스템과 맞다. 다만 설계서가 가정한 **ASP.NET Core + Vue 3 + Three.js + SQL 직조회 중심 Scene API**는 현행 **.NET Framework 4.8 + GraphCache + Web.exe(정적 HTML)** 과 스택이 다르다.

**확정 MVP:** 로컬 `PocTrace.Web.exe` + JLic · **DDW `x2_m`만** · Pipe는 **POC↔POC 직선 근사** · 장비는 **박스 placeholder** · 설계상태 색상 KPI **불필요** · IIS 중앙서버 **비대상**. Three.js는 **사전 다운로드 후 vendor 반입**으로 런타임 인터넷 불필요. Vue 3는 **필수가 아니며** MVP는 기존 HTML 스택 유지 권장(§11.2).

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

**확정 경로:** Vue·ASP.NET Core **제외**. 로컬 Web.exe + 사이드바 Twin + Scene/Trace API.

**3D:** Three.js **로컬 vendor**(§6.1) 목표. 반입 전 TraceSketch로 POC↔POC 검증 가능.

---

## 5. 확인 항목 — 답변 반영 (상세는 §11)

§5.1·§5.2 질문은 **§11에 확정/보류로 옮겼다.** 요약만 둔다.

| ID | 결과 |
|----|------|
| 5.1.1 배포 | **로컬 Web.exe + JLic** 유지. IIS 중앙 아님 |
| 5.1.2 UI | Vue 이점 있음·**MVP는 기존 HTML 권장** (§11.2) |
| 5.1.3 DB | **DDW `x2_m`만** |
| 5.1.4 형상 | **직선 근사 OK**, 중심선/Elbow 실형상 비필수 |
| 5.1.5 외형 | **박스 충분**. GLB/BIM=정밀 3D 파일/설계모델 (MVP 불사용) |
| 5.1.6 색상 KPI | **불필요** |
| 5.2.1 S5D XYZ | `ObjectInstanceLog`에 **PX, PY, PZ 존재**. 코드는 아직 Pos* 미적재 |
| 5.2.2 Pipe vertex | **미발견·회사 확인** |
| 5.2.3 Fitting 저장 | 원천에 **저장 가능**하나 MVP 미사용 |
| 5.2.4 축/손 | 용어 설명 §11.4. 값은 **미확정**(표시만) |
| 5.2.5 직경 | **내경** |
| 5.2.6 Drawing | **없는 것 같음** → MVP 제외 |
| 5.2.7 Three | **런타임 인터넷 불필요**. 사전 반입 OK (§6·§11.5) |
| 5.2.8 IIS | **현재 로컬로 충분**, 중앙 서버 어려움 |

### 5.3 좌표·AABB (보완)

**이미 코드로 확인된 것**

- `TraceSketch`: 삽입점 스케치, **배관 중심선 아님**
- S5D SQL: `PY`만 높이 필터/`PZ`로 쓰고 **`PX`/`PZ`를 `PosX`/`PosZ`에 넣지 않음** (컬럼은 DB에 있음 → 후속 S5D Twin 시 로더 확장)
- DDW: Node/POC `Pos*` mm 소수 1자리 캐시. Pipe는 길이·**내경(`diameter1`→`PipeSizeMm`)**·endpoint GUID
- SpatialCache/AABB: `docs/CACHE_SIZE_AND_BOUNDARY_STUDY_KO.md`에 **설계만**. 구현 파일 없음

**AABB란 (간단)**

- Axis-Aligned Bounding Box = 축에 평행한 **최소 직육면체 상자**로 객체를 감싼 것 (minX..maxZ 6값).
- 용도: “이 Equipment 주변 N m 안 Pipe만 고르기”, 밀집도, 나중에 Clash broad-phase.
- MVP 근사 AABB 만드는 법(DDW):
  1. Pipe: 양끝 POC `Pos*`를 잇는 선분 + 반경 `r = 내경/2`(외경 아님·근사) → 선분 AABB를 r만큼 팽창
  2. Equipment: 삽입점 + 고정 반경 placeholder 박스 (예: 수 m)
  3. 품질 플래그: `PocEnvelope` / `FallbackPoint` (정밀 메시 아님)
- **하지 말 것:** GraphCache nodes/pocs에 AABB 6값 강제로 넣어 버전 폭탄. Twin용은 **sidecar(`SpatialCache_*`) 또는 Scene API 응답 계산**이 안전.
- 정확 AABB(실제 외곽·Elbow arc)는 vertex/메시 확인(§5.2.2) 후.

---

## 6. 폐쇄망 반입·사전 다운로드

**중요:** Three.js / Vue는 **개발 PC에서 한 번 받아** `wwwroot/vendor/`(또는 빌드 dist)에 넣으면, **SVDI 런타임은 외부 인터넷이 필요 없다.** CDN `<script src="https://...">` 만 금지한다.

권장 고정 버전(도입 시 lock; 날짜에 따라 latest가 바뀌면 같은 major로 고정):

| 용도 | 패키지 | 권장 | 라이선스 |
|------|--------|------|----------|
| 3D | `three` | **0.170.0** (r170) | MIT |
| (선택) UI | `vue` | **3.5.13** 이상 고정 | MIT |

### 6.1 Three.js — MVP에 필요 시 **반입 권장**

**공식·다운로드**

| 무엇을 | 링크 |
|--------|------|
| 홈·문서 | https://threejs.org/ |
| GitHub Releases | https://github.com/mrdoob/three.js/releases |
| npm 페이지 | https://www.npmjs.com/package/three |
| **tarball 직접** (예: 0.170.0) | https://registry.npmjs.org/three/-/three-0.170.0.tgz |
| 브라우저용 빌드(참고, CDN이 아니라 **받아 저장**할 때) | 패키지 안 `build/three.module.js` · `examples/jsm/controls/OrbitControls.js` |

**인터넷 PC에서**

```bash
# 방법 A: npm이 있을 때
npm pack three@0.170.0
# → three-0.170.0.tgz 생성 후 USB 반입

# 방법 B: curl만
curl -L -o three-0.170.0.tgz https://registry.npmjs.org/three/-/three-0.170.0.tgz
```

반입 후 SVDI 위치는 **§6.6** (캐시 폴더가 아님).

HTML/JS는 **같은 origin 상대 경로**만 쓴다. GLB 안 쓰므로 Draco wasm **불필요**.

### 6.6 SVDI `X:\jHOOK`에 three.js를 넣는 방법

**넣지 말 곳**

| 경로 | 이유 |
|------|------|
| `X:\jHOOK\PocTraceData\` | GraphCache 전용. JS 넣어도 Web이 안 읽음 |
| `X:\jHOOK\DailyReport\` | Admin DailyReport용. Web Twin과 무관 |
| `D:\PocAdmin\` | Admin 전용 |

**넣을 곳 = `PocTrace.Web.exe`와 같은 폴더의 `wwwroot`**

Web은 `BaseDirectory\wwwroot`만 본다 (`PortalServer`). 공유 실행 폴더 예(현장 실제 이름은 다를 수 있음):

```text
X:\jHOOK\Apps\PocTrace\   ← PocTrace.Web.exe, Core.dll 이 있는 곳
  PocTrace.Web.exe
  PocTrace.Core.dll
  wwwroot\
    index.html
    assets\
      jcs-ui\
        ...
        vendor\
          three\          ← 여기
```

**현재 코드 제약:** `PortalServer`는 정적 파일로 `/assets/jcs-ui/`와 `/assets/fonts/`만 연다.  
그래서 three는 **`wwwroot\assets\jcs-ui\vendor\three\`** 아래에 둬야 브라우저가 받는다.  
(`wwwroot\vendor\three\`만 만들면 파일은 있어도 **404** — PortalServer 정적 경로 허용 목록에 없음.)

**인터넷 PC → 반입 후 풀기**

1. `https://registry.npmjs.org/three/-/three-0.170.0.tgz` 받기  
2. tgz 풀면 보통 `package\` 폴더가 나옴  
3. 아래만 골라 복사 (버전 폴더명에 `0.170.0` 고정 권장)

| tarball 안 원본 | SVDI에 둘 경로 |
|-----------------|----------------|
| `package\build\three.module.js` | `...\wwwroot\assets\jcs-ui\vendor\three\0.170.0\three.module.js` |
| `package\examples\jsm\controls\OrbitControls.js` | `...\wwwroot\assets\jcs-ui\vendor\three\0.170.0\OrbitControls.js` |
| `package\LICENSE` (있으면) | `...\wwwroot\assets\jcs-ui\vendor\three\0.170.0\LICENSE` |

최종 트리:

```text
wwwroot\assets\jcs-ui\vendor\three\0.170.0\
  three.module.js
  OrbitControls.js
  LICENSE
```

**브라우저에서 열리는 URL (Web.exe 실행 후)**

- `http://127.0.0.1:5088/assets/jcs-ui/vendor/three/0.170.0/three.module.js`
- `http://127.0.0.1:5088/assets/jcs-ui/vendor/three/0.170.0/OrbitControls.js`

페이지에서는 예:

```html
<script type="importmap">
{
  "imports": {
    "three": "/assets/jcs-ui/vendor/three/0.170.0/three.module.js"
  }
}
</script>
```

`OrbitControls.js`가 `from 'three'`를 쓰면 import map이 필요하거나, 컨트롤 파일 상단 import를 상대경로 `./three.module.js`로 맞춰야 한다. **CDN URL은 넣지 않는다.**

**저장소 쪽:** 가능하면 Git에 `PocTrace.Web/wwwroot/assets/jcs-ui/vendor/three/0.170.0/`을 두고 Release 배포 시 `wwwroot` 통째 복사. SVDI에만 수동 넣어도 동일.

**최소 파일:** MVP는 위 **2개 JS + LICENSE**면 충분. `three.min.js` UMD, examples 전체, docs, Draco wasm은 **넣지 않아도 됨**.

### 6.2 Vue 3 — **MVP 비권장·선택** (쓰려면 아래)

Vue를 쓰려면 보통 **Vite 빌드**가 따라온다. 운영에는 Node를 안 두고 **빌드 결과만** 넣는다.

| 무엇을 | 링크 |
|--------|------|
| Vue 문서 | https://vuejs.org/ |
| npm `vue` | https://www.npmjs.com/package/vue |
| tarball 예 | https://registry.npmjs.org/vue/-/vue-3.5.13.tgz |
| Vite | https://vitejs.dev/ · https://www.npmjs.com/package/vite |
| Vite tarball 예 | https://registry.npmjs.org/vite/-/vite-6.0.0.tgz |
| Node.js LTS 설치(개발 PC만) | https://nodejs.org/ |

```bash
npm pack vue@3.5.13
npm pack vite@6.0.0
# 실제로는 package.json + package-lock으로 한 번에 고정 후
# npm ci --offline 용으로 node_modules 캐시/tar를 통째 반입하는 편이 안전
```

스크립트 태그로만 쓸 때(번들러 없이)는 tarball 안의  
`dist/vue.global.prod.js` 를 `wwwroot/vendor/vue/`에 복사.

### 6.3 ASP.NET Core / IIS

**확정: 비대상.** Hosting Bundle 반입 **불필요**.

### 6.4 이미 오프라인

Costura NuGet, `leaflet.js`, `wwwroot` CSS/SVG/폰트.

### 6.5 라이선스

Three/Vue: MIT. xeokit/HOOPS 등 별도 SDK 금지(검토 전).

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

## 9. 구현 상태 (L1/L2 반영, 2026-12-09)

| 항목 | 상태 |
|------|------|
| L1 Trace DTO `/api/twin/trace` | 코드 반영 (Excel job 없이 TraceEngine) |
| L1 객체 상세 `/api/twin/object` | 코드 반영 |
| L1 연결 품질 (scene.quality) | 코드 반영 (미연결 POC 등) |
| L2 Scene `/api/twin/scene` | 코드 반영 (x2_m, POC↔POC, 박스) |
| L2 Spaces `/api/twin/spaces` | 코드 반영 |
| L2 Web 사이드바 Twin + Three viewer | 코드 반영 (`twin-viewer.js`) |
| Three.js 바이너리 | **저장소에 없음** — SVDI `vendor/three/0.170.0/`에 수동 반입 |
| SVDI WebGL 실기동 | **미검증** |

### 남은 후속
1. S5D `PX/PY/PZ` 캐시 적재 (MVP 이후)
2. Pipe 중심선 테이블 현장 확인
3. Three 반입 후 Scene/Trace 스모크

---

## 10. 미검증 명시

- Release 빌드·SVDI 브라우저 WebGL·실제 x2_m Scene 로딩: **미검증**
- Three.js 번들 크기·4GB VDI heap: **미측정**
- Up axis / handedness 실측: **미확정** (UI에 미검증 표기)
- Pipe 중심선 테이블: **미발견·현장 추가 확인**

---

## 11. 사용자 확정 결정 (2026-12-09 Asia/Shanghai)

### 11.1 제품 결정

| ID | 결정 |
|----|------|
| 5.1.1 | DB 직접 권한 없는 사용자는 **JLic 커스텀 라이선스(MAC)로 exe 허가**. **로컬 Web.exe 유지** |
| 5.1.2 | Vue 3 **이점은 §11.2**. MVP는 **기존 HTML/`jcs-glass` 유지** 권장. Vue는 선택 |
| 5.1.3 | 1차 = **DDW `x2_m`만** |
| 5.1.4 | 중심선·Elbow 실형상 **비필수**. **근사 MVP OK** |
| 5.1.5 | 외형 = **박스**. GLB/BIM 불사용 (용어만 §11.3) |
| 5.1.6 | 설계상태 **색상 매핑 불필요** |
| 5.2.8 | IIS 중앙 운영 **어려움·불필요**. 현재 로컬로 충분 |

### 11.2 Vue 3를 쓰면 기존 대비 좋은 점 / 안 좋은 점

**좋은 점**

- 화면 상태(선택 객체, Trace 결과, 필터)를 **컴포넌트 단위**로 나누기 쉬움
- TypeScript·단일 파일 컴포넌트로 Twin 패널이 커질 때 유지보수에 유리
- 반응형 데이터로 3D 선택 ↔ 우측 패널 동기화 코드를 줄일 수 있음

**지금 환경에서 안 좋은 점·비용**

- Vite/Node **빌드 파이프**와 오프라인 `npm` 반입이 추가됨
- 이미 있는 `index.html` + `jcs-glass` + `/api/*` 패턴을 **이중 유지**하거나 이식 비용 발생
- JLic·로컬 exe·사이드바 VOC와 충돌 없이 가려면 **이득보다 비용이 큼**

**권고:** MVP는 **vanilla JS + Three vendor**. Vue는 Twin UI가 커진 **2차**에 재평가.

### 11.3 GLB / BIM이 무엇인가 (박스면 몰라도 됨)

- **BIM:** Building Information Modeling. 설비·배관의 **설계 정보+형상**이 들어 있는 모델/DB 쪽 개념 (Revit 등).
- **GLB:** 그 형상을 웹에서 돌리기 좋은 **3D 파일 포맷**(glTF 바이너리). 메시·재질이 파일 하나에 들어감.
- **박스 placeholder:** “여기 설비가 있다”만 직육면체로 표시. **GLB/BIM 파일 불필요** — 확정된 MVP 방식.

### 11.4 Up axis / handedness (5.2.4) — 쉬운 말

- **Up axis:** 화면에서 “위”가 DB의 **Y인지 Z인지**. (건물이 서 있는 높이 축)
- **Handedness:** 왼손/오른손 좌표계. X×Y 방향이 Z와 맞는지. 축을 잘못 잡으면 배관이 **뒤집히거나 거울처럼** 보임.
- **원점:** (0,0,0)이 Fab 구석인지 설비 로컬인지.
- MVP: 값을 추측해 고정하지 말고, Scene에 `coordinateSystem: { unit: "mm", upAxis: "unverified" }` 정도로 두고, 현장 한 설비로 육안 검증 후 확정.

### 11.5 Three.js와 인터넷 (5.2.7)

- **런타임에 무조건 인터넷 필요? → 아니요.**
- CDN으로 받으면 인터넷 필요. **사전 다운로드 후 `wwwroot/vendor`에 넣으면 폐쇄망 OK.**
- 링크·명령: **§6.1**.

### 11.6 현장 잔여

| ID | 상태 |
|----|------|
| 5.2.2 Pipe vertex | 회사 확인. MVP 블로커 아님 |
| 5.2.3 Fitting 저장 가능 | 메모만. MVP 미사용 |
| 5.2.1 S5D PX/PY/PZ | DB 존재 확인. **캐시 적재는 x2_m MVP 이후** |
