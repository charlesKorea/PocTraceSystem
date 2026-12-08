# DDW 사용자·기간 Version 추출

최종 SQL은 **`docs/DDW_UserVersionAudit.sql` 한 배치(F)** 만 쓴다.

## 요지

- 빠진 설비는 삭제가 아니라, 배치 후 **위치·속성 조정**으로 `TB_MODELINSTANCES` 스탬프가 바뀐 경우다.
- **최신** `TB_MODELINSTANCES` ∪ **과거** `TB_MODELINSTANCES_HIST` 에서 User1 기간 `version_sequence`를 모두 찾는다.
- live `version_sequence >= 1000000000` 은 삭제 행이라 **제외**.
- 진단용 열(`FoundInHist`, `FoundInLive`, `StampSource`, Division/Subdivision **Id**, `*VerUser1` 등)은 **미출력** (속도·신뢰).

## 파라미터

`@UserId`, `@From`, `@To` — 먼저 `TB_NEW_USERS` / `TB_VERSIONS`로 user·기간 version을 확인한 뒤 넣는다.

`TB_ATTRIBUTES_HIST`가 없으면 해당 CTE·`au` 조인을 주석 처리한다.

## 관련 규칙

- `.cursor/rules/ddw-sql-legacy-convert.mdc` — `TRY_CONVERT`/`TRY_CAST` 금지, 예약어 별칭 금지
