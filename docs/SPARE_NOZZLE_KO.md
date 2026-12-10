# Spare Nozzle Hitmap / Nozzle Matching

기준: 2026-12-09 확정 답변. 상세 분석 초안은 아래 “이전 문서” 참고만.

## 범위

- 캐시 키 **`x2_m`** (표시 X2-M). 다른 Line은 Web에서 비활성.
- GraphCache **v16+** 필요 (POC `BimDesignInfo`, `spaces.bin`).
- `NozzleStartResolver` 재사용 금지.

## Hitmap

- SPARE 판정: POC `BIM_DESIGN_INFO`의 건설코드 부분이 `SPARE` (형식 `SPARE_012`).
- outlet 미연결, exhaust/foreline UT Group 제외, 좌표 0,0,0 제외.
- 필터: **UT Group 단일 선택 → 그 Group 안 UT 단일 선택**. Filter 목록에서 **empty 제외**.
- 색: spare 많을수록 녹, 적을수록 적. **색상 기준 표**(0~max 구간). 버튼·**마우스 휠** Zoom. 타일 클릭 → nozzle 상세 팝업(+CSV).
- 구역: `TB_SPACE` → GraphCache `spaces.bin` (mm). 2D는 XY 박스, Z는 보관만. HTML 3D에도 Space 표시.

## Nozzle Matching

- 제외: Sub1 `3-template`, Name에 `template`, POC XYZ `0,0,0`, Delete, Sub1에 main/sub 없음,
  UT Group에 **exhaust / foreline / electric / 5d-vac**, **설비 POC 없음**, POC Name에 **미사용**.
  KPI **제외** 필터로만 표에 표시(전체/매칭/미매칭에서는 숨김). Excel에는 제외 행 미포함.
- 표: 노즐 POC InstanceId·UT Id·매핑 UT 열 포함.
- UT 일치: 동일 이름 + **UtMapping.csv** (A→B, B→A, 동일 표준 UT) + GraphCache v18 **`TB_UTILITY_COMPATIBLE`** (`Utility_id_a`↔`b` 이름 쌍).
- 미매칭: 해당 UT Id(utcompat 역조회)와 매핑 UT 이름/Id를 표에 표시, 로그에 poc·ut·utId·mapped 기록.
- 표: UT Group·Subdivision1/2. 헤더 클릭 정렬. KPI 버튼으로 매칭/제외/미매칭/SLA 필터.
- BDI: `TB_ATTRIBUTES` `BIM_DESIGN_INFO`, `OWNER_ID` = POC InstanceId.
  - 건설코드 일치 시 **거리 제한 없이** 우선. Size 제외 유지. 노즐 POC 중복 매핑 없음.
- 반경(비-BDI): 기본 50000 / min 1000 / max 500000 mm.
- HTML: **Top view**(구역선 없음). 매칭/미매칭/SLA 버튼 필터.

## 콤비 설비 (GraphCache v17+ / UT호환 v18+)

- `COMPOSITE_YN=1` 부모 + `PARENT_INSTANCE_ID` 부속.
- `GetPocsByOwner(부모)` = 부모 POC ∪ 부속 POC. Trace·Matching 공통.

## 운영

1. Admin **DDW Cache** → `GraphCache_x2_m` v16 (BIM_DESIGN_INFO + TB_SPACE 포함).
2. Web을 공유 폴더의 같은 Core.dll로 실행.
3. Line `x2_m`만 Hitmap / Matching 사용.

## 이전 문서 (참고만)

| 파일 | 상태 |
|------|------|
| `VOC_Nearest_Spare_Nozzle_Analysis_KO.md` | 초안 분석 → 본 문서로 대체 |
| `VOC_Spare_Nozzle_Impl_Guide_KO.md` | 구현 가이드 초안 → 본 문서 |
| `VOC_Web_UX_Review_KO.md` | UX 검토 → Web에 반영됨 |
| `VOC_Web_Spare_Open_Questions_KO.md` | 질의 → **답변 반영 완료** |
