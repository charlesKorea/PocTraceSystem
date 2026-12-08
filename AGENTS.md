# Cursor / Cloud Agent 안내 (PocTraceSystem)

이 저장소에서 **코드·문서를 수정하기 전**에 아래 순서로 읽는다.

1. **`docs/DEVELOPER_HANDOFF_KO.md`** — 아키텍처, DB, 최근 변경, 미검증·금지 사항, 우선순위.
2. **`docs/README.md`** — `docs/` 전체 색인.
3. **작업 유형별 필수 문서**
   - 빌드·배포·실행: `docs/SVDI-SHARED-RUN.md`
   - main 반영 절차: `docs/WORKFLOW_KO.md`
   - DDW 추적·설계: `docs/DDW_PocTrace_Design_KO.md`, `docs/DDW_Trace_Flow_KO.md`, `docs/DDW_SVDI_Results_KO.md`
   - Web: `PocTrace.Web/README.md`, `docs/Web_Table_Layout_Guide_KO.md`
   - Trace 특수 규칙: `docs/PocTrace_Special_Trace_Rules_KO.md`
   - 캐시: `docs/DDW_Cache_Strategy_KO.md`, `docs/CACHE_SIZE_AND_BOUNDARY_STUDY_KO.md`

`.cursor/rules/*.mdc`는 대화마다 자동 적용된다. 규칙과 문서가 다르면 **문서와 규칙을 함께** 맞춘 뒤 작업한다.

## 이 환경에서 하지 못하는 것

- Windows/SVDI 실기동, `X:`·`Y:` 공유 드라이브, 현장 SQL Server에 대한 직접 검증.
- 검증하지 못한 변경은 PR·답변 요약에 **명시**한다.

## 솔루션 구조 (짧게)

| 프로젝트 | 역할 |
|----------|------|
| `PocTrace.Core` | GraphCache, Trace 엔진, Excel/HTML 보고 |
| `PocTrace.Admin` | DB → 공유 캐시 쓰기 (단독 실행 위치 `D:\PocAdmin`) |
| `PocTrace.UI` | WPF Viewer |
| `PocTrace.Web` | 검수 포털 (`127.0.0.1:5088`) |
| `PocTrace.Demolition`, `PocTrace.NozzleTrace` | 공유 폴더에서 Core.dll 공유 실행 |
| `JLic.Core` | 라이선스 (Costura로 exe에 포함) |

제외된 프로젝트·폴더 복구 SHA: `docs/REMOVED_PROJECTS_REVISION.txt` (`DeletedPipeLength`, `DdwTraceBench`, `tools`, `shared`).

## 고위험 변경 (반영 전 요약에 위험 기술)

- GraphCache **manifest/section 버전** 상향·포맷 변경.
- Pipe-owner POC 제거, dynprops dedup 등 Trace/철거/노즐 결과에 영향.
- 운영 DB에 쓰기를 추가하는 Admin 로직.

## 커밋·브랜치

- 절차: `docs/WORKFLOW_KO.md`.
- Cloud Agent 브랜치 이름: `cursor/<설명>-689a` (소문자).

인계 내용을 크게 바꾼 PR에는 `docs/DEVELOPER_HANDOFF_KO.md` 갱신을 포함한다.