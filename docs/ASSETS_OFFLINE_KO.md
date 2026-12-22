# 오프라인 assets (Git 경량화)

저장소에는 **앱이 고치는 UI 소스**만 두고, 큰 라이브러리 바이너리는 SVDI/로컬 배포 폴더에 둔다.  
없으면 Twin·일부 DailyReport 화면만 깨지고, **C# 컴파일은 실패하지 않는다.**

## Web (`PocTrace.Web/wwwroot`)

| 경로 | Git | 설명 |
|------|-----|------|
| `assets/jcs-ui/jcs-glass.css`, `twin-*.js`, `poc-keepalive.js`, `icons/`, `brand/` | **유지** | 포털 셸·Twin 작업면 |
| `index.html`, `history.html` | **유지** | 진입 HTML |
| `assets/jcs-ui/vendor/three/0.170.0/three.module.js` | **생략** (~1.3MB) | Twin. SVDI `wwwroot`에 이미 있으면 덮어쓰기만 |
| `.../OrbitControls.js` | **생략** | 동일 |
| `.../README.txt`, `LICENSE` | **유지** | 반입 안내 |

반입(현장):

```
wwwroot\assets\jcs-ui\vendor\three\0.170.0\
  three.module.js
  OrbitControls.js   (import './three.module.js')
  LICENSE
```

## Core DailyReport (`PocTrace.Core/Templates/assets`)

| 경로 | Git | 설명 |
|------|-----|------|
| `js/app.js`, `lang.js`, `poc-*.js`, `portal_core.js`, `core_*.js` | **유지** | 리포트 UI 핵심 |
| `css/style.css`, `portal_theme.css`, 기타 소형 css | **유지** | |
| `js/leaflet.js` | **생략** (~148KB) | 지도 라이브러리. `X:\jHOOK\DailyReport\assets`에 있으면 유지 |
| `images/marker-*.png`, `layers*.png` | **유지**(소형) | leaflet 타일 아이콘 |

Admin Full이 `DailyReport\assets`로 복사할 때 Git에 없는 파일은 배포 폴더의 기존 파일을 덮어쓰지 않으면 된다.

## Web 대화 NuGet (FuzzySharp)

화면 vendor가 아니라 **빌드용**이다. `docs/WEB_CHAT_ASSIST_PLAN_KO.md`의 nupkg 링크·SHA-256을 따르고, 받은 `FuzzySharp.2.0.2.nupkg`를 `C:\OfflineDev\nuget-packages`에 둔다. 실행 폴더에는 `FuzzySharp.dll`을 두지 않는다.
ONNX 임베딩 모델·wheel 반입은 `docs/WEB_CHAT_ONNX_EMBED_KO.md`. 공용 위치 초안은 `X:\jHOOK\PocTraceAssist\embed\`.

## 새 채팅 / 에이전트

- UI 구조·메뉴·ATM: `.cursor/rules/web-portal-ui.mdc`, `docs/SCS_POC_TRACE_UI_DESIGN_KO.md`, `wwwroot/index.html`
- Twin vendor: 이 문서 + `vendor/three/.../README.txt`
- CDN 금지 규칙은 동일 (`.cursor/rules/digital-twin-mvp.mdc`)
