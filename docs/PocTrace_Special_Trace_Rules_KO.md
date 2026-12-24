# PocTrace 특수 Trace / Takeoff 로직 설명 (한국어)

> Excel: 아래 표를 복사→붙여넣기  
> 관련: 구현 `TraceAlgorithm.WaterTakeoff.cs` / `TraceAlgorithm.MainLineTakeoff.cs`

문서 버전: 2026-07

---

## 1. 한눈에 보기 — Takeoff 도달 시 분기

Outlet이 Takeoff(Damper)이면 **아래 순서**로 처리합니다 (`TraceAlgorithm`).

| 우선순위 | 특례 이름 | 조건(시작 POC/설비) | 동작 | STATUS 결과 경향 |
|----------|-----------|---------------------|------|------------------|
| 1 | MainLine Takeoff (VOC-1) | SubDivision1에 **MAIN** + UtilityName에 **vent / vac / fore line·fore-line·foreline** | TOF로 **종료하지 않음**. Takeoff를 Step에 넣고 하류 continuation을 BFS 큐에 등록. **형제 큐 폐기**. 종료 후 EQP가 있으면 **최단 EQP 1건만** 남김 | 정상: **EQP**(TOF 경유). 실패: ING 등 |
| 2 | Water Takeoff | UtilityGroupName에 **water** (대소문자 무시) | 미방문 하류가 있으면 continuation을 큐에 등록(형제 큐는 유지). 이미 지나온 PipeId나 하류가 없으면 **TOF** | 하류가 있으면 그 STATUS, 없으면 **TOF** |
| 3 | 일반 Takeoff | 위 둘 아님 | Takeoff에서 **TOF로 종료**. Tag 관련 여부는 `EquipmentTagMatcher` | **TOF** |

```
POC → Pipe → … → Takeoff?
              ├─ MainLine? → continuation BFS → (Prefer 최단 EQP)
              ├─ Water?    → continuation BFS
              └─ else      → STATUS=TOF 종료
```

---

## 2. 특례 상세 표 (복사→Excel)

| No | 특례ID | 구분 | 적용 조건 | 엔진 동작(상세) | 결과/부작용 | 검수 연계 | 구현 파일 |
|----|--------|------|-----------|-----------------|-------------|-----------|-----------|
| 1 | SP-WATER-TOF | Trace 엔진 | 시작 POC `UtilityGroupName`에 "water" 포함 | 미방문 하류 Outlet이 있으면 큐 Enqueue. 재방문 Takeoff는 역류로 **소멸(ING 미기록)**. 이미 지나온 `PipeId`는 하류가 아니며, 미방문 하류가 없으면 **TOF** | Water는 형제 분기 큐를 비우지 않음. 하류가 없을 때 ING로 멈추지 않음 | 하류 STATUS 또는 TOF | `TraceAlgorithm.WaterTakeoff.cs` |
| 2 | SP-MAINLINE-TOF | Trace 엔진 (VOC-1) | Owner Sub1에 "MAIN" + UtilityName이 vent/vac/fore line/fore-line/foreline 중 하나 **포함** | Water와 동일 continuation + BFS. **차이**: TOF 도달 시 `queue.Clear()`로 형제 분기 폐기 후 continuation만 진행. Trace 종료 시 `PreferMainLineEqpResult`: EQP 있으면 Length→Hop 순 **최단 EQP 1건**, 나머지 폐기. EQP 없으면 하류 결과 유지 | 연속 Takeoff에서도 자체 루프 ING 오탐 방지(구버전 버그 수정). 단일 최단 EQP 전제 | `MainLineTraceHelper.IsMainLineTofChaseResult` = EQP + MAIN + vent/vac/fore* + Steps에 Takeoff → 연결정보상이에서 S.Tag≠T.Tag 검사 | `TraceAlgorithm.MainLineTakeoff.cs`, `MainLineTraceHelper.cs` |
| 3 | SP-TOF-DEFAULT | Trace 엔진 | MainLine·Water 아님 | Takeoff에서 종료. `AreRelated(takeoff.Tag, startEquipTag)`로 Match/Mismatch | STATUS=TOF | 연결정보상이: S.Tag vs T.Tag(Damper[…]) | `TraceAlgorithm.cs` |
| 4 | SP-CONT-RESOLVE | 공통 해석 | Water·MainLine continuation | (1) `Takeoff.PipeId`가 유효 Pipe면 그 PipeId를 다음 Outlet. (2) 아니면 TakeoffId를 Outlet으로 갖는 **부모 Pipe**의 다른 Outlet 중 미방문 → 다른 Takeoff / Pipe / POC | continuation 실패 시 ING | — | `TryResolveTakeoffContinuationPoint` (Water 파일) |
| 5 | SP-TAG-MATCH | Tag 비교 | 검색·검수·TOF Match | 정확일치 · 양방향 포함 · `Damper[a,b]` 대괄호 unwrap · 콤마/세미콜론 **토큰 교집합**(Scrubber `a,b`↔`a`) · 레거시 substring | 오탐 감소 | 설비정보상이·연결정보상이·TOF Match | `EquipmentTagMatcher.cs` |
| 6 | SP-GCS-EQP-SKIP | 검수 예외 | 설비정보상이 | Start 또는 Target **SubDivision1에 GCS**면 Tag 상이 검사 **제외** | GCS Stick 등 오탐 방지 | `EquipmentInfoMismatchRule` | 동명 Rule |
| 7 | SP-INOUT-SKIP | 검수 예외 | 연결정보상이 EQP | Start/Target Information이 IN/OUT이면 EQP 연결상이 **제외** | — | `ConnectionInfoMismatchRule` | 동명 |
| 8 | SP-UT-VOC | 검수 VOC | UT상이 | NOZ: IWW1↔FWW, IWW2↔NFW, CMP exhaust↔폐수, GCS SN2↔GN2, GN2↔PN2, CMP Main Drain→Nozzle PASS 등. TOF: Diff Pump GN2 Exhaust PASS; IMP+GN2+T.UT≠Exhaust면 FAIL. EQP: FORE-LINE/By Pass Connected UT 계열 검사. VENT/FORE/VAC 계열끼리 Connected UT는 동의어. `UtMapping.csv` 그룹 맵 | 예외대상이름이면 전체 스킵 | `UtilityMismatchRule` | 동명 + UtMapping.csv |
| 9 | SP-POCUT | 검수 | POCUT상이 · STATUS=NOZ | PZ&lt;5400: GO2→O2 상이. PZ≥5400: PO2→O2 상이 | 층별 O2 매핑 | `PocUtMismatchRule` | 동명 |
| 10 | SP-FIXRESOLVE | 검수 | FixResolve · EQP | Division에 Equipment 없음, 또는 동일 StartPoc 분기 1개이고 S.GUID=T.GUID | 자기회귀/비설비 | `FixResolveRule` | 동명 |
| 11 | SP-HOOKUP | Hookup | Exhaust는 Sub1 무관. Vac는 Main/Sub. DDW는 module·poc no 대조 생략 | Expected Hookup vs DynProps (파이프라인 외 고정 Rule). DDW 값은 `HookNumber`. 접두는 vac `tag_FORE LINE`, exhaust `tag_EXHAUST_utility_sub1` | MISSING/MISMATCH 등. DDW Poc 시트는 `훅업넘버 미입력`/`불일치`/`동일배관 훅업넘버상이`/`훅업넘버 중복` | `HookupValidationService`, DDW는 `TraceValidator.ApplyDdwHookupIssue`와 `ApplyDdwHookupDuplicates` | 동명 |
| 12 | SP-BLIND-FLANGE-CAP | Trace 엔진 (S5D·DDW) | Name 또는 QCode에 **blind**와 **flange** 동시 포함. DDW는 `DISPLAY_NM`(예: `blind-mf-flange_sus_nw100`)을 Name/QCode에 둠. `INSTANCE_NM`만 보면 `bulk-060` → Loop ING | `IsCapName`(Name+QCode) → **CAP**. ING 사후보정도 Name/QCode | 구 캐시는 Admin **DDW Cache 재생성** 필요 | Cap 종단 | `DdwSql` Name=DISPLAY_NM 우선, `DdwCapRule` |

---

## 3. Water vs MainLine 차이

| 항목 | Water | MainLine (VOC-1) |
|------|-------|------------------|
| 판정 키 | Utility**Group**에 water | Sub1에 MAIN + Utility**Name**에 vent/vac/fore* |
| Takeoff에서 종료? | 미방문 하류가 없으면 TOF | 아니오 |
| 형제 BFS 큐 | 유지 | **Clear (폐기)** |
| 종료 후 결과 필터 | 없음(다수 경로 가능) | EQP 있으면 **최단 1건만** |
| 재방문 Takeoff | 소멸(결과 없음) | 동일 |
| continuation 없음 | TOF | ING |
| 검수 포인트 | 하류 STATUS 기준 | EQP+TOF경유 시 Tag 연결정보상이 강화 |

---

## 4. continuation Outlet 해석 순서

1. `TakeoffData.PipeId`가 캐시에 있고 아직 방문하지 않은 배관이면 다음 진입점 = 그 PipeId. 이미 지나온 배관이면 하류가 아니다.
2. 아니면 TakeoffId가 Outlet인 부모 Pipe의 Outlet1/2/3 중
   - 자기 Takeoff / 방문 노드 제외
   - 다른 Takeoff → 그 ID
   - Pipe → 그 PipeId
   - POC → 그 InstanceId
3. Water는 모두 실패하면 TOF. MainLine은 Broken(ING)

---

## 5. 운영 시 확인 팁

| 현상 | 의심 |
|------|------|
| Water인데 댐퍼에서 ING | 미방문 하류가 없는데 ING로 남긴 옛 분기. 지금은 TOF |
| MAIN vent인데 TOF로 끝남 | Sub1에 MAIN 없음, 또는 UT명에 vent/vac/fore* 미포함 |
| MainLine이 자꾸 ING | continuation PipeId 미연결, 또는 EQP 미도달 |
| MainLine EQP는 맞는데 다른 분기 결과 사라짐 | 정상(형제 큐 폐기 + Prefer 최단 EQP) |
| Damper[a,b] vs 설비a 연결상이 오탐 | TagMatcher 미적용 경로인지 확인(구 로직) |
| 상세 로그 | `EnableDetailedDebug=true` → `[Water UT]` / `[MainLine]` 로그 |

---

## 6. 소스 위치

| 파일 | 역할 |
|------|------|
| `PocTrace.Core/Engine/TraceAlgorithm.cs` | Takeoff 분기 우선순위, Prefer 호출 |
| `…/TraceAlgorithm.WaterTakeoff.cs` | Water 계속 추적 + continuation 해석 |
| `…/TraceAlgorithm.MainLineTakeoff.cs` | MainLine 계속 추적 + 큐 Clear + Prefer EQP |
| `…/Validation/MainLineTraceHelper.cs` | 검수용 MainLine(TOF경유 EQP) 판별 |
| `…/Validation/EquipmentTagMatcher.cs` | Scrubber·Damper Tag |
| `…/Validation/Rules/*.cs` | VOC/예외 검수 |

---

## 7. Takeoff size ↔ 연결 Damper POC size (2026-12-23)

GraphCache **v19**. Admin이 캐시를 다시 만들어야 Size가 들어간다. 구 캐시(v18 이하, Size=0)는 이 검사를 건너뛴다. v19 파일을 구 exe가 읽으면 takeoff 레코드가 어긋나므로 Core.dll과 실행 파일을 같이 바꾼다.

| 값 | S5D | DDW |
|----|-----|-----|
| Takeoff size | `TakeoffLog.diameter`는 **m**. 캐시 `TakeoffData.Size` = `ROUND(diameter*1000, 0)` mm. 예: `0.0149999999664`→15, `0.050000074585`→50 | Takeoff POC의 `TB_POCINSTANCES.DIAMETER`(mm). 배관 `diameter1`·훅업 배관 `PipeSizeMm`는 쓰지 않는다 |
| Damper POC size | `pocs.bin` `Size` mm | Damper POC의 `TB_POCINSTANCES.DIAMETER`(mm). `WIDTH`·템플릿 구경은 쓰지 않는다 |
| 연결 Damper POC | Takeoff `PipeId` 배관 끝점이 Damper POC이면 그 POC. 아니면 Damper POC `Outlet`이 TakeoffId 또는 PipeId | Damper POC `Outlet`이 Takeoff 배관 id(`TakeoffId`) |

양쪽 Size가 0보다 크고 mm 정수가 다르면 `연결정보상이`. Feedback 예: `[TOF] Damper size:15mm != Takeoff size:50mm`. Tag 상이와 같이 나면 Feedback을 이어 붙인다.
