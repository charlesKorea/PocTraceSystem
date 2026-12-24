# Daily Report 확장 구조

기준: 2026-12-24. 공통 Dashboard Shell과 Navigation을 올렸다. 연결율 판정, History 수식, H/U Number 주석 처리는 바꾸지 않는다.

## 목적

Daily Report를 연결율 한 장짜리 화면이 아니라, 앞으로 10~30개 이상의 **독립 검수 모듈**을 붙일 수 있는 정적 HTML 플랫폼으로 둔다. 지금은 등록된 정합성 검수가 **연결율(`connection`)** 하나다. 검수 규칙·설계 진척은 기존 Admin 보조 화면이며, 새 검수 항목으로 재정의하지 않는다.

## 구조

```
Admin DailyTraceJob
  ├─ Trace / 연결율 집계 / Stats_History_{db}.json     ← 기존 판정. 변경 없음
  └─ HtmlReportGenerator
        ├─ DeployAssets → Templates 복사, data/data_modules.js
        ├─ data/data_{db}.js, data/data_summary.js     ← 연결율 데이터
        ├─ data/data_rules.js, data/data_progress.js   ← 기존 Admin 화면
        └─ index.html, report_{db}.html, rules.html, progress.html
              layout.html (공통 Shell)
                ├─ poc-modules.js   Registry 읽기. 미구현·비활성은 제외
                ├─ poc-shell.js     Header, 검수 메뉴, breadcrumb, 필터 유지
                ├─ poc-ui.js        공통 KPI/Chart/Filter/Grid/Empty
                └─ app.js + poc-charts/grid/rules/progress
                      연결율·규칙·진척 렌더러는 기존 함수
```

`file://` 로 연다. CDN, npm 런타임, 웹서버, 동적 `import`, `fetch`는 쓰지 않는다. 데이터는 `<script src="./data/...js">` 전역 상수로 읽는다.

## 상단 Header

| 위치 | 내용 |
|------|------|
| 좌측 | PocTrace 마크와 제품명. `index.html`로 간다. |
| 중앙 | Overview (`index.html`), 정합성 검수(드롭다운), Check Rules, Design Progress |
| 우측 | 검색, 언어, 테마, 설정 |

Check Rules / Design Progress는 기존처럼 `?admin=1` 또는 `localStorage.poc_admin=1`일 때만 보인다. 검수 항목을 상단에 나열하지 않는다. 폭이 1100px 아래면 중앙 메뉴를 메뉴 버튼으로 접는다.

## 정합성 검수 메뉴

- Module Registry의 `Kind=inspection` 이고 `Enabled`·`Implemented`인 항목만 그린다. 미구현 모듈은 운영 화면에 나오지 않는다.
- 항목이 6개 미만이면 한 열 목록, 6개 이상이면 그룹별 2열, 12개 이상이면 3열.
- 아이콘, 이름, 짧은 설명, 즐겨찾기 버튼을 둔다. 메뉴 안 검색과 최근 사용을 지원한다.
- 현재 모듈 행을 표시하고, Header 버튼에도 현재 검수명을 붙인다.
- 즐겨찾기 `poc_fav_modules`, 최근 사용 `poc_recent_modules`는 사용자 브라우저에만 저장한다.
- ESC, 바깥 클릭, 위아래 화살표로 닫고 이동한다.

## 공통 페이지 골격

Header → Breadcrumb → Filter Toolbar → KPI → Chart → Detail Grid → Footer(데이터 생성일).

모듈 `Features`에 없는 영역은 그리지 않는다. 연결율·규칙·진척은 기존 본문 렌더러를 그대로 쓰고, Shell은 breadcrumb·라인 레일·footer만 맞춘다. 연결율 페이지에 이미 기간·결과 필터가 있으면 Toolbar를 한 번 더 그리지 않는다. 라인 레일은 `Features`에 `line`이 있는 모듈에서만 보인다. 규칙 화면에서는 레일을 숨긴다.

## 필터 상태 우선순위

1. URL 쿼리 (`period`, `filter`, `line`, `lang`, `theme`, `admin`)
2. `localStorage` (`poc_filter_period`, `poc_filter_result`, `poc_filter_line`, `poc_lang`, `poc_theme`, `poc_admin`)
3. 화면 기본값 (기간 `week`, 언어 `ko`, 테마 `light`)

저장소가 되면 `lang`/`theme` 쿼리는 주소에서 지우고 나머지 쿼리는 남긴다. 저장소가 막히면 링크에 `lang`/`theme`/`admin`을 붙인다. 모듈을 옮길 때 대상이 지원하면 기간·결과 필터와 라인 경로를 유지한다. `index.html`, `report_{db}.html`, `rules.html`, `progress.html` 직접 열기, 새 탭, 뒤로가기, 새로고침을 그대로 쓴다.

## 역할

| 계층 | 파일 | 하는 일 |
|------|------|---------|
| 판정 | `DailyTraceJob.cs` | Trace, 연결율, History. 모듈 프레임이 숫자를 다시 계산하지 않는다. |
| 생성 | `HtmlReportGenerator.cs` | HTML/JS/History 파일 기록. `WriteModuleManifest()`로 Registry를 쓴다. |
| 등록 | `DailyReportModule.cs`, `DailyReportModuleRegistry.cs` | Id, 한·영·중 이름·설명·그룹, 아이콘, 순서, 사용·구현 여부, HTML/데이터/History 경로, 지원 기능. |
| Shell | `layout.html`, `poc-shell.js` | Header, 검수 메뉴, breadcrumb, 필터 유지, footer. |
| 공통 UI | `poc-ui.js` | 새 모듈이 쓸 KPI, Chart, Filter, Grid, Empty. 기존 연결율 화면은 아직 이 헬퍼로 옮기지 않았다. |
| 연결율 화면 | `app.js`, `poc-charts.js`, `poc-grid.js` | 기존 Summary/라인 보고서. |
| Admin 화면 | `poc-rules.js`, `poc-progress.js` | `?admin=1` 일 때만. |

## 모듈 필드

- `Id`: `connection` 처럼 고정 키
- `NameKo` / `NameEn` / `NameZh`, `Description*`, `Group*`
- `Icon`: bootstrap-icons 클래스
- `Order`, `Enabled`, `Implemented`, `AdminOnly`
- `Kind`: `inspection` 또는 `admin`
- `HtmlPath`, `LineHtmlPattern`, `DataPath`, `HistoryPath`
- `Features`: `kpi`, `chart`, `filter`, `grid`, `history`, `empty`, `line`, `period`
- `Renderer`: 화면 함수 키. 연결율은 `connection`

## 신규 검수 추가 절차

정의되지 않은 검수 이름·수식은 넣지 않는다. 업무가 정해진 뒤에만 아래를 한다.

1. `DailyReportModuleRegistry`에 모듈 한 건을 추가한다. `Kind=inspection`, `Implemented=true`, 고유 `Id`, 다국어 이름, 그룹, 경로를 적는다. 구현 전이면 `Implemented=false`로 두고 운영 메뉴에 올리지 않는다.
2. C#에서 그 모듈 전용 데이터와 History만 만든다. 연결율 `GenerateReport` / `GenerateSummary` 본문은 건드리지 않는다.
3. `HtmlReportGenerator`에 `data/data_{id}.js`와 `{id}.html` 기록 메서드를 추가한다. `{{DATA_SCRIPT}}`는 `data_modules.js`와 모듈 데이터를 같이 넣는다.
4. `poc-{id}.js`에 렌더러를 두고 `layout.html`에 스크립트를 추가한다. 공통 표·차트는 `PocTrace.ui`를 쓴다. 필요 없는 KPI/Chart/Grid 영역은 비운다.
5. `app.js`는 `ACTIVE_MODULE` 또는 기존 `IS_*` 플래그로 렌더러를 고른다. 공통 Shell 파일은 모듈이 늘어도 Registry만 읽으면 된다.
6. Admin Full 또는 HTML Only로 DailyReport를 다시 만든다. 저장소의 `index.html`은 생성 산출물이다.

## 기존 기능 보존

- 연결율 데이터 생성, PASS/FAIL, Quality Point(연결율), 상위 오류, 설비 표, `Stats_History_*.json` 형식은 기존 코드 경로를 쓴다.
- H/U Number 차트·카드는 사용자가 빼 달라고 한 상태다. 주석을 되돌리거나 화면에 다시 올리지 않는다.
- Check Rules, Design Progress는 Admin 전용을 유지한다.
- GraphCache 버전, Trace 결과, Excel 결과서는 이 작업 범위가 아니다.
- 기존 HTML 파일 이름과 공유 폴더 `file://` 실행을 유지한다.

## 이번 단계에서 하지 않은 것

- 연결율 렌더러를 `poc-ui.js`로 재작성
- 새 검수 항목·통계 수식 추가
- DailyTraceJob 연결율 계산 분리
- SVDI `file://` 실화면 확인
