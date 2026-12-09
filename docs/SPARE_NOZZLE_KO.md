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

- 제외(표에 안 보임): Sub1 `3-template`, Name에 `template`, POC XYZ `0,0,0`, Delete, Sub1에 main/sub 없음,
  UT Group에 **exhaust / foreline / electric** (Pipe Trace 노즐연결 대상만 매칭).
- 표 표시: UT Group, Subdivision1, Subdivision2. 매칭·미매칭만.
- BDI: `TB_ATTRIBUTES` `BIM_DESIGN_INFO`, `OWNER_ID` = POC InstanceId.
  - 건설코드 일치 시 **거리 제한 없이** 우선. Size 제외 유지. 노즐 POC 중복 매핑 없음.
- 반경(비-BDI): 기본 50000 / min 1000 / max 500000 mm.
- 표 검색·Excel·HTML 3D Space.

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
