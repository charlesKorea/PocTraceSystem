# 건설코드 설비 삭제자·삭제 시각

최종 SQL: **`docs/queries/DeletedConstructionCode.sql`**

## 요지

`Construction-code`가 `@ConstructionCode`(기본 `aaaa`)인 **삭제된** 모델 인스턴스를 찾는다.

- 삭제 행은 `TB_MODELINSTANCES`에 남고 `version_sequence >= 1000000000`이다.
- 삭제 시각은 그 행 `LAST_UPDATE`다. `TB_VERSIONS.LAST_UPDATE`가 있으면 그것을 쓴다.
- 삭제자는 삭제 `version_sequence` → `TB_VERSIONS` → `TB_NEW_USERS` (`LOGIN_ID`, `USER_NAME`).
- 삭제 스탬프가 원래 version + 1000000000이면 `VERSION_NUMBER`가 `version_sequence - 1000000000`과 맞을 수 있다.
- 건설코드 속성도 삭제될 수 있으므로 `TB_ATTRIBUTES`의 live·삭제 행과 `TB_ATTRIBUTES_HIST`를 본다.
- 같은 코드가 아직 live인 설비는 결과에 넣지 않는다.

`TB_ATTRIBUTES_HIST`가 없으면 그 `UNION ALL`을 주석 처리한다.

## 관련

- `docs/DDW_SVDI_Results_KO.md` — 삭제 임계·`last_update`
- `docs/queries/AllPlacedEquipment.sql` — 작업자 조인
- `.cursor/rules/ddw-sql-legacy-convert.mdc`
