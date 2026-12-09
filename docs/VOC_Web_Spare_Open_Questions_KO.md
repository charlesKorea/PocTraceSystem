# Spare Web VOC — 질의 답변 (확정)

작성 가정 문서를 사용자 답변으로 닫았다. 구현 기준은 `docs/SPARE_NOZZLE_KO.md`.

| # | 답변 |
|---|------|
| Q1 | `TB_SPACE`는 monami(DDW)에 있음. 컬럼 `SPACE_NAME`, `POSITION_X/Y/Z`, `SIZE_X/Y/Z` |
| Q2 | 단위 **mm** |
| Q3 | Z는 **보관만**, Hitmap 2D는 XY |
| Q4 | GraphCache **v16** (`spaces.bin`). sidecar 아님 |
| Q5 | **다중 선택 없음**. UT Group 선택 → 그 Group의 UT 목록에서 단일 선택 |
| Q6 | BDI = `TB_ATTRIBUTES.ATTRIBUTE_NM = BIM_DESIGN_INFO` 의 `ATTRIBUTE_VAL`. 형식 `건설코드_노즐번호` |
| Q7 | `OWNER_ID` ↔ `TB_POCINSTANCES.INSTANCE_ID` → **POC 속성** |
| Q8 | Size 용량·exhaust/foreline 제외 **유지** |
| Q9 | 가까운 순 매핑, **노즐 중복 맵핑 없음** |
| Q10 | 캐시 키 **`x2_m`** |
| Q11 | 반경 기본 50000 / 최소 1000 / 최대 500000 mm |
