# Daily Report Theme 가이드

기준: 2026-12-24. 새 검수 모듈은 이 가이드의 토큰만 쓰면 Theme Engine과 Settings Center가 자동으로 적용된다. 모듈마다 테마 CSS를 따로 만들지 않는다.

## 적용 범위

모든 Daily Report 페이지는 `layout.html`을 쓴다. `<html>`에 아래 속성이 붙는다.

| 속성 | 값 |
|------|-----|
| `data-theme-id` | `poc-classic`, `arctic-blue`, `graphite`, `ocean-teal`, `midnight` |
| `data-theme-mode` | `light`, `dark`, `system` |
| `data-theme` | 해석된 `light` 또는 `dark` |

기본값은 `poc-classic`과 `light`다. 설정은 브라우저 `localStorage`에만 둔다. 공유 폴더에 공용 테마 파일을 쓰지 않는다.

## 파일

| 파일 | 역할 |
|------|------|
| `assets/css/tokens.css` | Classic 기본 토큰 |
| `assets/css/style.css` | 구조. 색은 `var(--토큰)`만 쓴다 |
| `assets/css/themes/*.css` | 테마별 토큰 |
| `assets/css/theme-preview.css` | Settings 카드 미리보기. 테마 CSS 선택자를 `.theme-mini`로 옮긴 값 |
| `assets/img/themes/*.png` | 합성 Dashboard 미리보기. 운영 데이터 없음 |
| `assets/js/poc-theme.js` | Registry, Light/Dark/System, 차트 토큰 |
| `assets/js/poc-settings.js` | Settings Center. 미리보기·적용·취소 |

Admin 재배포 때 `tokens.css`, `style.css`, `theme-preview.css`, `themes/*.css`, 미리보기 PNG, `poc-theme.js`, `poc-settings.js`를 덮어쓴다.

## 새 모듈이 지킬 것

1. 배경·글자·선·버튼 색을 CSS나 JS에 직접 박지 않는다. `var(--bg-color)`, `var(--text-main)`, `var(--primary-color)`, `var(--surface)`, `var(--line)`을 쓴다.
2. 차트 시리즈는 `PocTrace.cssToken('--chart-1')`처럼 토큰을 읽는다. Classic이 아닌 테마는 팔레트 토큰을 쓴다.
3. 성공·경고·실패 의미 색은 `--success-color`, `--warn-color`, `--danger-color`를 유지한다. 테마가 바뀌어도 상태 의미는 같다.
4. 테마 변경 이벤트는 `poc-theme-change`다. 차트 option만 다시 넣고, 보고서 데이터와 DataTable은 다시 만들지 않는다.
5. `echarts.init`은 `poc-core.js`가 테마를 붙인다. 같은 DOM에 다시 그릴 때는 기존 인스턴스를 dispose한다. `PocTrace.ui.chart`가 그 일을 한다.
6. 인쇄는 기존 Print 시트처럼 흰 바탕·검은 글자를 유지한다. 모듈 전용 인쇄 CSS를 추가할 때도 배경을 토큰에 맡기지 말고 인쇄 규칙을 따른다.

## 테마를 하나 더 넣을 때

1. `assets/css/themes/{id}.css`에 `html[data-theme-id="{id}"]`와 dark 선택자를 추가한다.
2. `layout.html`에 그 CSS 링크를 추가한다. `HtmlReportGenerator.SyncThemeCss`가 `themes/*.css`를 배포한다.
3. `poc-theme.js` Registry에 id, 이름, 설명, swatch를 넣는다.
4. `layout.html` boot의 skin 허용 목록에 id를 넣는다.
5. Settings 미리보기용으로 `theme-preview.css` 선택자를 다시 만들고, 합성 Dashboard PNG를 `assets/img/themes/{id}-light.png`, `{id}-dark.png`로 둔다.
6. 연결율 화면, 예제 화면, Overview에서 Light/Dark를 바꿔 대비와 차트 글자색을 확인한다.

테마 추가 때문에 GraphCache, 연결율 수식, History 형식을 바꾸지 않는다.

## Settings Center

우측 상단 설정은 Side Drawer다. 테마 카드 클릭은 현재 화면에 임시 적용하고, 적용만 저장한다. 취소와 ESC는 열기 전 값으로 되돌린다. `file://` 이동 링크에는 `lang`, `theme`, `skin` 등 UI 키만 붙인다. 설비 Tag와 검수 결과는 URL에 넣지 않는다.

## 확인

- 다섯 테마와 Light/Dark/System
- 예제 모듈 차트 글자·축·Tooltip이 배경과 분리되는지
- 테마를 바꿔도 연결율 Grid 검색어와 필터가 남는지
- 인쇄 미리보기가 흰 바탕인지
