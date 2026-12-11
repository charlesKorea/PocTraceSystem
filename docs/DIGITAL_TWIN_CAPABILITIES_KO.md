# Digital Twin — 현재 제공 기능 (Admin 전용)

| 항목 | 내용 |
|------|------|
| 대상 | `x2_m` GraphCache · Web `#twin` |
| 권한 | JLic **Admin** 그룹만 (메뉴·`/api/twin/*`·`/api/spare/*`) |
| 작성 | 2026-12-10 Asia/Shanghai |

## 한 줄 요약

설비 Tag로 **주변 배관을 근사 3D**로 보고, **연결/데이터 이슈**와 **Trace 경로 Replay**를 검수하는 Workbench입니다. 실 BIM·중심선·설계완료율이 아닙니다.

## 제공하는 것

| 기능 | 의미 | 한계 |
|------|------|------|
| Scene | POC↔POC **직선** Pipe + 설비 **800mm 박스** + POC 구체 | Elbow 박스는 seed POC 군집 중심. Node.Pos와 다를 수 있음(주황 표식+점선) |
| Coordinate Trust | `unverified` 배지·축/Grid | 축·원점 실측 전. 추측 승인 없음 |
| Connection Health | Open POC, 좌표 의심, endpoint 부족 등 | **Readiness**만. DDW는 `connected_poc_id`/배관 endpoint로 연결 판정(S5D outlet 열 아님). 미연결만 warn/info |
| Journey Replay | TraceEngine 분기·step 강조·누적 재생(경로 **cyan**) | Trace 없으면 ▶ 시 자동 Trace. Scene 밖 Pipe는 `overlayGeometry` 임시 표시. 박스=설비·구=POC·직선=배관·점선=미연결 소유 스텁 |
| Twin 작업면 UI | KPI(Pipes/POC/Open/Issues)·속성(시작·끝 POC·좌표)·하단 타임라인·트리 필터·Orbit/Pan/Zoom/Fit/Isolate/Connections | Section·Measure는 좌표 unverified로 disabled. 엘보 실형상·설계상태 색 없음. SVDI WebGL 미검증 |
| Space Navigator | 캐시 Space 박스 | 건축 룸 경계 단정 금지 |
| Design Change | Pipe.`OpTime` 최근 변경 | Snapshot Diff 아님 |
| Spare 3D Finder | `/api/spare/match` 결과 점 | Matching 재사용 |
| Review Pack | Scene/Trace/메모 HTML | 오프라인 증거 팩 |

## 제공하지 않는 것 (미구현)

- What-if Simulator / Congestion Heatmap (P2)
- GLB·실외형·중심선·Elbow
- Snapshot Diff Change Radar
- 좌표 Calibration 기본 적용

## 사용 순서

1. Admin 라이선스 · x2_m Cache 로드  
2. Tag 검색 → Scene  
3. Health 이슈 Locate  
4. Trace → Branch → ▶ Replay  
5. (선택) Space / Change / Spare / Review HTML  

체크리스트: `docs/INNOVATION_UPGRADE_CHECKLIST_KO.md`
