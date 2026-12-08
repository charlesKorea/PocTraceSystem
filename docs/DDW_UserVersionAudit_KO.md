# DDW 사용자·기간 Version 감사 누락 분석

2026-12-08. SSMS에서 `user_name` → `user_id` → `TB_VERSIONS.version_number` → 모델/속성 `version_sequence IN (...)` 조회를 돌렸을 때 **일부 객체가 빠지고**, 빠진 객체는 이후 **다른 사용자(User2)가 좌표 등을 다시 바꾼** 사례.

실행 SQL 팩: `docs/DDW_UserVersionAudit.sql`.

SSMS Msg 156 (`Incorrect syntax near the keyword 'RowCount'`)는 별칭 `AS RowCount`가 예약어여서 났다. 팩은 `StampRowCount`로 고쳤다. 재발 방지는 `.cursor/rules/ddw-sql-legacy-convert.mdc`의 예약어 별칭 규칙을 따른다.

## 1. 핵심 원인

| 사실 | 의미 |
|------|------|
| live 행의 `TB_MODELINSTANCES.VERSION_SEQUENCE` | 그 객체를 **마지막으로** 저장한 작업의 `TB_VERSIONS.VERSION_NUMBER` |
| `instance_id`는 삭제 행을 제외하면 유일에 가깝다 (Q-10 / T06) | 과거 작업자 스탬프를 남기는 **이력 행이 보통 없다**. 제자리 UPDATE로 바뀐다 |
| `WHERE mi.VERSION_SEQUENCE IN (User1 기간의 version들)` | **지금 스탬프가 아직 User1 버전인 객체만** 나온다 |
| User1 작업 뒤 User2가 좌표 변경 | 같은 행의 `VERSION_SEQUENCE`가 User2 버전으로 바뀜 → User1 IN 목록에서 **사라짐** |

이전 쿼리(3923/3931, 9077/9086/9595/9702)는 의도적으로 **현재 스탬프 = 그 버전**인 작업 대상을 뽑는 방식이었다.  
“User1이 그 기간에 한 번이라도 건드린 전체”를 복원하는 쿼리가 아니다.

속성 쪽 `WHERE a.VERSION_SEQUENCE IN (같은 목록)`은 **두 번째 누락 원인**이다. 모델만 User1 버전이고 Tag/건설코드는 다른 버전에서 쓰였으면 속성 열이 비거나, INNER면 행이 빠질 수 있다.

## 2. 의심해 볼 케이스

1. **후속 덮어쓰기 (확인된 케이스)**  
   User1 기간 버전으로 저장 → 이후 User2(또는 동일인 다른 세션)가 좌표·속성 저장 → 현재 `version_sequence`는 후속 버전.
2. **모델만 맞고 속성은 다른 버전**  
   모델 IN 필터와 속성 IN 필터를 동시에 걸면 Tag/Bay/건설코드가 공백.
3. **삭제 후 재생성**  
   옛 행 `version_sequence >= 1000000000`, 새 live 행은 다른 버전. live만 보면 옛 User1 스탬프는 안 보인다. T06으로 live+deleted 동시 존재 여부를 본다.
4. **기간으로 고른 `TB_VERSIONS` 목록이 불완전**  
   `LAST_UPDATE` 경계(시·분·타임존), User1의 다른 login/계정, 회사 계정 공유.
5. **작업 대상이 모델이 아님**  
   배관(`TB_PIPEINSTANCES`)·POC만 건드린 작업은 모델 쿼리에 안 나온다.
6. **템플릿/디비전은 live만 조인**  
   템플릿이 나중에 바뀌어도 인스턴스 누락과는 별개. Division GUID 변환 오류는 별도(이미 수정 패턴).

## 3. DDW에서 “완전 복원”의 한계

- live 테이블만으로는 **User1이 과거에 만졌지만 지금 스탬프가 다른 객체 전체 목록**을 만들 수 없다.
- 가능한 것:
  - 지금 스탬프가 User1 기간 버전인 객체 (기존 방식)
  - 삭제 행(`>= 1e9`) 또는 동일 `instance_id` 다중 행에 **User1 버전 스탬프가 남아 있는** 경우 (T06/감사 SQL B·C)
  - **누락으로 의심되는 InstanceId/Tag를 넣고** 현재 버전·작업자·시각을 증명하는 진단
- 불가능한 것(감사 로그/별도 이력 DB 없이):  
  User2가 제자리 UPDATE한 뒤, User1 스탬프가 어디에도 안 남은 객체를 자동으로 전부 찾아내기

## 4. 권장 절차

1. SQL 팩 **A**: `user_name` → `user_id`
2. **B**: 기간 → `version_number` 목록 (이게 예전 “두 군데 IN”에 넣던 값)
3. **C**: 그 버전으로 **지금** 찍힌 live 모델 건수
4. **D**: 누락 InstanceId(또는 Tag) 진단 — 현재 `version_sequence` / User2 이름 / `last_update`
5. **E**: 삭제·다중 행에 User1 버전이 남았는지
6. **F**: 추출 — 모델은 User1 버전(또는 확장 모드), 속성은 **live 최신**과 **User1 버전 속성**을 나란히
7. 고객에게는 “기간 작업자 = 현재 스탬프”와 “이후 타인이 수정한 객체는 목록에서 빠짐”을 같이 설명한다.

## 5. 관련 문서

- `DDW_PocTrace_Design_KO.md` — 배관 작업자 = `version_sequence` ↔ `TB_VERSIONS`
- `DDW_SVDI_Results_KO.md` — Q-10 유일성, D-10 live 임계
- `DDW_Trace_Flow_KO.md` — live `version_sequence < 1000000000`
- `.cursor/rules/ddw-sql-legacy-convert.mdc` — `TRY_CONVERT`/`TRY_CAST` 금지
