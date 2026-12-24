# Daily Report 확장 구조

기준: 2026-12-24. 연결율을 독립 검수 모듈 `connectivity`로 두고, 첫 화면은 통합 Overview다. 연결율 판정, History 수식, H/U Number 주석 처리는 바꾸지 않는다. 화면 테마는 공통 Theme Engine이 맡고, 사용자 설정은 Settings Center가 맡는다.

## 목적

Daily Report를 연결율 한 장짜리 화면이 아니라, 앞으로 10~30개 이상의 **독립 검수 모듈**을 붙일 수 있는 정적 HTML 플랫폼으로 둔다. 지금 등록된 정합성 검수는 **연결율(`connectivity`)** 하나다. 이전 Id `connection`은 같은 모듈로 읽는다. 검수 규칙·설계 진척은 기존 Admin 보조 화면이며, 새 검수 항목으로 재정의하지 않는다.

## 구조

```
Admin DailyTraceJob
  ├─ Trace / 연결율 집계 / Stats_History_{db}.json     ← 기존 판정. 변경 없음
  └─ HtmlReportGenerator
        ├─ DeployAssets → Templates 복사, data/data_modules.js
        ├─ data/data_overview.js                      ← Overview 경량 Summary
        ├─ data/data_summary.js, data/data_{db}.js     ← 연결율 데이터
        ├─ data/data_rules.js, data/data_progress.js   ← 기존 Admin 화면
        └─ index.html                                 ← Overview
              connectivity.html, report_{db}.html     ← 연결율 본문. 기존 라인 링크 유지
              connectivity_{db}.html                  ← 연결율 라인 별칭
              rules.html, progress.html
              layout.html (공통 Shell)
                ├─ poc-modules.js   Registry 읽기. connection → connectivity
                ├─ poc-theme.js     Theme Registry, 모드, 차트 토큰
                ├─ poc-shell.js     Header, 검수 메뉴, breadcrumb, 필터 유지
                ├─ poc-overview.js  Overview 카드. 모듈 Summary만 읽음
                ├─ poc-connectivity.js  기존 Summary/라인 렌더러
                └─ app.js           페이지 플래그로 렌더러만 고름
```

`file://` 로 연다. CDN, npm 런타임, 웹서버, 동적 `import`, `fetch`는 쓰지 않는다. 데이터는 `<script src="./data/...js">` 전역 상수로 읽는다.

## 파일과 북마크

| 파일 | 역할 |
|------|------|
| `index.html` | 통합 Overview. `data_overview.js`만 읽는다. |
| `connectivity.html` | 연결율 전 라인 Summary. 예전 `index.html` 본문이다. |
| `report_{db}.html` | 연결율 라인 상세. 기존 북마크·직접 링크를 유지한다. |
| `connectivity_{db}.html` | 같은 라인 상세의 모듈 경로. |

Admin이 HTML을 다시 만들기 전의 옛 `index.html`은 `IS_SUMMARY` Summary다. 새 JS는 그 파일을 연결율 Summary로 연다. 다시 만든 뒤에는 `index.html`이 Overview다.

## 상단 Header

| 위치 | 내용 |
|------|------|
| 좌측 | PocTrace 마크와 제품명. `index.html`로 간다. |
| 중앙 | Overview (`index.html`), 정합성 검수(드롭다운), Check Rules, Design Progress |
| 우측 | 검색, 언어, 테마, 설정 |

Check Rules / Design Progress는 기존처럼 `?admin=1` 또는 `localStorage.poc_admin=1`일 때만 보인다. 검수 항목을 상단에 나열하지 않는다. 폭이 1100px 아래면 중앙 메뉴를 메뉴 버튼으로 접는다.

## 통합 Overview

- 활성 검수 모듈의 핵심 결과만 보여 준다. 모듈마다 KPI 정의와 상태 판정은 그 모듈 Summary가 제공한다.
- 서로 다른 정합성 지표를 평균하거나 종합 점수로 만들지 않는다.
- 활성 검수가 연결율 하나면 카드 하나와 라인 목록으로 붙인다. 빈 카드나 남는 칸을 만들지 않는다.
- 활성 검수가 늘면 카드 Grid로 늘어난다.
- 카드는 그 모듈 HTML로 간다. 라인 행은 기존 `report_{db}.html`로 간다.
- 표시 후보: 이름·아이콘, 대표 KPI, 검수 대상 수, 오류 수, 직전 검수 대비 증감, 작은 추세, 마지막 검수일, 정상/주의/실패/미수집, 상세 보기. 모듈이 주지 않은 값은 그리지 않는다.

연결율 Overview KPI는 기존 Summary와 같은 산술평균이다. 실패하지 않은 라인마다 `TotalPoc > 0`이면 `PassPocCount / TotalPoc * 100`, 아니면 마지막 History `RatePoc`를 쓰고, 값이 있는 라인만 평균한다. 분모 0, 미수집, 실패 DB, 실제 0%는 서로 다른 상태로 적는다. 직전 검수가 전일이 아니면 그 검수일을 적는다.

## 정합성 검수 메뉴

- Module Registry의 `Kind=inspection` 이고 `Enabled`·`Implemented`인 항목만 그린다. 미구현 모듈은 운영 화면에 나오지 않는다.
- 항목이 6개 미만이면 한 열 목록, 6개 이상이면 그룹별 2열, 12개 이상이면 3열.
- 아이콘, 이름, 짧은 설명, 즐겨찾기 버튼을 둔다. 메뉴 안 검색과 최근 사용을 지원한다.
- 현재 모듈 행을 표시하고, Header 버튼에도 현재 검수명을 붙인다.
- 즐겨찾기 `poc_fav_modules`, 최근 사용 `poc_recent_modules`는 사용자 브라우저에만 저장한다. 예전 `connection` 즐겨찾기는 `connectivity`로 읽는다.
- ESC, 바깥 클릭, 위아래 화살표로 닫고 이동한다.

## 공통 페이지 골격

Header → Breadcrumb → Filter Toolbar → KPI → Chart → Detail Grid → Footer(데이터 생성일).

모듈 `Features`에 없는 영역은 그리지 않는다. 연결율·규칙·진척은 기존 본문 렌더러를 그대로 쓰고, Shell은 breadcrumb·라인 레일·footer만 맞춘다. 연결율 페이지에 이미 기간·결과 필터가 있으면 Toolbar를 한 번 더 그리지 않는다. 라인 레일은 `Features`에 `line`이 있는 모듈에서만 보인다. Overview와 규칙 화면에서는 레일을 숨긴다.

공통 Shell은 `SUMMARY_DATA`, `REPORT_DATA` 같은 연결율 DTO를 전제로 하지 않는다. 현재 페이지는 `ACTIVE_MODULE`, `IS_OVERVIEW`, `IS_SUMMARY`, 파일 이름으로 가른다.

## 필터 상태 우선순위

1. URL 쿼리 (`period`, `filter`, `line`, `lang`, `theme`, `skin`, `admin`)
2. `localStorage` (`poc_filter_period`, `poc_filter_result`, `poc_filter_line`, `poc_lang`, `poc_theme`, `poc_theme_id`, `poc_theme_mode`, `poc_admin`)
3. 화면 기본값 (기간 `week`, 언어 `ko`, 테마 `poc-classic`, 모드 `light`)

저장소가 되면 `lang`/`theme`/`skin` 쿼리는 주소에서 지우고 나머지 쿼리는 남긴다. 저장소가 막히면 링크에 `lang`/`theme`/`skin`/`admin`을 붙인다. 모듈을 옮길 때 대상이 지원하면 기간·결과 필터와 라인 경로를 유지한다. `index.html`, `connectivity.html`, `report_{db}.html`, `rules.html`, `progress.html` 직접 열기, 새 탭, 뒤로가기, 새로고침을 그대로 쓴다.

## 역할

| 계층 | 파일 | 하는 일 |
|------|------|---------|
| 판정 | `DailyTraceJob.cs` | Trace, 연결율, History. 모듈 프레임이 숫자를 다시 계산하지 않는다. |
| 생성 | `HtmlReportGenerator.cs` | HTML/JS/History 파일 기록. Overview는 `ConnectivityOverview`가 기존 Summary 숫자만 옮긴다. |
| 등록 | `DailyReportModule.cs`, `DailyReportModuleRegistry.cs` | Id, 한·영·중 이름·설명·그룹, 아이콘, 순서, 사용·구현 여부, HTML/데이터/History 경로, 지원 기능. |
| Shell | `layout.html`, `poc-shell.js` | Header, 검수 메뉴, breadcrumb, 필터 유지, footer. |
| Theme | `tokens.css`, `themes/*.css`, `poc-theme.js` | 테마 Registry, Light/Dark/System, 차트 토큰 동기화. |
| Overview | `poc-overview.js`, `data_overview.js` | 활성 모듈 카드. 전체 History와 설비 Grid는 읽지 않는다. |
| 연결율 화면 | `poc-connectivity.js`, `poc-charts.js`, `poc-grid.js` | 기존 Summary/라인 보고서. KPI, 추세, 오류, Grid, 검색, 필터, Export, 인쇄, History. |
| Admin 화면 | `poc-rules.js`, `poc-progress.js` | `?admin=1` 일 때만. |

## 모듈 필드

- `Id`: `connectivity` 처럼 고정 키
- `NameKo` / `NameEn` / `NameZh`, `Description*`, `Group*`
- `Icon`: bootstrap-icons 클래스
- `Order`, `Enabled`, `Implemented`, `AdminOnly`
- `Kind`: `inspection` 또는 `admin`
- `HtmlPath`, `LineHtmlPattern`, `DataPath`, `HistoryPath`
- `Features`: `kpi`, `chart`, `filter`, `grid`, `history`, `empty`, `line`, `period`
- `Renderer`: 화면 함수 키. 연결율은 `connectivity`

## 신규 검수 추가 절차

정의되지 않은 검수 이름·수식은 넣지 않는다. 업무가 정해진 뒤에만 아래를 한다.

1. `DailyReportModuleRegistry`에 모듈 한 건을 추가한다. `Kind=inspection`, `Implemented=true`, 고유 `Id`, 다국어 이름, 그룹, 경로를 적는다. 구현 전이면 `Implemented=false`로 두고 운영 메뉴에 올리지 않는다.
2. C#에서 그 모듈 전용 데이터와 History만 만든다. 연결율 `GenerateReport` / `GenerateSummary` 본문은 건드리지 않는다.
3. `HtmlReportGenerator`에 `data/data_{id}.js`와 `{id}.html` 기록 메서드를 추가한다. Overview에 올릴 값은 그 모듈이 경량 Summary로 제공한다.
4. `poc-{id}.js`에 렌더러를 두고 `layout.html`에 스크립트를 추가한다. 공통 표·차트는 `PocTrace.ui`를 쓴다. 필요 없는 KPI/Chart/Grid 영역은 비운다.
5. `app.js`는 `ACTIVE_MODULE` 또는 기존 `IS_*` 플래그로 렌더러를 고른다. 공통 Shell 파일은 모듈이 늘어도 Registry만 읽으면 된다.
6. Admin Full 또는 HTML Only로 DailyReport를 다시 만든다. 저장소의 `index.html`은 생성 산출물이다.

## 기존 기능 보존

- 연결율 데이터 생성, PASS/FAIL, Quality Point(연결율), 상위 오류, 설비 표, `Stats_History_*.json` 형식은 기존 코드 경로를 쓴다.
- 전 라인 Summary의 산술평균, 라인 카드, 추세, 모수, 라인 상세 Grid·검색·필터·Export·인쇄는 `connectivity.html`과 `report_{db}.html`에 그대로 둔다.
- H/U Number 차트·카드는 사용자가 빼 달라고 한 상태다. 주석을 되돌리거나 화면에 다시 올리지 않는다.
- Check Rules, Design Progress는 Admin 전용을 유지한다.
- GraphCache 버전, Trace 결과, Excel 결과서는 이 작업 범위가 아니다.
- 기존 `report_{db}.html` 파일 이름과 공유 폴더 `file://` 실행을 유지한다.

## Theme Engine

Daily Report 전 페이지가 `layout.html`을 쓰므로 새 검수 모듈도 같은 테마를 받는다.

- 기본 테마는 `poc-classic`이다. 현재 라이트·다크 색과 화면을 보존한다.
- 추가 테마: `arctic-blue`, `graphite`, `ocean-teal`, `midnight`. Settings Center에서 고른다.
- `data-theme`는 해석된 `light`/`dark`다. `data-theme-id`는 테마, `data-theme-mode`는 `light`/`dark`/`system`이다. 예전 `poc_theme=dark`는 다크 모드로 읽는다.
- 토큰은 `assets/css/tokens.css`, 구조는 `style.css`, 테마별 값은 `assets/css/themes/`다. 외부 폰트·CDN은 쓰지 않는다.
- 테마를 바꿔도 페이지를 새로고침하지 않는다. 필터, 표 검색, 선택 상태를 유지하고 차트 축·범례·Tooltip·시리즈 색만 다시 맞춘다.
- 상태 색의 의미(성공·경고·실패)는 테마와 무관하다. Classic이 아닌 테마의 시리즈 색은 토큰 팔레트를 쓴다.
- 인쇄는 흰 바탕·검은 글자의 기존 Print 시트를 유지한다.
- Admin 재배포 때 `tokens.css`, `themes/*.css`, `theme-preview.css`, `poc-theme.js`, `poc-settings.js`를 덮어쓴다.

## Settings Center

모든 Daily Report 화면은 `layout.html`의 설정 아이콘으로 같은 Drawer를 연다. 현재 검수 데이터, 필터, 표 검색은 그대로 둔다.

- 구성: 화면 디자인, 테마, 표시 설정, 언어, 기본 설정 복원.
- 테마 카드는 같은 합성 Dashboard 미리보기를 쓴다. 미리보기는 테마 CSS 토큰을 `theme-preview.css`로 옮긴 HTML이며, 가능하면 `assets/img/themes/`의 PNG를 쓴다. 샘플에는 운영 데이터와 고객 정보를 넣지 않는다.
- 카드 클릭은 현재 화면에 임시 적용한다. 적용은 저장하고, 취소·ESC·배경 클릭은 Drawer를 열기 전 설정으로 되돌린다.
- 사용자 설정: Light/Dark/System, 밀도 Comfortable/Default/Compact, 글자 크기, 기본 시작 화면, 즐겨찾기 검수, 언어, 모션 최소화.
- 저장은 브라우저 `localStorage`만 쓴다. 공유 폴더에 공용 설정 파일을 두지 않는다.
- 이 환경의 Edge `file://`에서는 HTML 파일끼리 `localStorage`가 공유됐다. 그래도 `file://` 이동 링크에는 `lang`, `theme`, `skin`, `den`, `font`, `motion`, `start`만 붙인다. 설비 Tag나 검수 결과는 URL에 넣지 않는다. 저장이 막혀도 화면은 기본값으로 연다.
- 테마·밀도·글자·언어 변경은 보고서 데이터를 다시 읽거나 DataTable을 다시 만들지 않는다. 차트 색만 다시 맞춘다.
- 테마 카드는 넓은 화면 3열, 중간 2열, 좁은 화면 1열이다. 카드는 키보드로 고를 수 있다.

## 이번 단계에서 하지 않은 것

- 연결율 렌더러를 `poc-ui.js`로 재작성
- 새 검수 항목·통계 수식 추가
- DailyTraceJob 연결율 계산 분리
- SVDI `file://` 실화면 확인
- Admin 재배포 후 공유 폴더 Settings Center 확인
