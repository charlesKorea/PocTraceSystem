# PocTrace 문서 색인

인수인계·일상 작업은 **아래 핵심 문서만** 보면 된다. 나머지는 참고·SQL.

## 핵심 (먼저)

| 파일 | 용도 |
|------|------|
| `DEVELOPER_HANDOFF_KO.md` | **개발 인계서** — 아키텍처, 캐시, 미검증, 우선순위 |
| `SVDI-SHARED-RUN.md` | Admin `D:\PocAdmin` / 공유 폴더·동일 Core.dll |
| `WORKFLOW_KO.md` | main 반영·브랜치 |
| `ASSETS_OFFLINE_KO.md` | Git 생략 vendor(three/leaflet) · SVDI 반입 목록 |
| `DDW_OVERVIEW_KO.md` | DDW `x2_m`·캐시 요약 |
| `SPARE_NOZZLE_KO.md` | Spare Hitmap / Nozzle Matching 확정 규칙 |
| `CLEVEL_REPORT_UI_IDEAS_KO.md` | 일일 보고서 C레벨 배치 아이디어 10가지 (미구현) |
| `DailyReport_Architecture_KO.md` | Daily Report Overview·연결율 모듈·Shell·Module Registry·신규 검수 추가 절차 |
| `DailyReport_Module_Development_KO.md` | 신규 검수 모듈 추가 순서·Example Template·History 보존·로딩 규칙 |
| `DailyReport_Theme_Guide_KO.md` | Daily Report 테마 토큰·새 모듈 색 규칙·테마 추가 절차 |
| `UTILITY_WORKBENCH_KO.md` | Utility Intelligence Workbench (Matching 위 분석 레이어) |
| `UTILITY_INTELLIGENCE_AUDIT.md` | Utility Intelligence Phase 0 기술 감사 (데이터·위험·단계 계획) |
| `UTILITY_INTELLIGENCE_UX_SPEC.md` | Utility Intelligence Phase 1 UX 스펙 (IA·와이어·상태·mock 분리) |
| `UTILITY_INTELLIGENCE_PHASE2_6_KO.md` | Phase 2–6 Core 서비스 분리·테스트 전략 |
| `UTILITY_INTELLIGENCE_RELEASE_NOTES_KO.md` | Phase 0–10 릴리즈 노트·한계·SVDI 체크 |
| `DIGITAL_TWIN_FEASIBILITY_KO.md` | Digital Twin 설계서 ↔ 현재 코드 난이도·가능·오프라인 반입 |
| `UPGRADE_IDEAS_10_DESIGN_KO.md` | Claude 업그레이드 아이디어 10가지 — 반영 가능 분석·설계 |
| `INNOVATION_UPGRADE_PLAN_KO.md` | Innovation Upgrade 갭·단계·회귀 위험 |
| `INNOVATION_UPGRADE_CHECKLIST_KO.md` | Twin P0/P1 검증 체크리스트 (P2 제외) |
| `DIGITAL_TWIN_CAPABILITIES_KO.md` | Twin이 **지금** 제공하는 기능·한계 (Admin 전용) |
| `SCS_POC_TRACE_UI_DESIGN_KO.md` | Twin 작업면 UI 설계·1·2단계 구현 메모. 3단계(ATM) 미구현 |
| `PIPE_WEB_UX_REDESIGN_REVIEW_KO.md` | Pipe 검수 ATM 위저드 UX 제안 1~7 적합성 검토 (코드 미수정) |
| `WEB_CHAT_ASSIST_PLAN_KO.md` | Web 오른쪽 대화 1차(규칙+FuzzySharp)와 2차 로컬 모델 계획 · 오프라인 NuGet |
| `WEB_CHAT_ONNX_EMBED_KO.md` | MiniLM ONNX 다운로드·해시·SVDI 500MB 반입·CPU 실행. 짧은 한국어 점수가 불안정해 Web에는 미연결 |
| `../AGENTS.md` | Cursor Agent 진입점 |

## 사용자·검수

| 파일 | 용도 |
|------|------|
| `PocTrace_User_Manual_KO.md` / `_ZH.md` | 사용자 매뉴얼 |
| `PocTrace_Special_Trace_Rules_*.md` | Water/MainLine 등 특수 Trace |
| `Web_Table_Layout_Guide_KO.md` | Web 표 레이아웃 |
| `SVDI_XDrive_Manual_Deploy_KO.md` | X: 수동 배포 |

## SQL (SSMS)

`docs/queries/` — `AllPlacedEquipment.sql`(기 배치 설비·최초 배치시각), `MiddleForelinePlacedPeriod.sql`(기간 내 middle foreline + 건설코드 Main Tool Sub1/Sub2), `DeletedConstructionCode.sql`(건설코드 설비 삭제자·삭제 시각), `EquipmentCoordDuplicates.sql`, `MiddleForeline*.sql`, `DDW_UserVersionAudit.sql`, `TbSpace_Select.sql`, `ModelInstancePocList.sql`. 설명: `AllPlacedEquipment_KO.md`, `MiddleForelinePlacedPeriod_KO.md`, `DeletedConstructionCode_KO.md`, `DDW_UserVersionAudit_KO.md`.

## 참고·초안 (현재 기준과 다를 수 있음)

`DDW_PocTrace_Design_KO.md`, `DDW_Cache_Strategy_KO.md`, `DDW_Trace_Flow_KO.md`, `DDW_SVDI_Results_KO.md`, `DDW_BimGroup_JSearchMK_KO.md`, `CACHE_SIZE_AND_BOUNDARY_STUDY_KO.md`, `VOC_*.md` (Spare는 `SPARE_NOZZLE_KO.md`로 통합; Pipe ATM UX는 `PIPE_WEB_UX_REDESIGN_REVIEW_KO.md`).

Web 실행: `PocTrace.Web/README.md`.
