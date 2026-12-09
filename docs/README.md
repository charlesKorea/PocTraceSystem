# PocTrace 문서 안내 / 文档说明

| 파일 / 文件 | 언어 | 용도 |
|-------------|------|------|
| `PocTrace_Validation_Catalog_KO.csv` | 한국어 | 검수 항목 → **Excel에서 바로 열기** |
| `PocTrace_Validation_Catalog_ZH.csv` | 中文 | 检核项目 → **用Excel直接打开** |
| `PocTrace_Validation_Catalog_KO.md` | 한국어 | 표 복사→Excel 붙여넣기용 |
| `PocTrace_Validation_Catalog_ZH.md` | 中文 | 表格复制→Excel |
| `PocTrace_Special_Trace_Rules_KO.md` / `.csv` | 한국어 | **Water/MainLine Takeoff 등 특수 Trace 로직** |
| `PocTrace_Special_Trace_Rules_ZH.md` / `.csv` | 中文 | **Water/MainLine Takeoff 等特殊 Trace 逻辑** |
| `PocTrace_User_Manual_KO.md` | 한국어 | 사용자 매뉴얼 |
| `PocTrace_User_Manual_ZH.md` | 中文 | 用户手册 |
| `PocTrace_Validation_and_Manual.xlsx` | 한·중 | 검수 + 특수규칙 시트 통합 |
| `SVDI-SHARED-RUN.md` | 한국어 | **SVDI 실행 기준**. Admin은 D:, UI·철거·노즐·Web은 같은 폴더와 같은 Core.dll. 코딩할 때 이 문서를 따른다 |
| `SVDI_XDrive_Manual_Deploy_KO.md` | 한국어 | **SVDI X: 수동 배포·Admin 영향** |
| `PocTrace.Web/README.md` | 한국어 | **PocTrace.Web 실행** (Viewer와 병행, X: 배포, UiAssets 파일 목록) |
| `Web_Table_Layout_Guide_KO.md` | 한국어 | **Web 표가 머리글을 벗어나는 문제**의 원인과 표 작성 규칙 |
| `BinaryCache_Easy_Guide_KO.md` | 한국어 | **공유 캐시 쉬운 설명**（비개발자·동료 공유） |
| `BinaryCache_Easy_Guide_ZH.md` | 中文 | **共享缓存简明说明**（非开发同事共享） |
| `CACHE_SIZE_AND_BOUNDARY_STUDY_KO.md` | 한국어 | **S5D/DDW 캐시 용량 차이와 경량화, 경계상자·설계 밀집도 공간 캐시 검토** |
| `DDW_Cache_Strategy_KO.md` | 한국어 | **DDW DB로 같은 공유 캐시를 만드는 전략**. S5D 캐시는 유지하고 폴더 키를 분리한다. 13절이 SVDI 조회 본문 |
| `DDW_Trace_Flow_KO.md` | 한국어 | **DDW에서 설비 Tag가 배관 길이까지 이어지는 추적 flow**(담당자 설명 2026-11-12), S5D·현재 코드와의 차이, 질문 Q-01~Q-12와 담당자 답변, SVDI 시험 도구 `PocTrace.DdwTraceBench` 설명 |
| `DDW_PocTrace_Design_KO.md` | 한국어 | **DDW POC 추적 최초 설계**(2026-11-16). 엔진은 하나, 로더와 규칙만 S5D/DDW로 가른다. 캐시 라인 `x2_m`. live는 `version_sequence` |
| `DDW_BimGroup_JSearchMK_KO.md` | 한국어 | **JSearchMK DDW BIM Group을 PocTrace 사이드카로 옮긴 범위**. 그룹 트리는 `BimGroupCache_x2_m`. 멤버 2천만 행은 넣지 않는다 |
| `DDW_SVDI_Results_KO.md` | 한국어 | **SVDI에서 받은 DDW 조회 결과와 결정 기록**. 확정 사실, 진행 표, 코드 영향, 열린 질문을 쌓는다 |
| `DDW_UserVersionAudit_KO.md` | 한국어 | **사용자·기간 version_sequence 조회의 누락 원인**(후속 User 덮어쓰기)과 한계 |
| `DDW_UserVersionAudit.sql` | SQL | 위 감사의 SSMS 팩(A~G). user→version→건수→누락 진단→추출 |
| `WORKFLOW_KO.md` | 한국어 | **작업 반영 방식**. 별도 요청이 없는 한 저장소·문서를 고치면 main에 반영한다(2026-11-12 지시). 답변은 코드 위주이고 고화질 화면 이미지는 넣지 않는다 |
| `DEVELOPER_HANDOFF_KO.md` | 한국어 | **개발 인계서**. 아키텍처, DB, 최근 변경, 미검증·금지, 우선순위. 새 채팅·에이전트는 코드 수정 전에 본다 |
| `VOC_Nearest_Spare_Nozzle_Analysis_KO.md` | 한국어 | **VOC 설비→빈 노즐** 확정 규칙(§9)·혁신(§7)·Web 통합(§10)·Sub1 main/sub |
| `VOC_Spare_Nozzle_Impl_Guide_KO.md` | 한국어 | **구현 Step·테스트·트러블슈팅** + Web 통합 검토 |
| `VOC_Web_UX_Review_KO.md` | 한국어 | **Web UX 10항**·Hitmap/시뮬레이터·혁신 §7 화면 노출 위치 |
| `VOC_Web_Spare_Open_Questions_KO.md` | 한국어 | **Spare Hitmap/Matching VOC 가정·질의**(tb_space·BDI·x2_m) |
| `TbSpace_Select.sql` | SQL | **tb_space → SpaceCache** Hitmap 구역 박스 조회 스텁 |
| `MiddleForelineAlign.sql` 등 | SQL | pump fore-line ↔ middle foreline 좌표 일치(SSMS) |
| `EquipmentCoordDuplicates.sql` | SQL | **division 설비 삽입점 XYZ/XY 좌표 중복** + live user/last_update. HIST 불요(현재 배치만) |
| `REMOVED_PROJECTS_REVISION.txt` | 한국어 | DeletedPipeLength·DdwTraceBench·tools·shared **복구용 SHA** |
| `../AGENTS.md` | 한국어 | **Cursor/Cloud Agent 진입점**. 읽을 순서와 고위험 변경 안내 |

CSV는 UTF-8 BOM이라 Excel에서 한글/중국어가 깨지지 않습니다.
