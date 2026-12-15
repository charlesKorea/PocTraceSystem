# Utility Intelligence — Release Notes

| 항목 | 내용 |
|------|------|
| 범위 | Phase 0–10 (Utility Intelligence Workbench) |
| Matching | `NearestSpareNozzleMatcher` **유지** |
| 공급 모델 | **LOCAL_NOZZLE_CAPACITY** (계통 upstream 공급 아님) |
| DB | **쓰기 없음** (APPLY/CONNECT 없음) |
| 검증 | Cloud VM MSBuild·SVDI 실기동 **미검증** |

---

## Phase 요약

| Phase | 내용 | 상태 |
|-------|------|------|
| 0 | 기술 감사 `UTILITY_INTELLIGENCE_AUDIT.md` | 문서 |
| 1 | UX 스펙·검색/empty/섹션 IA | Web |
| 2–6 | Core 서비스 분리 + Analyzer façade | Core |
| 7 | Rec/Compare 문구·행렬 보강 · APPLY 없음 명시 | Web |
| 8 | 2D map 색·빈 상태 · Twin Open 시 POC 강조 시도 | Web |
| 9 | What-if Before/After · ΔXYZ 표시 · Matching what-if 분리 | Web |
| 10 | 본 릴리즈 노트·handoff | 문서 |

---

## 사용자 영향

- Nozzle Matching 메뉴에 **UTILITY INTELLIGENCE** 분석 레이어가 추가됨.
- ANALYZE → KPI · Floor · Deficit · Top candidates · Utility · Compare · Floor map · What-if.
- 기존 Matching Preview/Match/Excel/HTML은 하단 상세로 유지.
- Hitmap은 x2_m 전용, Matching/Workbench는 전 Line(캐시 필요).

---

## 신뢰도·한계 (필수 고지)

- Floor = Z-band **ESTIMATED** (`FloorBands.json`)
- Demand/Spare SLPM = Size→SLPM **추정**
- SystemSupply = **UNAVAILABLE**
- 거리 = 3D 직선 (배관 경로 길이 아님)
- Twin Open 강조는 Scene 로드·objectId 매칭에 의존 (실패해도 Matching 무관)

---

## 관련 문서

- `docs/UTILITY_INTELLIGENCE_AUDIT.md`
- `docs/UTILITY_INTELLIGENCE_UX_SPEC.md`
- `docs/UTILITY_INTELLIGENCE_PHASE2_6_KO.md`
- `docs/UTILITY_WORKBENCH_KO.md`
- `docs/SPARE_NOZZLE_KO.md`

---

## 배포 체크 (SVDI)

1. Admin 라이선스로 Web 기동 → Matching 메뉴.
2. Line Cache 로드 → Equipment ID → ANALYZE EQUIPMENT.
3. Deficit → FIND ALTERNATIVE → COMPARE / VIEW LOCATION / Open Twin.
4. ΔXYZ 변경 → RUN SIMULATION → SIMULATED 배지·DB 미기록 확인.
5. Matching 실행·Excel/HTML 회귀.
6. ko/zh · light/dark.
