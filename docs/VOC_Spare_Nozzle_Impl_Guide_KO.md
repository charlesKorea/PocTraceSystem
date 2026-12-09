# VOC 빈 노즐: Web 통합 검토 · Step 구현 · 테스트 · 트러블슈팅

> **통합·최신 기준:** Spare는 `docs/SPARE_NOZZLE_KO.md`, DDW는 `docs/DDW_OVERVIEW_KO.md`, 인계는 `docs/DEVELOPER_HANDOFF_KO.md`. 이 파일은 초안·참고용이며 현재 코드와 다를 수 있다.


작성: 2026-12-08. 규칙 원본: `VOC_Nearest_Spare_Nozzle_Analysis_KO.md`, `.cursor/rules/voc-spare-nozzle.mdc`.  
구현 반영: Core `NearestSpareNozzleMatcher` + Web `/api/spare/match|what-if|heatmap|excel|html` (2026-12-08). Cloud VM Release·실캐시 **미검증**.

## 0. 추가 확정 (이번 대화)

| ID | 내용 |
|----|------|
| S-01 | 노즐 매칭 **입력 설비**는 `NodeInfo.Sub1Name`(Subdivision1)에 **`main` 또는 `sub`가 포함**(대소문자 무시)된 설비만. 그 외 Tag/건설코드 매칭 건은 결과에서 **제외**(또는 Skipped 사유 `Sub1NotMainOrSub`) |

## 1. Web 통합 vs 단독 분리 — 검토 결론

### 결론: **기존 PocTrace.Web에 통합**한다 (단독 Spare Web/exe UI 분리 비권장)

| 기준 | Web 통합 | 별도 분리(신규 exe·별도 UI) |
|------|----------|---------------------------|
| Cache 로드·Line·라이선스·한/중·테마 | 이미 있음 | 중복 구현 |
| Spare 히트맵·노즐 매칭 시뮬레이터 | 사이드바 메뉴(`what-if` 해시 유지) | 사용자 진입점 이중화 |
| Core.dll / SVDI 공유 폴더 | 동일 규칙 | 배포 경로 하나 더 |
| Pipe 검수와 교차 사용 | 한 세션·한 캐시 | 전환 비용 |
| 배치 Excel만 필요 | Web API+다운로드로 충분 | 얇은 CLI는 나중에 선택 |

**개정:** 이전 §3.6.5「단독 exe + HTML」은 **배치/무인 산출이 필수일 때만** 2순위 CLI로 남기고, **1순위 UX는 Web 사이드바**(Spare 용량 히트맵 · What-if · 향후「빈 노즐 매칭」메뉴 또는 What-if에 통합). HTML canvas·Excel은 Web 다운로드 + Core 보고 서비스.

### 권장 IA (Web)

```
사이드바
  검수: Pipe / 철거 / 노즐검수
  Spare 노즐: Spare 용량 히트맵(Hitmap) | 노즐 매칭 시뮬레이터 | (선택) 빈 노즐 매칭
  기타: 검수 기록 | 설정
```

매칭 엔진은 **Core 라이브러리만**. Web은 API로 호출. Viewer/노즐역추적과 조건 혼용 금지.

## 2. Step-by-step 구현 순서

각 Step 끝에서 커밋·가능하면 `git push origin HEAD:main`(fast-forward). Cloud에서는 Release·실캐시 **미검증**을 요약에 적는다.

### Step A — 규칙·필터 고정 (문서·규칙만 / 또는 헬퍼 스텁)
1. Sub1 `main`/`sub` contains 필터를 matcher 계약에 넣는다.
2. 단위 테스트 가능한 pure 함수: `IsNozzleTargetEquipment(NodeInfo)`, `IsEmptyNozzlePoc`, `UtNamesMatch`, `IsExcludedUtGroup`, `Distance3D`, `SizeCapacity`.

### Step B — Core `NearestSpareNozzleMatcher`
1. 입력: Tag 또는 건설코드(다중·부분일치), 캐시, 반경 50 m(단위 mm면 50000).
2. 설비 해석 → Sub1 필터 → Delete 제외 → POC 루프(exhaust/foreline Group 스킵).
3. 후보: Nozzle + spare/empty ConnTag + Outlet 빈 + UT(+UtMapping) + 반경 → Top-1 + Size 용량 소비.
4. 결과 DTO: 매칭/스킵/미매칭, 스코어(혁신1), SLA 초과(혁신8).

### Step C — 보고
1. Excel 열(분석 문서 H-04).
2. canvas HTML: 설비·노즐·거리선·제외 POC 회색(`TraceSketch` 확장).
3. 모바일 표 우선(혁신7).

### Step D — Web API + 사이드바 패널
1. `POST /api/spare/match`, `GET /api/spare/heatmap`, `POST /api/spare/what-if`.
2. 히트맵: XY 타일 + UT별 잔여 슬롯(Size 용량).
3. What-if: Tag/코드 + ΔXYZ → 재매칭(DB 비기록).
4. 기존 `#spare-heatmap` / `#what-if` 셸에 연결. Cache 마운트 재사용.

### Step E — 혁신 나머지
1. 양방향 모순(NozzleTrace 결과 조인).
2. 경로 길이 하한 필터.
3. 캐시 세대 spare 해시 → 검수 기록/배너.
4. SLA KPI.

### Step F — SVDI 스모크
1. Admin `x2_m` v15 캐시 → Web 동일 Core.dll.
2. 아래 §3 시나리오.

## 3. main 반영 후 테스트 시나리오

전제: `GraphCache_x2_m` v15+, SVDI 공유 폴더 Web, 오프라인.

| ID | 시나리오 | 기대 |
|----|----------|------|
| T01 | Tag 하나, Sub1에 main 포함 | POC별 Top-1 또는 스킵(exhaust)·Unmatched |
| T02 | 동일 Tag 부분일치·콤마 다중 | 전부 행 분리 |
| T03 | 건설코드 다중 설비 | 전부 매칭 |
| T04 | 건설코드 Delete | 입력 제외 |
| T05 | Sub1에 main/sub 없음 | Skipped `Sub1NotMainOrSub`, 거리 없음 |
| T06 | ConnTag spare-1, Outlet 빈 Nozzle | 후보 |
| T07 | ConnTag spare, Outlet 있음 | 후보 제외 |
| T08 | ConnTag 공백/null, Outlet 빈 | 후보 |
| T09 | UT Name exact / UtMapping 쌍 | 매칭 |
| T10 | Group exhaust/foreline(4표기) | POC 스킵 + 후보 제외, 회색 |
| T11 | 거리 50 m 밖만 존재 | Unmatched |
| T12 | 노즐 Size 100, POC 25×5 | 용량 4 후 5번째는 Unmatched/Next 정책대로 |
| T13 | What-if ΔXYZ | DB 불변, 거리 재계산 |
| T14 | 히트맵 UT 필터 | 타일 잔여 슬롯 표시 |
| T15 | Excel·HTML 다운로드 | 열·canvas 오프라인 |
| T16 | Pipe 검수 ↔ Spare 메뉴 전환 | 동일 Cache, 깨짐 없음 |

Cloud 미검증 항목은 PR/커밋 요약에 그대로 적는다.

## 4. 트러블슈팅 가이드

| 증상 | 확인 | 조치 |
|------|------|------|
| 거리 전부 0 또는 거대 | 캐시 section v15? POC XYZ (0,0,0) 비율 | Admin full save v15. (0,0,0) 제외 집계 |
| 후보 0건 | Nozzle 수, ConnTag spare/empty, Outlet | E-05 집계. `NozzleStartResolver` 조건과 혼동하지 말 것 |
| Tag 찾음·결과 스킵 | Sub1Name에 main/sub? | S-01. 실데이터 Sub1 표기 확인 |
| UT 안 맞음 | Name vs Group, UtMapping `x2_m`/`x2` | 매핑 방향 샘플 |
| 50 m인데 전부 탈락 | 좌표 단위 mm vs m | 반경 상수 50000 vs 50 |
| Web 메뉴만 빈 화면 | Core API 미연결 | Step D. 패널「API 연결 대기」정상 |
| `메서드를 찾을 수 없습니다` | exe와 Core.dll 빌드 불일치 | 동일 솔루션 빌드 배포 |
| BadImageFormat | 32bit exe + 64bit Core | 플랫폼 맞추기(`ExeBootFile` 로그) |
| CDN/Three.js 실패 | 오프라인 | canvas만, CDN 금지 |
| Delete 설비가 나옴 | ConstructionCode Delete contains | I-04 필터 |
| 히트맵 전부 0 | 빈 노즐 정의·타일 크기 | T06–T08, 타일 m 확정 |

## 5. 구현 시 금지

- `NozzleStartResolver` 재사용(ConnTag 필수라 VOC와 반대).
- Pipe-owner POC 제거·캐시 v16을 이 VOC와 한 커밋에 묶기.
- `TRY_CONVERT`/`TRY_CAST` DDW SQL.
- Web CDN.

## 6. 관련 파일

| 문서 | 역할 |
|------|------|
| `VOC_Nearest_Spare_Nozzle_Analysis_KO.md` | 확정 규칙 §9·혁신 §7 |
| `REMOVED_PROJECTS_REVISION.txt` | DeletedPipeLength 등 복구 SHA |
| `.cursor/rules/voc-spare-nozzle.mdc` | 에이전트 요약 |
| `.cursor/rules/web-portal-ui.mdc` | 사이드바 메뉴 |
