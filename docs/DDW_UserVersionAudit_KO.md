# DDW 사용자·기간 Version 감사 (HIST 기준)

2026-12-08. SSMS에서 `user_name` → `user_id` → `TB_VERSIONS.version_number` → `version_sequence IN (...)` 로 모델을 뽑을 때 **일부 설비가 빠짐**.

## 정정 (오해)

빠진 설비는 **삭제**가 아니다.

1. User1이 설비 A를 **배치**한다 (`version_sequence` = User1 기간 버전).
2. 이후 **위치 조정**, **속성 조정**이 이어진다 (같은 사람 또는 다른 사람).
3. `TB_MODELINSTANCES`에는 **최신 버전 한 행**만 남는다. 스탬프가 바뀌면 예전 IN 목록에서 빠진다.
4. **과거 스냅샷**은 `TB_MODELINSTANCES_HIST`에 있다.

**최신과 과거를 모두 찾는다.**  
대상 = `TB_MODELINSTANCES`에서 User1 기간 `version_sequence` ∪ `TB_MODELINSTANCES_HIST`에서 같은 조건.  
live만 보면 이후 위치·속성 조정된 설비가 빠지고, HIST만 보면 아직 최신 스탬프가 User1인 설비를 놓칠 수 있다. 추출(F)은 양쪽을 합치고 `FoundInHist` / `FoundInLive`로 출처를 표시한다.

캐시·추적 live 조건(`version_sequence < 1000000000`)과 별개다.

실행 SQL: `docs/DDW_UserVersionAudit.sql`.

SSMS Msg 156 (`AS RowCount`)는 예약어였다 → `StampRowCount`. `.cursor/rules/ddw-sql-legacy-convert.mdc` 참고.

## 테이블 역할

| 테이블 | 역할 |
|--------|------|
| `TB_MODELINSTANCES` | 현재(최신) 모델 행 |
| `TB_MODELINSTANCES_HIST` | 과거 버전별 모델 스냅샷 (배치·이동 당시 POS 등) |
| `TB_ATTRIBUTES` | 현재 속성 |
| `TB_ATTRIBUTES_HIST` | 있으면 과거 속성 스냅샷 (A0에서 존재 확인) |
| `TB_VERSIONS` / `TB_NEW_USERS` | `version_number` ↔ `user_id` ↔ 이름·시각 |

## 의심 케이스

1. **후속 수정으로 live 스탬프만 바뀜** — HIST에는 User1 버전 행이 남음 (이번 정정 대상).
2. **속성만 다른 버전** — 모델 HIST와 속성 HIST/live를 나눠 붙인다.
3. **기간 `TB_VERSIONS` 목록 불완전** — 시각 경계, 다른 login.
4. **배관·POC만 작업** — 모델 HIST에 없음. 배관은 별도(G).
5. **HIST 열 이름·ID 형** — A0으로 확인. binary `INSTANCE_ID`만 GUID 변환.

## 절차

1. **A0** HIST/속성 HIST 열 확인  
2. **A** user_name → user_id  
3. **B** 기간 version_number  
4. **C** live만 vs HIST 포함 건수 비교 (차이 = 후속 수정으로 live에서 빠진 건)  
5. **D** 누락 GUID: live 현재 + HIST에 User1 버전 있는지  
6. **E** HIST에서 User1 버전 행 샘플  
7. **F** 추출: HIST(또는 live) User1 스냅샷 + live 현재 좌표/속성  

## 관련

- `DDW_PocTrace_Design_KO.md`, `DDW_SVDI_Results_KO.md` (live 임계는 캐시용)
- `DDW_BimGroup_JSearchMK_KO.md` — `tb_instanceaabbs_hist` 언급(그룹 캐시는 hist 미사용)
- `.cursor/rules/ddw-sql-legacy-convert.mdc`
