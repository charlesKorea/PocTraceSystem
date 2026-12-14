# 기 배치 설비 추출 SQL

최종 SQL: **`docs/queries/AllPlacedEquipment.sql`**

## 요지

현재 live에 남아 있는 설비마다 좌표·Division·Tag·건설코드와 **최초 배치 시각**을 한 행으로 뽑는다.

- live 모수는 `EquipmentCoordDuplicates.sql`과 같다 (Sub1 네 값, 콤비 대표만, 피팅/노즐·Delete·(0,0,0)·고Z 제외).
- 최초 배치는 `TB_MODELINSTANCES` ∪ `TB_MODELINSTANCES_HIST` 에서 해당 `INSTANCE_ID`의 **가장 작은** `version_sequence`다.
- 시각·작업자는 그 `version_sequence` = `TB_VERSIONS.VERSION_NUMBER` → `LAST_UPDATE` / `TB_NEW_USERS.USER_NAME`.
- `VersionSequence`·`UserName` 열은 **최초 배치** 기준이다. 현재 live 스탬프는 `LiveVersionSequence`로만 붙인다.
- Tag·Construction-code는 live `TB_ATTRIBUTES`다.

## 관련

- `docs/queries/EquipmentCoordDuplicates.sql` — live 좌표 중복
- `docs/queries/DDW_UserVersionAudit.sql` — 사용자·기간 과거 스탬프
- `.cursor/rules/ddw-sql-legacy-convert.mdc`
