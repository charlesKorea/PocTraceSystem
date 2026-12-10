# DDW (x2_m) 개요

S5D와 **엔진은 하나**, 로더·규칙만 DDW(`SchemaKind.TbStar`)로 가른다. 캐시 키는 **`x2_m`**, 폴더는 `GraphCache_x2_m`.

## 캐시

| 버전 | 요지 |
|------|------|
| v15 | POC XYZ (mm, 소수 1자리) |
| **v16** | POC `BimDesignInfo` (`BIM_DESIGN_INFO`), `spaces.bin` (`TB_SPACE`) |

Admin **DDW Cache**만 `x2_m`을 쓴다. UI/Web/철거/노즐은 읽기만. Sidecar: `BimGroupCache_x2_m`, `TemplateEqpCache_*`.

## SQL

- live: `version_sequence < 1000000000`
- `TRY_CONVERT` / `TRY_CAST` 금지 (고객 SSMS)
- binary ID만 `CONVERT(uniqueidentifier, …)` 후 필요 시 `nvarchar(36)`
- 상세 규칙: `.cursor/rules/ddw-sql-legacy-convert.mdc`

## 참고 SQL·옛 설계

- `docs/queries/EquipmentCoordDuplicates.sql`, `MiddleForeline*.sql`, `DDW_UserVersionAudit.sql`, `TbSpace_Select.sql`
- 긴 초안: `DDW_PocTrace_Design_KO.md`, `DDW_Cache_Strategy_KO.md`, `DDW_Trace_Flow_KO.md`, `DDW_SVDI_Results_KO.md`, `DDW_BimGroup_JSearchMK_KO.md` — **현재 동작은 본 문서 + 인계서를 우선**
