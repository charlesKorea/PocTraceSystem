# Spare Web VOC — 불확실·질의 사항

작성: 2026-12-09. 구현은 아래 가정으로 진행. 답이 오면 코드·캐시를 맞춘다.

## 1. Spare Nozzle Hitmap / `tb_space`

| # | 질문 | 현재 가정 |
|---|------|-----------|
| Q1 | `tb_space`가 monami TbStar에 이미 있는가, 컬럼 정확한 이름·타입은? | `SPACE_NAME`, `POSITION_X/Y/Z`, `SIZE_X/Y/Z` (대소문자 무시). 없으면 Space 박스 비움 |
| Q2 | 좌표·사이즈 단위는 POC와 같이 **mm**인가? | mm |
| Q3 | Z/높이 박스를 2D Hitmap에 어떻게? | XY 사각형만 그림. Z는 데이터만 보관 |
| Q4 | Space 캐시는 GraphCache v16에 넣을지, sidecar인가? | **sidecar** `SpaceCache_{db}` (버전 상향 위험 회피). Admin 저장 연동은 후속 가능 |
| Q5 | UT / UT Group 다중 선택은 AND인가 OR인가? | 각각 다중 선택 시 **OR**(선택 목록 중 하나). UT와 Group은 **AND** |

## 2. Nozzle Matching / BDI

| # | 질문 | 현재 가정 |
|---|------|-----------|
| Q6 | 「노즐 bim design info」의 **정확한 속성명**은? (`BIM Design Info` / `BDI` / 기타) | 노즐 **모델**의 `Construction-code`가 설비 건설코드와 같으면 BDI 매칭 |
| Q7 | BDI는 POC 속성인가, 노즐 인스턴스 속성인가? | 노즐 Node `ConstructionCode` |
| Q8 | BDI 매칭 시에도 Size 용량·exhaust/foreline 제외는 유지? | **유지** |
| Q9 | BDI 매칭이 여러 개면? | UT 일치 후보 중 **거리 최단 1건** (거리 제한 없음) |

## 3. 공통

| # | 질문 | 현재 가정 |
|---|------|-----------|
| Q10 | x2-m만 지원 — DB 키는 `x2_m`인가 표시명 `X2-M`인가? | 캐시 키 **`x2_m`** |
| Q11 | 반경 Web 설정의 기본·최소·최대? | 기본 50000 mm(50 m), 최소 1000, 최대 500000 |
