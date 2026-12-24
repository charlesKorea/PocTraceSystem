# Daily Report 검수 모듈 개발 가이드

기준: 2026-12-24. 연결율(`connectivity`) 판정, GraphCache, DB 스키마, Trace 로직은 이 가이드에서 바꾸지 않는다. 새 검수는 공통 Shell·Theme·Settings 위에 모듈만 추가한다.

개발용 예제는 `example`이다. `DevOnly=true`라서 운영 메뉴, Overview, 즐겨찾기, 검색에 나오지 않는다. 직접 `example.html`을 열면 합성 데이터 화면을 볼 수 있다. 운영 `Stats_History_*.json`과 연결율 HTML은 예제 생성기가 쓰지 않는다.

## 목표

검수 항목이 10~30개로 늘어도 연결율 렌더러와 Header·Overview·Theme 파일을 반복 수정하지 않는다. 새 모듈은 Registry, 전용 데이터, 전용 렌더러만 추가한다.

## 수정할 파일과 순서

업무 이름과 판정 수식이 정해진 뒤에만 아래를 한다. 정의되지 않은 검수 수식은 넣지 않는다.

1. `PocTrace.Core/Engine/Reporting/DailyReportModuleRegistry.cs`  
   고유 `Id`, 한·영·중 이름·설명·그룹, `HtmlPath`, `LineHtmlPattern`, `DataPath`, `HistoryPath`, `Features`, `Renderer`를 등록한다. 운영에 올리기 전이면 `Implemented=false`. 개발 전용이면 `DevOnly=true`.
2. C# DTO  
   결과 행, Summary, History를 모듈 전용 형식으로 둔다. 예제: `ExampleModuleDtos.cs`. 연결율 `DailyStat`·`Stats_History` 형식을 재사용하거나 바꾸지 않는다.
3. 데이터 생성  
   그 모듈만의 집계 코드를 추가한다. 연결율 `GenerateReport` / `GenerateSummary` 본문은 그대로 둔다. Overview에 올릴 값은 경량 Summary만 만든다. 설비 Grid와 전체 History는 Overview 파일에 넣지 않는다.
4. `HtmlReportGenerator.cs`  
   `data/data_{id}.js`와 `{id}.html`, 필요하면 `{id}_{db}.html`을 쓴다. 페이지는 그 모듈 데이터 스크립트만 읽는다. `layout.html`의 `{{DATA_SCRIPT}}`에 다른 모듈 상세 파일을 넣지 않는다.
5. `PocTrace.Core/Templates/assets/js/poc-{id}.js`  
   KPI, 기간·라인 필터, 차트, Grid, Drill-down, Loading/Empty/Error를 그린다. 공통 헬퍼는 `PocTrace.ui`다. `layout.html`에 스크립트를 추가한다. 비-SDK csproj가 아니어도 Templates `assets/**`는 Content로 복사된다.
6. `app.js`  
   `ACTIVE_MODULE` 또는 `IS_*` 플래그로 그 렌더러만 호출한다.
7. `lang.js`  
   화면 문구 키를 `ko`/`en`/`zh`에 같이 넣는다.
8. `HtmlReportGenerator`의 `VolatileJs`에 새 JS 이름을 넣는다. 이후 Admin 배포가 그 파일을 덮어쓴다. 새 CSS가 있으면 `VolatileCss`에도 넣는다. 테마 PNG는 `SyncThemeThumbs`가 복사한다.
9. 새 `.cs`는 `PocTrace.Core.csproj`에 `<Compile Include>`를 넣는다.
10. Admin Full 또는 HTML Only로 DailyReport를 다시 만든다. 저장소의 `index.html`은 생성 산출물이다.

공통으로 고치지 않는 파일: `poc-shell.js`, `poc-overview.js`, `poc-theme.js`, `poc-settings.js`, `tokens.css`, `themes/*.css`. 모듈이 늘어도 Registry와 Overview Summary만 읽으면 된다.

## 예제 모듈이 보여 주는 것

| 항목 | 위치 |
|------|------|
| Registry 등록 | `DailyReportModuleRegistry`의 `example`, `DevOnly=true` |
| 결과 DTO | `ExampleInspectionRowDto` |
| Summary DTO | `ExampleSummaryDto`, `ExampleLineSummaryDto` |
| History DTO | `ExampleHistoryDto`, 파일 `data/Example_History.json` |
| HTML 생성 | `HtmlReportGenerator.GenerateExamplePages` → `example.html`, `example_{db}.html` |
| 합성 데이터 | `ExampleModuleSample`. Tag는 `EQ-S001` 형식 |
| 화면 | `poc-example.js`. KPI, 기간·결과·라인 필터, Line/Bar/Donut/Heatmap, 25행 페이지 Grid, 행 Drill-down |
| 상태 | 데이터 없으면 Empty, 스크립트 없으면 Error, 그리기 전 Loading |
| 테마 | `layout.html`을 쓰므로 테마·Settings가 자동 적용된다. 차트는 `poc-theme-change` 때 다시 칠한다 |

예제 페이지는 `data_example.js` 또는 `data_example_{db}.js`만 읽는다. `data_x1.js`, `data_summary.js`는 읽지 않는다. Overview `index.html`은 `data_overview.js`만 읽는다.

## 데이터 로딩

- 선택한 모듈 페이지만 그 모듈 `data_*.js`를 읽는다.
- Overview는 `OVERVIEW_MODULES` 경량 Summary만 읽는다. 모듈 상세 Grid와 전체 History를 Overview에서 읽지 않는다.
- 같은 배열을 화면마다 다시 JSON으로 바꾸거나 불필요하게 복사하지 않는다. 필터는 이미 읽은 행만 고른다.
- `PocTrace.ui.chart`는 같은 DOM의 기존 ECharts를 dispose한 뒤 다시 만든다. `PocTrace.ui.grid`는 기존 DataTable을 destroy한 뒤 만든다. 행 클릭 이벤트는 한 번만 묶는다.
- 공통 Grid는 `paging: true`, `pageLength: 25`, `deferRender: true`다.

## History 파일

`HistoryFileStore`가 읽기와 저장을 맡는다.

- 파일이 없으면 빈 목록으로 시작한다.
- 파일이 있는데 읽기·해석에 실패하면 원본을 `.corrupt-*`로 복사만 하고, 원본을 빈 데이터로 덮어쓰지 않는다.
- 저장은 `.tmp`에 쓴 뒤 교체한다. 저장 중 실패하면 이전 파일을 유지한다.
- 연결율 `Stats_History_{db}.json`, `Rules_History.json`, `Progress_History_{db}.json`도 같은 규칙을 쓴다.

## 운영에 올리는 조건

- `Implemented=true`, `DevOnly=false`, `Kind=inspection`이어야 메뉴와 Overview에 나온다.
- Overview Summary는 `WriteOverview`가 쓰는 `OVERVIEW_MODULES`에 그 모듈 스냅샷을 추가해야 카드가 숫자를 보여 준다. 스냅샷이 없으면 카드는 미수집으로 남고, 상세 데이터는 읽지 않는다.
- 연결율 Overview KPI 산술평균, `report_{db}.html` 링크, H/U 주석 숨김은 그대로 둔다.

## 주의

- GraphCache 버전, DB 스키마, Trace 판정, Excel 결과서를 모듈 추가 때문에 바꾸지 않는다.
- `file://`에서 `fetch`와 동적 `import`를 쓰지 않는다. 데이터는 `<script src="./data/...">`다.
- CDN을 쓰지 않는다.
- 운영 데이터나 고객 Tag를 예제·문서 샘플에 넣지 않는다.
- Admin HTML 재생성 전에는 공유 폴더에 새 `example.html`과 `poc-example.js`가 없을 수 있다.

## 확인

- 메뉴와 Overview에 `example`이 없는지
- `example.html`이 합성 행, 차트 4종, 페이지 Grid, Drill-down을 그리는지
- 연결율 `connectivity.html`과 `report_{db}.html` 숫자·링크가 그대로인지
- 테마와 Light/Dark, 1366·1920·좁은 폭, `file://`, 인쇄, Export, 언어
