# Pipe Web UI/UX 재설계 제안 적합성 검토

| 항목 | 내용 |
|------|------|
| 작성 | 2026-12-10 |
| 성격 | 검토·방향 확정 → **2026-12-10 Pipe ATM 위저드 1차 구현** |
| 관점 | 애플 수석 디자이너 원칙(Clarity / Deference / Depth) + ATM·키오스크형 업무앱 |
| 대상 | 주로 **Pipe 검수** (`#panel-trace`). 철거·노즐·Spare·Twin은 2차 |
| 기준 코드 | `PocTrace.Web/wwwroot/index.html`, `jcs-glass.css`, `PortalService.cs` |
| 제약 | `.cursor/rules/web-portal-ui.mdc`, `digital-twin-mvp.mdc`, 로컬 `127.0.0.1:5088` |

## 0. 한 줄 결론

제안 **2·3·4·6·7은 방향이 맞고**, **1은 “공백 최소화”만 수정**, **5는 “설계상태” 표현과 Twin 범위를 좁혀 채택**한다.  
Pipe 검수는 **한 화면에 모두 펼친 대시보드가 아니라 ATM형 단계 위저드**로 가는 것이 현 복잡도 통증에 가장 잘 맞는다.

## 1. 현 상태 (통증)

```
사이드바(유지)
└─ Pipe 검수 main
   ├─ Cache 카드 + 선형 progress
   ├─ Option 체크 3개
   ├─ 단건 Tag 카드 | 배치 Tag 카드  (grid-2 동시 노출)
   ├─ jobCard 원형 링 (Trace 시)
   └─ resultCard 넓은 표 + Excel/HTML/ZIP 링크
```

| 통증 | 사실 |
|------|------|
| 정보 과밀 | Cache·Option·단건·배치·진행·결과가 한 패널에 공존 |
| 모드 이중성 | 단건 Trace / 배치 Trace 버튼·카드가 분리 |
| Progress 이중 | Cache는 선형 바, Trace는 원형 링 — 둘 다 존재 |
| 결과 표 과다 | Line·EQ·Result·Issues·Ep·Pocs·BreakDown·BOM·Length·Date·Worker·Company |
| 다운로드 | 브라우저 첨부만. 경로 선택·Open Folder UI 없음 (`outputDirectory`는 job JSON에만) |
| 뒤로가기 | job **취소**는 있음. 단계 **이전** 네비는 없음 |
| i18n | `I18N.ko` / `I18N.zh` + `data-i18n` — 유지 필수 |

## 2. 제안별 적합성 판정

범례: **채택** / **수정 채택** / **부분 채택** / **보류**

### 1) 큰 컴포넌트·큰 텍스트 · 공백 최소화 · 한·중

| 판정 | **수정 채택** |
|------|----------------|

- **맞는 부분:** 터치·원거리 SVDI PC에 큰 1차 CTA·큰 KPI 숫자는 ATM과 잘 맞다. 한·중 유지 필수.
- **수정할 부분:** “공백 최소화”는 애플 원칙과 반대다. 애플은 **의도적 여백으로 위계**를 만든다. 픽셀을 채우면 다시 복잡해 보인다.
- **권장 표현:** “공백 최소화” → **“단계당 한 목적. 1차 행동·핵심 숫자는 크고, 장식·부수 정보는 숨긴다.”**
- **하지 말 것:** 모든 카드·힌트·최근작업을 한꺼번에 키워 넣기. 우측 sticky Cache KPI 3개를 매 단계에 고정 노출.

### 2) Pipe main을 단계 전환 · Tag는 batch 단일 모델 · 예상 초 · 원형 %

| 판정 | **채택** (세부 아래) |
|------|----------------------|

권장 단계 (ATM):

```mermaid
flowchart LR
  S1[1_LineCache] --> S2[2_TagOptions]
  S2 --> S3[3_TraceProgress]
  S3 --> S4[4_ResultSummary]
  S4 --> S4a[IssueList]
  S4a --> S4b[TwinPreview]
  S1 -.->|이전_취소| Idle[MenuOrStart]
  S2 -.->|이전| S1
  S3 -.->|취소| S2
  S4 -.->|다시_Trace| S2
```

| 세부 | 권장 |
|------|------|
| 1 대기 | Line 선택 + Cache 불러오기만. 로드 중 **원형 서클 + 중앙 %** 하나만 (선형 바와 동시 표시 금지) |
| 로드 완료 | 서클 제거 → 소모 시간 한 줄 (`42초`) + 단계 2로 전환 |
| Tag 입력 | **단일 모드 = batch**. textarea/붙여넣기/Excel. 키 1개면 1건 Trace |
| Option | 단계 2에서만 (HTML / BOM / Pipe추적) |
| 예상 시간 | **라인별 최근 성공 Cache 로드 초**를 로컬 기록 → “약 N초 예상” hint |
| Excel 배치 | 기존 `batchFile` 능력 **유지** (모드 통합이지 기능 삭제 아님) |

기존 `jobCard` 원형 링·`CacheLoadStages`·poll을 재사용하되, **한 번에 하나의 progress metaphor**.

### 3) Trace 원형 진행 · 예상시간 · 완료 후 결과 전환

| 판정 | **채택** |
|------|----------|

- 현 `#jobCard` 링과 단계 칩(Cache→Trace→Excel)이 이미 가깝다. UI를 “진행 전용 화면”으로 승격하면 된다.
- 예상 시간: **설비 1건당 최근 Trace 초 × 이번 키 수** (+ 보고 생성 여유). 없으면 “계산 중 / 이전 기록 없음”.
- 완료: 서클 제거 → 소모 초 한 줄 → **결과 요약 단계로 자동 전환**.

### 4) 결과 = 큰 숫자 2개 + 경로 지정 저장 + Open Folder

| 판정 | **채택** (저장은 네이티브 다이얼로그 경로) |
|------|----------------------------------------------|

요약 화면 KPI (큼직하게):

1. **수행 설비 ID 수량** (`summaries.length` 또는 EquipmentCount 합 — 구현 시 정의 고정)
2. **이슈 설비 ID 수량** (`CheckResult === FAIL` 또는 Issues>0 건수)

다운로드:

| 현재 | 목표 |
|------|------|
| `<a href=.../excel\|html\|zip>` 브라우저 Downloads | Excel·HTML을 **zip 없이** 각각 저장 |
| 경로 UI 없음 | 팝업으로 경로 확인. 기본 = **실행 폴더** |
| Open Folder 없음 | 저장 완료 팝업 + **폴더 열기** |

기술 메모 (구현 시):

- 순수 브라우저 `showSaveFilePicker`는 폐쇄망·구형 Chromium에서 불안정할 수 있다.
- `PocTrace.Web.exe`가 로컬이므로 **서버 측 `SaveFileDialog` / 폴더 선택 API** (`Process.Start`로 폴더 열기 — 이미 `Program.cs`/`SingleInstance.cs` 패턴)가 제품에 맞다.
- `job.OutputDirectory`는 이미 JSON에 있다. UI·저장 API만 연결하면 된다.
- 배치 ZIP은 **기본 제공하지 않음**. 필요 시 고급/후속으로.

### 5) 이슈 수량 클릭 → 표 → 설비 클릭 시 Three.js

| 판정 | **부분 채택** |
|------|----------------|

**맞는 부분 (점진적 공개):**

- 요약 → 이슈 ID 목록 표 → 상세. ATM과 애플 모두 “한 번에 하나씩”.
- 표 열 후보(현 result/summary에 대체로 존재): 설비 ID, 설비수량, POC수량, 이슈수량, 설계배관길이, 설계자/Worker 등.

**수정할 표현:**

- “대략적인 **설계상태**” → **“연결·형상 미리보기 (POC↔POC 직선 · 장비 박스)”**.
- Twin MVP는 **설계상태 색상 KPI를 하지 않는다** (`.cursor/rules/digital-twin-mvp.mdc`, `docs/DIGITAL_TWIN_FEASIBILITY_KO.md` §11).
- 1차 미리보기는 **이슈 설비 주변 Scene**이지 전체 라인 Twin Workbench 복제가 아니다.

**범위 리스크:**

| 항목 | 권장 |
|------|------|
| Line | DDW `x2_m` 우선. S5D는 좌표 공백 → “미리보기 불가” 명시 |
| 권한 | 현 Twin 메뉴는 Admin. 결과 미리보기를 일반 검수자에게 열지 **제품 결정 필요** (기본안: Pipe 결과 drill-down에서는 Trace에 쓴 동일 Cache로 **읽기 전용 미리보기 허용**) |
| UI | 사이드바 Twin 메뉴와 별도. 결과 단계 안 오버레이/패널 |
| 금지 | TraceEngine 재작성, GraphCache 버전 성급 상향, CDN Three, Vue 3 |

### 6) 모든 단계에서 취소·이전

| 판정 | **채택** |
|------|----------|

| 단계 | 이전/취소 |
|------|-----------|
| Cache 로드 중 | **취소** (기존 job cancel) → 단계 1 |
| Tag/Option | **이전** → 단계 1 (Cache는 메모리 유지 가능, 재로드 강제 금지) |
| Trace 중 | **취소** → 단계 2 |
| 결과 | **다시 입력**(단계 2) / **Line 변경**(단계 1, 필요 시 unload 정책 명시) |
| 이슈 표·Twin | **닫기/이전** → 결과 요약 |

원칙: 파괴적 행동(로드 취소·Trace 취소)만 확인 다이얼로그. 단순 “이전”은 확인 없이.

### 7) ATM형 · 심플 · 목적 부합 · 세련

| 판정 | **채택 (제품 북극성)** |
|------|-------------------------|

- 이 제품은 소비자 갤러리 앱이 아니라 **검수 키오스크**. ATM 메타포가 맞다.
- 애플에서 빌릴 것: **Clarity**(한 화면 한 일), **Deference**(UI가 결과·진행에 양보), **Depth**(요약→목록→3D).
- 유지: 좌측 사이드바 셸, `jcs-glass` 토큰, 설정에서만 테마·언어, 오프라인 단일 exe.
- 피할 것: 보라 그라데이션 AI 룩, 카드 남발, 히어로 마케팅 레이아웃, Vue/CDN.

## 3. 권장 정보 구조 (Pipe)

| 단계 | 화면에 보이는 것 | 숨기는 것 |
|------|------------------|-----------|
| 1 Cache | Line, 불러오기, (로드 중) 원형%, 예상/실측 초 | Tag, Option, 결과표 |
| 2 Tag | 키 입력(단일=batch), Option, Trace, 예상 Trace 초 | Cache 폼 전체, 결과표 |
| 3 Progress | 원형%, 단계 칩, 예상 잔여, 취소 | 입력 폼 |
| 4 Summary | 수행 N · 이슈 M, 저장, 소모 초, 다시/이전 | 전체 다열 표 |
| 4a Issues | 이슈 설비 표 | KPI 외 장식 |
| 4b Preview | Three 근사 Scene + 닫기 | Workbench 전체 툴바 |

## 4. 기술·제품 리스크 (구현 전제)

| 리스크 | 대응 |
|--------|------|
| 예상 시간 데이터 없음 | Line·키수 키로 로컬/`WebLocalStore`에 최근 성공 초 저장. cold start는 일반 hint |
| 브라우저만으로 경로 지정 | Web.exe 네이티브 다이얼로그 API |
| Twin을 “설계 완료”로 오해 | UI 카피: 연결/형상 미리보기. 색상 KPI 금지 |
| S5D 미리보기 | 좌표 없으면 비활성 + 한·중 안내 |
| “모든 화면” 일괄 적용 | **1차 Pipe만**. 철거·노즐·Spare는 같은 문법으로 이후 |
| 기존 API 깨짐 | `#db`, `#loadCacheBtn`, `/api/lines`, `/api/traces`, `/api/batches`, `/api/jobs` 유지 |

## 5. 확정으로 남기는 방향 (후속 구현 시)

1. Pipe 검수 = **ATM 단계 위저드** (Cache → Tag+Option → Progress → Summary).
2. Tag 입력은 **batch 단일 모델** (1개도 batch).
3. Progress는 **원형 % 하나**. 완료 후 서클 제거·초만 표시.
4. Summary는 **수행/이슈 큰 숫자** + 경로 지정 저장 + Open Folder.
5. 이슈 drill-down → 표 → (가능 시) Three **형상 미리보기**. 설계상태 색상 KPI 없음.
6. 단계마다 **이전/취소**.
7. 시각: 큰 1차 행동 + 의도적 여백. “공백 제로” 금지. 한·중 유지.
8. 셸: 사이드바·`jcs-glass`·설정 통합 유지 (`.cursor/rules/web-portal-ui.mdc`).

## 6. 이 문서와 다른 문서

| 문서 | 관계 |
|------|------|
| `VOC_Web_UX_Review_KO.md` | Spare Hitmap/Matching UX 10항 — **별건** |
| `DIGITAL_TWIN_*` | 미리보기 범위·금지 사항의 근거 |
| `Web_Table_Layout_Guide_KO.md` | 이슈 표 열 배치 시 참고 |
| `.cursor/rules/web-portal-ui.mdc` | 셸·캐시 위치 + **Pipe ATM 위저드 방향** 요약 |

## 7. 구현 반영 (1차) · 미검증

코드 (Pipe만):

- `index.html` ATM 단계: Cache → Tag(batch 단일) → jobCard 원형 Progress → Summary KPI → 이슈 표 → Three 미리보기
- `ShellIo.cs` + `/api/shell/*` · `POST /api/jobs/{id}/export` · `POST /api/pipe/geometry-preview`
- 이슈 설비 수 = `CheckResult === FAIL` 또는 `CountERR > 0`인 summary 건수. 수행 설비 수 = `summaries.length`
- 예상 초: `localStorage` `poc_cache_sec_by_line` · `poc_trace_sec_per_eqp`
- 철거·노즐·Spare·Twin 메뉴 UI는 이번 변경 범위 밖

미검증 (Cloud VM):

- SVDI·실 `PocTrace.Web.exe` 기동, FolderBrowserDialog, Open Folder, WebGL 미리보기
- 비Admin 사용자 geometry-preview / x2_m 외 Line
