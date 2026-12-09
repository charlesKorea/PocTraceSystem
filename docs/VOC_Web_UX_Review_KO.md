# VOC Web UX 검토 · 혁신 노출 위치

> **통합·최신 기준:** Spare는 `docs/SPARE_NOZZLE_KO.md`, DDW는 `docs/DDW_OVERVIEW_KO.md`, 인계는 `docs/DEVELOPER_HANDOFF_KO.md`. 이 파일은 초안·참고용이며 현재 코드와 다를 수 있다.


작성: 2026-12-08. 개정: 2026-12-09 — UX 10항 코드 반영(KPI·모바일·표 접기).  
대상: Spare 히트맵 · 노즐 매칭 시뮬레이터 · 혁신 §7.  
전제: 오프라인 `PocTrace.Web` 단일 exe, `jcs-glass` 셸, 한·중 i18n. Cloud VM에서는 UI 실기동 **미검증**.

## 1. 전문 디자이너·상용 Web 관점 개선의견 10가지

1. **히트맵은 그림이 1순위** — Spare Nozzle Hitmap canvas 주 결과. UT·타일 표는 `<details>` 접힘 보조. (반영)
2. **열·축에 인라인 도움말** — `title`·접힘 도움말로 TX/TY/SizeΣ/상태/사유/SLA 고정. (반영)
3. **What-if → 노즐 매칭 시뮬레이터** — 메뉴·페이지 제목 작업명. (반영)
4. **0,0,0 기본값 금지** — Sub1 main 설비·POC 절대좌표 기준칸 + Δ만 가정 이동. (반영)
5. **표 헤더는 한글 업무어** — 상태·사유·Object Name·건설코드·POC XYZ·노즐 Numeric·SLA. (반영)
6. **3D는 탐색 도구** — HTML canvas 라벨 on/off·드래그 회전·휠 줌. (반영)
7. **캐시 로드를 메뉴 안에** — 히트맵/시뮬레이터 각각 Cache 마운트. (반영)
8. **결과 KPI 한 줄** — 히트맵(빈 노즐·타일·최대 밀도) / 시뮬레이터(매칭·제외·미매칭·SLA초과) 칩 + 상태 한 줄. (반영)
9. **모바일·좁은 폭** — 히트맵 canvas 가로 100%, 표 가로 스크롤, KPI·폼 wrap. (반영)
10. **혁신 기능 발견성** — 도움말 Spare 절, 사이드바 Spare 그룹, 미구현 혁신은 “후속” 명시. (반영)

## 2. Spare Nozzle Hitmap

| 항목 | 내용 |
|------|------|
| 메뉴 | 사이드바 **Spare 노즐 → Spare 용량 히트맵** (`/#spare-heatmap`) |
| 주 시각 | `#spareHeatCanvas` XY 밀도 그림 (노즐 수 / SizeΣ 색상) |
| KPI | `#spareHeatKpis` 빈 노즐·타일·최대 밀도 |
| 도움말 | 열 의미 `<details>`, 헤더 `title` |
| API | `GET /api/spare/heatmap` (bounds·max 포함) |

## 3. 노즐 매칭 시뮬레이터

| 항목 | 내용 |
|------|------|
| 메뉴 | 사이드바 **Spare 노즐 → 노즐 매칭 시뮬레이터** (`/#what-if`, nav id 유지) |
| 기본 좌표 | `POST /api/spare/preview` → Sub1 main 우선, 기준 POC XYZ 표시, Δ=0 |
| KPI | `#spareMatchKpis` 매칭·제외·미매칭·SLA초과 |
| 표 | 한글 상태/사유 + Object Name·Tag·건설코드·POC·Size·노즐·거리·점수·SLA |
| HTML 3D | 라벨 체크·회전·줌 · SLA 열 (`SpareNozzleHtmlReport`) |

## 4. 혁신(§7) — 사용자 화면에서 어디를 보나

| # | 혁신 | Web에서 확인 위치 | 상태 |
|---|------|-------------------|------|
| 1 | 연결 가능성 스코어 | 시뮬레이터 결과 표 **점수** 열, Excel/HTML | 구현 |
| 2 | Spare 용량 히트맵 | 사이드바 **Spare 용량 히트맵** · Hitmap canvas | 구현 |
| 3 | What-if / 시뮬레이터 | 사이드바 **노즐 매칭 시뮬레이터** · ΔXYZ · HTML 3D | 구현(맵 드래그 배치는 후속) |
| 4 | 양방향 모순 탐지 | (예정) 매칭 HTML/Excel 연계 · NozzleTrace 조인 | **미구현** |
| 5 | 경로 길이 하한 | Core 매칭 필터 | **미구현** |
| 6 | spare 변경 감지 | (예정) 히트맵/검수기록 배너 | **미구현** |
| 7 | 모바일 표 우선 | 시뮬레이터·히트맵 표 + Excel, 3D는 HTML 선택 | 구현 |
| 8 | UT별 거리 SLA | 매칭 KPI·표 SLA 열·Excel/HTML | 구현(히트맵 오버레이 대시보드는 후속) |

Pipe 검수·철거·노즐검수·검수 기록 메뉴에는 Spare 혁신이 **직접 노출되지 않는다**. Spare 그룹과 설정→도움말「Spare 노즐」절에서 진입한다.
