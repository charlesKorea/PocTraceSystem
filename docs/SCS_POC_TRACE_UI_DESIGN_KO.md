# SCS POC Trace UI/UX 설계서

| 항목 | 내용 |
|------|------|
| 상태 | **1·2단계 코드 반영**. 3단계(Pipe ATM 미리보기 금속색)는 미구현 |
| 대상 | `PocTrace.Web` `#panel-twin` (3D Twin). Pipe ATM·철거·노즐·설정 셸은 유지 |
| 데이터 | 기존 `/api/twin/*` Scene·Trace·Health. GraphCache 포맷 불변 |
| 확인 | Cloud VM `node --check`만. **SVDI·WebGL 실기동 미검증** |

요구 원문(영문 대시보드·CAD 뷰어·Trace 재생)을 단계로 읽고, 이미 확정된 셸·근사 3D·오프라인 규칙과 맞춰 구현 순서를 고정한다. 상세 기능 한계는 `docs/DIGITAL_TWIN_CAPABILITIES_KO.md`, 형상 계약은 `docs/DIGITAL_TWIN_FEASIBILITY_KO.md` §11.

## 1. 요구를 단계로 읽은 결과

| 단계 | 원문 묶음 | 이 저장소에서의 의미 |
|------|-----------|----------------------|
| 1 | 리서치 사이트 | UX 참고만. 로고·완성 화면·에셋 복제 금지. 런타임 접속 금지 |
| 2 | Deep navy / slate / cyan, 16:9 | **Twin 작업면**의 표면색. 앱 전체 라이트 글래스 테마를 교체하지 않음 |
| 3 | 상단 프로젝트·FAB·알림, 좌트리, 중앙 3D, 우속성, 하단 이슈 | 앱 사이드바는 유지. 프로젝트=Line, FAB=x2_m 라인. 새 알림 센터를 만들지 않음 |
| 4 | 스테인리스 배관·엘보·티·밸브의 사실적 CAD | **재질 색·조명만**. 형상은 POC↔POC 직선, 내경, 설비 박스. 엘보 실형상·GLB 금지 |
| 5 | Trace 경로·분기·주황 미연결·재생 타임라인 | 기존 Journey Replay·Health를 배치·색만 정리. TraceEngine 불변 |
| 6 | 파일 트리 `wwwroot/css`, `vendor/three`, Lucide, ECharts | **서빙 경로에 맞춤**. 아래 §5. 한꺼번에 교체하지 않음 |
| 7 | 화면마다 before/after, SVDI 확인 | 구현 PR의 완료 조건. 이 문서는 그 전 단계 |

한 번에 포털 전체를 갈아끼우지 않는다. 첫 구현 화면은 **3D Twin 한 장**이다.

## 2. 현행 UI 평가

기준 파일: `PocTrace.Web/wwwroot/index.html`, `assets/jcs-ui/jcs-glass.css`, `twin-workbench.js`, `twin-viewer.js`.

### 이미 있는 것

| 요구 | 현재 |
|------|------|
| 좌측 앱 내비 | `.app-shell` 268px. 메뉴는 `data-nav`. 설정은 `#panel-settings` 한곳 |
| Twin 3열 | `#panel-twin` `.twin-workbench`: 트리+Health / `#twinCanvas` / 탭(선택·Space·Change·Spare) |
| 맞춤·재생 | `#twinFitBtn`, `#twinReplayPrev` `#twinReplayPlay` `#twinReplayNext`, `#twinBranches` |
| Orbit | `OrbitControls` (마우스). 별도 Orbit/Pan/Zoom 버튼 없음 |
| KPI | 앱 우측 `#traceKpis`는 Cache·메모리 라인·설비 요약. Twin Scene의 pipe/POC/open/issue는 숫자 칩이 아님 |
| 속성 | `#twinDetailCards` dl: ID, Type, Tag, Name, 건설코드, Utility, 내경, 길이, Geometry, Approx |
| 빈·오류·부분 | `#twinStatus`, `#twinPartialWarn`, `#twinLineGuide`, `#twinAdminGuide`, `#twinTrustBanner` |
| 아이콘 | Lucide 스타일 SVG 17개. CSS mask. 주석 버전 **0.544.0 ISC** |
| 3D | Three **0.170.0** + OrbitControls. importmap. primitive: box / sphere / cylinder / line |
| 선택색 | 선택 `0xf59e0b`, 경로 `0x22c55e`, POC `0x0ea5e9`, 설비 `0x64748b` |

### 부족한 것 (데이터는 있고 배치만 약함)

- Scene 응답의 `limits.pipeCount`, `limits.pocCount`, `health.openPocCount`, `health.issueCount`가 상단 숫자로 안 보임.
- Pipe 속성 API에 `diameterInnerMm`, `outlet1`/`outlet2`, `pos`는 있으나 화면 dl이 좌표·시작/끝 POC를 고정 행으로 안 보여 줌. **재질(material) 필드는 없음.** Utility가 배관 이름이다.
- 재생 막대가 캔버스 아래 한 칼럼이라 16:9에서 타임라인이 약함.
- 트리 검색·표시 토글·Isolate·연결선 토글 없음.
- 단면·치수는 축이 `unverified`라 만들면 틀린 길이가 된다.

### 유지 (요구와 충돌해도 유지)

- 좌측 사이드바가 셸. 상단 탭으로 검수 메뉴를 나누지 않음 (`.cursor/rules/web-portal-ui.mdc`).
- Pipe 검수는 ATM 단계. Twin 대시보드와 한 화면에 섞지 않음.
- 설계상태 색 KPI 금지. Health는 Readiness(연결·데이터)만.
- Admin + `x2_m`만 Twin.
- 한·중 `data-i18n`. 자리표시 영문 라벨을 운영 문구로 쓰지 않음.
- 브랜드 마크(`brand/mark.*`)는 셸에 유지. Twin 작업면에 Siemens/Bentley/AVEVA 로고를 넣지 않음.

## 3. 참고 → 기능 매핑

사이트는 패턴 이름만 가져온다. 치수·아이콘·스크린샷을 복사하지 않는다.

| 참고 | 가져올 패턴 | 구현 위치 | 가져오지 않음 |
|------|-------------|-----------|----------------|
| AVEVA / Bentley iTwin / Autodesk Viewer | 모델 트리, 중앙 뷰, 우측 속성, Fit, 선택 강조 | `#panel-twin` | 로고, 리본 전체, BIM 메시, 클라우드 뷰어 SDK |
| Carbon / Fluent 2 | 8px 간격, 12–14px 본문, 포커스 링, 경고색은 상태만 | `#panel-twin` 토큰 | IBM 블루, Fluent 브랜드 색, 그들의 컴포넌트 CSS |
| SCADA 대시보드 레퍼런스 | 숫자 4개, 경고는 주황/적색 소수 | Twin KPI 줄 | 네온, 가짜 실시간 차트, 대형 장식 |
| three.js examples | 이미 쓰는 OrbitControls. 클리핑은 후속 | `twin-viewer.js` | CDN `<script>`, examples 페이지 통째 복제 |
| Mobbin / Behance / Figma Community / Dribbble | 밀도·여백 감만 | 없음 (파일 없음) | 이미지 다운로드, 상용 UI 키트 |

ECharts는 이 설계의 1차에 넣지 않는다. Health·KPI는 기존 숫자와 목록으로 충분하다. 차트가 필요해지면 Apache ECharts **단일 버전**을 `assets/jcs-ui/vendor/echarts/<ver>/`에 두고 라이선스를 §11에 추가한다.

## 4. 화면 레이아웃

목표 창 1920×1080, 16:9. 고정 픽셀로 잠그지 않는다. 사이드바 268px를 뺀 본문이 줄어들면 트리·속성은 스크롤, 캔버스는 `min-height`를 유지한다.

```
앱 셸 (기존, 변경 없음)
┌ 268px 내비 ┬ 본문 ─────────────────────────────────────────┐
│ Pipe 검수   │  Twin만 아래 작업면. 다른 메뉴는 현행 유지      │
│ …           │                                                │
│ 3D Twin     │                                                │
│ 설정        │                                                │
└─────────────┴────────────────────────────────────────────────┘

#panel-twin 작업면 (1차 구현 대상)
┌ Line·Tag·Scene·Trace·축·Fit · trust · 부분표시 경고 ────────┐
├ Pipes | POC | Open POC | Issues   (기존 JSON 필드만)         ┤
├ 트리 280 ┬ 뷰포트 + 툴바 ─────────────────┬ 속성 320 ┤
│ 검색     │ Orbit Pan Zoom Fit              │ ID       │
│ 설비     │ 캔버스 #twinCanvas              │ 내경     │
│  POC     │ 강철색 직선·박스·구             │ Utility  │
│  Pipe    │ 경로=cyan, 미연결=주황          │ 좌표     │
│ Health는 │                                 │ 시작 POC │
│ 이 열    │                                 │ 끝 POC   │
│ 아래로   │                                 │ 상태     │
├ 타임라인: Branch · ◀ ▶ 다음 · step ─────────────────────────┤
└──────────────────────────────────────────────────────────────┘
```

KPI 문구 (새 API 없음):

| 카드 | 값 | 없을 때 |
|------|----|---------|
| Pipes | `limits.pipeCount` | `—` |
| POC | `limits.pocCount` | `—` |
| Open POC | `health.openPocCount` | `0` |
| Issues | `health.issueCount` | `0` |

`connected POC`라는 새 서버 집계는 만들지 않는다. 카드 이름은 **POC**(씬에 올라온 수)와 **Open POC**(미연결)로 둔다. 부분 씬이면 Pipes 카드에 기존 `#twinPartialWarn`와 같은 짧은 힌트.

우측 속성 (선택 타입이 PIPE일 때, 있는 필드만):

| 행 | 필드 |
|----|------|
| ID | `sourceId` |
| Utility | `utility` (재질 행을 만들지 않음) |
| 내경 mm | `diameterInnerMm` |
| 길이 | `length` |
| 시작 POC | `outlet1` |
| 끝 POC | `outlet2` |
| 좌표 | 형상 `x1,y1,z1` → `x2,y2,z2` (mm, unverified 배지) |
| 설계/검수 | `geometryQuality` + Health 코드. 설계완료율 색 없음 |

Trace 모드: 좌측은 시작 Tag·`#twinBranches` 트리, 우측은 `branchCount`·pipe 수·open POC·Health 요약, 하단은 같은 재생 버튼. 버튼 id는 유지한다.

3D 툴바:

| 버튼 | 1차 | 이유 |
|------|-----|------|
| Orbit / Pan / Zoom | 모드 표시 + 기존 마우스 | OrbitControls가 이미 수행 |
| Fit All | `#twinFitBtn` 유지 | 구현됨 |
| Show Connections | 점선 스텁·POC 구 표시 토글 | 클라이언트 visibility |
| Isolate | 선택 메시와 양끝 POC만 남김 | 클라이언트 visibility. 데이터 삭제 아님 |
| Section / Measure | **보류** | `coordinateSystem.trust = unverified`. 길이를 단정하면 안 됨 |

뷰포트 배경 `#101C2C`. 배관 기본색은 슬레이트 금속(`#8B98A8` 근처), 선택·경로는 cyan `#3DB7E8`, 미연결·Open POC는 `#E08A2C`, error Health는 `#D4534A`. 녹색 경로(`0x22c55e`)는 cyan으로 바꾼다. 설비는 박스, POC는 구, 배관은 실린더(직선). 엘보·티·밸브 메시는 추가하지 않는다.

## 5. 파일 위치 (요구 트리 → 실제 서빙)

`PortalServer`는 `/assets/jcs-ui/**`(css, js, svg, png, ico, woff)와 `/assets/fonts/*.woff2`만 연다. `wwwroot/css`, `wwwroot/vendor`, `wwwroot/js`는 **404**가 된다. 요구 트리는 역할을 나눈 초안이고, 경로는 아래로 둔다.

| 요구 경로 | 실제 |
|-----------|------|
| `wwwroot/vendor/three` | `wwwroot/assets/jcs-ui/vendor/three/0.170.0/` (유지) |
| `wwwroot/css/jcs-glass.css` | `wwwroot/assets/jcs-ui/jcs-glass.css` (유지·증분) |
| `design-tokens.css`, `components.css` | 구현 시 `assets/jcs-ui/`에 두고 `index.html`에 `link`. 1차는 `jcs-glass.css`의 `#panel-twin` 블록만으로도 됨 |
| `wwwroot/js/viewer` | `twin-viewer.js`, `twin-workbench.js` 유지. 폴더 이동은 import 경로만 깨짐 |
| `icons/equipment.svg` 등 | 필요할 때만 `assets/jcs-ui/icons/`. 기존 Lucide stroke SVG와 같은 패밀리. Tabler 혼용 금지 |
| `wwwroot/assets/fonts` | CSS가 Pretendard·MiSans woff2를 가리킴. **저장소에 폰트 파일 없음.** 없으면 Segoe UI / Malgun Gothic. 새 웹폰트 반입 금지 |
| `PocTrace.Web/docs/*.md` | 설계 문서는 저장소 `docs/` (이 파일). exe가 문서를 서빙하지 않음 |

## 6. CSS 토큰 (미적용 초안)

전역 `:root`의 글래스 토큰(`--bg`, `--primary` 틸)은 그대로 둔다. Twin 작업면에만 아래를 씌운다. 구현 전 파일이 아니며, 1차 PR에서 `#panel-twin`에 붙인다.

```css
#panel-twin {
  --eng-bg: #101C2C;
  --eng-slate: #1B2838;
  --eng-slate-2: #243244;
  --eng-line: rgba(186, 204, 224, 0.16);
  --eng-text: #E7EEF6;
  --eng-muted: #93A4B8;
  --eng-cyan: #3DB7E8;
  --eng-cyan-dim: rgba(61, 183, 232, 0.16);
  --eng-warn: #E08A2C;
  --eng-danger: #D4534A;
  --eng-ok: #3D9A78;
  --eng-radius: 8px;
  --eng-gap: 8px;
  --eng-title: 13px;
  --eng-data: 12px;
  --eng-kpi: 22px;
}
```

간격은 8px 그리드. 칸 안 패딩 8–12px. 모서리 8px (셸의 22px 알약형과 구분). 데이터 숫자는 `font-variant-numeric: tabular-nums`. 포커스는 기존 `:focus-visible`. 장식용 그라데이션·블러는 Twin 작업면에 추가하지 않는다.

타이포: 기존 `--font` (Pretendard → Segoe UI Variable → Segoe UI → Malgun Gothic), 중문은 `--font-zh`.

## 7. 컴포넌트 인벤토리

새 프레임워크 없음. 기존 id를 유지하고 래퍼만 더한다.

| 컴포넌트 | 기존 id / 클래스 | 1차에서 |
|----------|------------------|---------|
| 앱 사이드바 | `#appSidebar`, `[data-nav]` | 변경 없음. `history.html`도 맞춤 유지 |
| Line·Cache | `#db`, `#loadCacheBtn`, `.cache-mount[data-cache-for=twin]` | Twin 툴바 왼쪽. 전역 바로 옮기지 않음 |
| Trust | `#twinTrustBanner` | 툴바 오른쪽. 문구 유지 |
| KPI 줄 | 없음 | `#twinKpiPipes` `#twinKpiPocs` `#twinKpiOpen` `#twinKpiIssues` 신설 |
| 트리 | `#twinTree` | 상단에 `#twinTreeFilter` (클라이언트 필터). 그룹 접기는 2차 |
| Health | `#twinHealthList` `#twinHealthSummary` | 좌측 하단 유지. 색만 토큰 |
| 뷰포트 | `#twinCanvas` | 배경·재질색. 툴바 `#twinViewTools` |
| 재생 | `#twinBranches` `#twinReplayPrev` `#twinReplayPlay` `#twinReplayNext` `#twinReplayLabel` | 하단 전폭 |
| 속성 | `#twinDetailCards` | PIPE/POC/EQUIPMENT 행 추가. 탭 id 유지 |
| 상태 | `#twinStatus` `#twinPartialWarn` `#twinLineGuide` `#twinAdminGuide` | 문구·위치 유지 |
| 아이콘 | `--ico-*` | 1차는 기존 route, cpu, search, play, circle-alert, circle-check, layers, crosshair |

표시 토글(Isolate, Connections)은 `twin-viewer.js`에 `setVisibility` 한 함수로 두고, 씬을 다시 받지 않는다.

## 8. 상태

| 상태 | 지금 | 설계 |
|------|------|------|
| 로딩 | `#twinStatus` 문장 | 같은 요소. 스피너는 기존 `loader.svg` |
| 빈 트리 | `—` | Scene 전: 한 줄 힌트. 가짜 설비 이름 금지 |
| 권한·라인 | guide 두 줄 | 작업면 대신 가이드. KPI는 `—` |
| 부분 씬 | `#twinPartialWarn` | Pipes KPI와 같이 노출 |
| 좌표 미검증 | trust 배너 | 치수·단면 버튼을 숨김(disabled + 이유 한 줄) |
| API 오류 | status 텍스트 | 토스트를 새로 만들지 않음 |
| 미연결 | Health `open-poc`, 점선 스텁 | 주황. 배관 색으로 설계상태를 칠하지 않음 |

단축키는 2차. 캔버스에 포커스가 있을 때만 `F` = Fit, `[` `]` = 이전/다음. 입력 칸에서는 동작하지 않음.

## 9. 구현 단계와 영향 파일

각 단계는 별도 PR. 이전 단계 화면이 깨지면 다음으로 가지 않는다. SVDI에서 해당 화면을 열기 전에는 완료라고 적지 않는다.

| 단계 | 화면 | 파일 | 하지 않음 |
|------|------|------|-----------|
| 0 | 이 설계 | `docs/SCS_POC_TRACE_UI_DESIGN_KO.md`, 색인, 규칙 한 줄 | HTML/CSS/JS |
| 1 | Twin 밀도·토큰·KPI·속성 행·경로 cyan | **반영** — `#panel-twin`, `jcs-glass.css`, `twin-workbench.js`, `twin-viewer.js` | 다른 패널, `history.html`, C# API |
| 2 | 하단 타임라인, 트리 필터, Isolate, Show Connections | **반영** — 같은 4파일. Section/Measure는 disabled | Section/Measure 동작 |
| 3 | Pipe ATM 미리보기 캔버스에 같은 금속색 | 미구현 | Twin과 ATM을 한 화면으로 합치지 않음 |

`TwinSceneBuilder.cs`, `PortalServer.cs`, GraphCache, TraceEngine은 1–2단계에서 수정하지 않는다. 속성 행은 이미 내려가는 JSON으로 그린다.

## 10. 검증 (구현 PR에서)

이 문서 PR은 화면이 없으므로 브라우저 검증 대상이 아니다.

구현 PR마다:

1. `index.html`에 남은 id(`twinCanvas`, `twinFitBtn`, `twinReplayPlay`, `twinDetailCards`, `loadCacheBtn`, `data-nav`)가 있는지.
2. 다른 메뉴(Pipe, 설정, history 링크) 마크업을 diff에 넣지 않았는지.
3. 네트워크 없이 `/assets/jcs-ui/...`만 참조하는지. `https://` 추가가 없는지.
4. SVDI: Admin, x2_m Cache, Scene, 객체 선택, Trace 재생, Open POC Locate. 축은 unverified로 남는지.
5. 하지 못한 실기동은 PR 본문에 그대로 적는다.

## 11. 제3자 라이선스 (현재 트리)

| 구성 | 버전 | 라이선스 | 위치 |
|------|------|----------|------|
| three.js + OrbitControls | 0.170.0 | MIT. Copyright © 2010-2024 three.js authors | `wwwroot/assets/jcs-ui/vendor/three/0.170.0/LICENSE` |
| 아이콘 SVG | CSS 주석 Lucide 0.544.0 | ISC (아이콘 폴더에 LICENSE 파일은 없음) | `wwwroot/assets/jcs-ui/icons/*.svg` |
| ECharts | 미도입 | — | 넣기 전에 NOTICE 추가 |
| Pretendard / MiSans | CSS만 참조, 파일 없음 | 반입 시 각 라이선스 파일을 `assets/fonts/`에 둘 것 | — |

새 아이콘을 추가하는 PR은 Lucide 동일 버전(또는 그때 고정한 한 버전)의 SVG만 넣고, ISC 고지 파일을 `wwwroot/assets/jcs-ui/icons/LICENSE`에 둔다. 아이콘 패밀리를 두 개 쓰지 않는다.
