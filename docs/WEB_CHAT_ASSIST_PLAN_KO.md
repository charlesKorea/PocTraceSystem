# Web 대화 패널 1차 구현과 이후 계획

확정 범위는 **PocTrace Web만**이다. Daily Report는 로컬 API가 없어 이번 범위에서 뺀다.

## 1차에서 구현한 것

- 화면: `index.html` 작업면 오른쪽 열 `#chatDock`. Pipe 검수에서 `#workSide`가 숨겨져도 그 열을 대화가 채운다.
- API: `POST /api/chat` 본문 `{ text, lang, jobId }`. 라이선스가 없으면 기존처럼 403.
- 의도: 키워드 우선, 안 맞으면 **FuzzySharp 2.0.2** `TokenSetRatio` + `PreprocessMode.None`. 한글·중문을 기본 전처리가 지우지 않게 직접 `Normalize`한다.
- 사실: GraphCache, 끝난 Trace/Batch Job, 검수 기록, 도움말, 라이선스만 읽는다. 모델이 숫자를 만들지 않는다.
- 조회는 메모리 Cache만 본다. `EnsureCacheReady`를 부르지 않아 다른 Job이 돌아도 대화가 막히지 않는다. Trace를 새로 시작하지 않는다.
- 대화 기록은 브라우저 메모리만. `Y:` 공용 이력에 쓰지 않는다.

지원 질문: Cache 상태·48시간, 진행 중 Job, FAIL·미배치·미설계, PASS/FAIL 수량, Tag/건설코드 조회, Tag 이슈, 저장 위치, 사용법, 검수 기록, 라이선스. 그 외는 “답할 수 없습니다”.
답에는 Sub1/Sub2, BIM, ERR, 배관 길이, Feedback 줄을 붙인다. 브라우저는 마지막 Tag와 목록을 기억하고 “그 설비”, “첫 번째 설비”를 받는다. 답 아래 후속 칩이 있다.

코드: `PocTrace.Web/ChatAssist.cs`, `PortalService.AnswerChat`, `PortalServer` `POST /api/chat`.

FuzzySharp는 Costura로 `PocTrace.Web.exe` 안에 들어간다. 공유 폴더에 `FuzzySharp.dll`을 두지 않는다. 남아 있으면 exe 안쪽보다 먼저 열린다.

## FuzzySharp 오프라인 NuGet (메일 반입)

인터넷 PC에서 받은 뒤 회사 인트라넷 메일로 보낸다. 파일 크기는 약 **150KB**라 1회 10MB 한도 안에 들어간다.

| 항목 | 값 |
|------|-----|
| 패키지 | FuzzySharp **2.0.2** |
| 패키지 페이지 | https://www.nuget.org/packages/FuzzySharp/2.0.2 |
| 직접 다운로드 | https://www.nuget.org/api/v2/package/FuzzySharp/2.0.2 |
| 파일명 | `FuzzySharp.2.0.2.nupkg` |
| 크기 | 153760 bytes |
| SHA-256 | `1AE5AA54EA3E006F0C4AF21BBAC2CF8CA7C9150449852489F5E1969634C103F7` |
| 대상 프레임워크 | Web은 .NET Framework 4.8. 패키지 안 `lib\net461\FuzzySharp.dll`을 쓴다. 의존 NuGet은 없다 |

인트라넷 빌드 PC:

1. `FuzzySharp.2.0.2.nupkg`를 `C:\OfflineDev\nuget-packages`에 둔다. `nuget.config`의 `OfflineDev`와 `globalPackagesFolder`가 이 폴더다.
2. Visual Studio 또는 MSBuild로 `PocTrace.Web`을 restore/build 한다.
3. 산출 `PocTrace.Web.exe`와 같은 빌드 `PocTrace.Core.dll`, `wwwroot` 전체를 공유 폴더에 둔다. Admin은 계속 `D:\PocAdmin`.

이 Cloud VM의 SHA-256은 위 값과 같다. 인트라넷에서 받은 파일 해시를 대조한다.

## 1차에서 빼 둔 것

- 로컬 LLM, ONNX 임베딩, Python 추론 프로세스
- Daily Report 질의
- Spare·Twin 상세 질의 (Admin 화면 결과 객체가 대화 계약에 없음)
- Trace/Matching 자동 실행, DB 쓰기
- `history.html` 대화 열
- GraphCache 버전 상향, TraceEngine 재작성

## 다음: ONNX 임베딩

실행·반입: `docs/WEB_CHAT_ONNX_EMBED_KO.md`. SVDI 1회 반입 한도는 **500MB**. 권장 모델은 MiniLM 다국어 INT8 118,453,870 bytes. Cloud VM에서 CPU 실행은 됐으나, 짧은 한국어 문장의 코사인 1위가 틀린 경우가 있어 Web에는 아직 붙이지 않는다. 노트북 `ai-llm`의 TinyLlama·Qwen GGUF·llama.cpp·Ollama·torch는 생성용이며 임베딩 1차에 쓰지 않는다.

## 2차 후보: 문장 이해만 보강

1차 `/api/chat` 계약은 유지한다. 모델이 없거나 메모리가 부족하면 규칙+FuzzySharp로 돌아간다.

사실 조회는 계속 Cache·Job이 한다. 모델은 의도 분류나 짧은 안내 문장만 맡긴다.

### 하드웨어·반입

- 보통 SVDI PC: CPU 2.2GHz, RAM 32GB, GPU 전제 없음.
- 1회 반입 500MB. 넘는 파일만 나눈다. 조각마다 파일명·순번·SHA-256을 적는다. 예전 메일 10MB 기준은 모델 반입에 쓰지 않는다.
- Python은 허가 설치 목록에 있다. pip 인터넷은 전제하지 않는다.
- Web 예상 메모리: Cache 폴더 크기 × `MemoryEstimateFactor`(기본 3.0) + 300MB. S5D Cache를 올린 뒤 남는 RAM을 실측한 다음 모델 크기를 정한다.

### 위치

초안 공용 폴더: `X:\jHOOK\PocTraceAssist\`

- `X:\jHOOK\PocTraceData`에 넣지 않는다. Admin만 캐시를 쓴다.
- `X:\jHOOK\DailyReport`에 넣지 않는다.
- 사용자별 복사본을 만들지 않는다. 파일은 한 벌, 실행은 각 사용자 PC.
- 추론은 그 세션의 `127.0.0.1`만 연다.

### 모델 크기

임베딩 1차 후보는 MiniLM INT8 약 118MB다. 생성 모델은 노트북 `ai-llm`의 Qwen2.5-0.5B Q4·TinyLlama 1.1B Q4이며, 500MB를 넘는 파일만 나눈다. 7B급은 반입 횟수와 응답 시간 때문에 먼저 쓰지 않는다.

반입 대상 초안: 모델 파일, CPU 추론 런타임, 오프라인 Python wheel 또는 ONNX Runtime. Git에는 넣지 않는다.

### 권장 순서

1. 현장 문장 10~20개(한·중)로 1차 키워드·예문을 보강한다.
2. FuzzySharp만으로 부족한 문장이 남으면 작은 임베딩(ONNX)으로 의도만 고른다.
3. 그래도 부족할 때만 공유 폴더 LLM을 붙인다. 숫자는 계속 도구 조회다.

## 현장 확인 (미검증)

이 저장소 Cloud 환경에서는 SVDI 실기동, 실 Cache, 메일 반입을 확인할 수 없다.

- Cache 전/후 질문, 없는 Tag, FAIL 설비, 작업 중 조회
- 2차 권한, 한·중 전환, 좁은 창에서 오른쪽 열
- 기존 Pipe ATM·결과 저장
- 공유 폴더에 `FuzzySharp.dll`이 없는지
- 받은 nupkg SHA-256
