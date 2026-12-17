# 기간 내 배치된 Middle Foreline

최종 SQL: **`docs/queries/MiddleForelinePlacedPeriod.sql`**

## 요지

`@From`~`@To`에 **최초 배치**된 middle foreline(Subdivision1 `기타`, Subdivision2 `middle foreline`)을 한 행씩 뽑는다.

- 최초 배치는 `AllPlacedEquipment.sql`과 같다. live ∪ `TB_MODELINSTANCES_HIST`의 최소 `version_sequence` → `TB_VERSIONS.LAST_UPDATE`.
- 건설코드(`Construction-code`)가 같은 live **1-MAIN TOOL** 설비의 Subdivision1·Subdivision2를 `MainToolSubdivision1`, `MainToolSubdivision2`에 붙인다.
- Main Tool 모수는 콤비 대표, Delete·노즐·피팅형·(0,0,0)·고Z 제외다.
- 같은 코드에 Main Tool이 여러 개면 값을 ` | `로 잇고 `MainToolMatchCount`에 건수를 둔다. 없으면 건수 0.

XY로 pump fore-line POC와 맞추는 쿼리는 `MiddleForelineAlign.sql`이다. 이 쿼리는 그 좌표 일치를 보지 않는다.

## 관련

- `docs/queries/MiddleForelineAlign.sql`, `MiddleForelineCount.sql`
- `docs/queries/AllPlacedEquipment.sql`
- `.cursor/rules/ddw-sql-legacy-convert.mdc`
