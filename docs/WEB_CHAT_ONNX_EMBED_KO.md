# Web 대화용 작은 ONNX 임베딩 실행·반입

이 문서는 **의도 분류만** 임베딩으로 보강하는 방법이다. 검수 숫자·Tag 사실은 계속 GraphCache·Job·검수 기록이 답한다. 현재 Web 코드는 아직 규칙+FuzzySharp만 실행한다. 이 문서는 다음 단계 반입·실행 절차다.

## 무엇을 고르나

SVDI CPU 2.2GHz, RAM 32GB, GPU 없음. 1회 반입 **500MB**.

| 후보 | 파일 | 크기 | 용도 |
|------|------|------|------|
| **권장** `paraphrase-multilingual-MiniLM-L12-v2` INT8 | `onnx/model_quint8_avx2.onnx` | 약 118MB | 한·중·영 문장 벡터. SVDI Intel CPU |
| 같은 모델 FP32 | `onnx/model.onnx` | 약 470MB | INT8이 안 열릴 때만. 500MB 한 번에 들어감 |
| 런타임 | `onnxruntime` Windows x64 wheel | 약 12~17MB | Python에서 ONNX 실행 |

임베딩 차원 384. 질문 문장과 의도 예문 벡터의 코사인 유사도로 의도만 고른다. 생성 모델이 아니다.

노트북 `ai-llm` 폴더의 TinyLlama 1.1B Q4, Qwen2.5-0.5B Q4, Ollama, llama.cpp, torch+transformers는 **문장 생성**용이다. 임베딩 1차 후보가 아니다. torch로 같은 MiniLM을 돌릴 수는 있으나 SVDI RAM·반입량이 ONNX보다 크다.

## 받을 파일 (인터넷 PC)

한 저장소만 받는다. `onnx/` 폴더 전체(약 2.59GB)는 받지 않는다.

1. 모델  
   - 페이지: https://huggingface.co/sentence-transformers/paraphrase-multilingual-MiniLM-L12-v2/tree/main/onnx  
   - INT8 AVX2: https://huggingface.co/sentence-transformers/paraphrase-multilingual-MiniLM-L12-v2/resolve/main/onnx/model_quint8_avx2.onnx  
   - FP32 예비: https://huggingface.co/sentence-transformers/paraphrase-multilingual-MiniLM-L12-v2/resolve/main/onnx/model.onnx  
2. 토크나이저·설정 (같은 모델 루트, 수 MB)  
   - https://huggingface.co/sentence-transformers/paraphrase-multilingual-MiniLM-L12-v2/resolve/main/tokenizer.json  
   - https://huggingface.co/sentence-transformers/paraphrase-multilingual-MiniLM-L12-v2/resolve/main/sentencepiece.bpe.model  
   - https://huggingface.co/sentence-transformers/paraphrase-multilingual-MiniLM-L12-v2/resolve/main/tokenizer_config.json  
   - https://huggingface.co/sentence-transformers/paraphrase-multilingual-MiniLM-L12-v2/resolve/main/special_tokens_map.json  
   - https://huggingface.co/sentence-transformers/paraphrase-multilingual-MiniLM-L12-v2/resolve/main/config.json  
3. Python 런타임. SVDI에 깔린 Python 버전과 **같은** `cp3x` wheel을 받는다. 인터넷 PC에서 먼저 `python --version`을 확인한다.  
   - 목록: https://pypi.org/project/onnxruntime/#files  
   - 예: Python 3.12 x64  
     https://files.pythonhosted.org/packages/a9/3e/27039badc39a1b01628b6b40b1ff1bf4a886e6dfb2f311c483606b7c86f7/onnxruntime-1.32.0-cp312-cp312-win_amd64.whl  
   - 토크나이저용 `tokenizers` 또는 `sentencepiece` wheel도 같은 Python 버전으로 받는다.  
     https://pypi.org/project/tokenizers/#files  
     https://pypi.org/project/sentencepiece/#files  
4. 받은 직후 SHA-256을 적어 둔다. Hugging Face 파일 페이지의 SHA256과 대조한다.

`huggingface-cli download`를 써도 된다. 받을 파일만 지정한다.

```
huggingface-cli download sentence-transformers/paraphrase-multilingual-MiniLM-L12-v2 --include "onnx/model_quint8_avx2.onnx" --include "tokenizer.json" --include "sentencepiece.bpe.model" --include "tokenizer_config.json" --include "special_tokens_map.json" --include "config.json" --local-dir MiniLM-L12
```

## SVDI 반입 (1회 500MB)

권장 묶음은 INT8 모델 + 토크나이저 + wheel이라 500MB 안에 들어간다. 그래도 조각마다 파일명·순번·전체 SHA-256을 적는다.

1. 인터넷 PC에서 위 파일을 한 폴더에 모은다.
2. 500MB를 넘으면 zip을 나눈다. INT8 권장안은 보통 1회다.
3. 사내 반입 경로로 SVDI에 넣는다.
4. 합친 뒤 해시를 다시 계산한다. 다르면 다시 받는다.
5. 공용 위치 초안: `X:\jHOOK\PocTraceAssist\embed\`
   - `X:\jHOOK\PocTraceData`에 넣지 않는다.
   - `X:\jHOOK\DailyReport`에 넣지 않는다.
   - 사용자별 복사본을 만들지 않는다.

FP32 `model.onnx` 470MB도 1회 500MB 안이다. 토크나이저를 같은 통에 넣으면 넘칠 수 있으니 모델과 작은 파일을 나눈다.

노트북 `ai-llm` 33.6GB를 SVDI로 옮길 때도 파일마다 500MB 제한을 지킨다. GGUF는 llama.cpp용으로 `X:\jHOOK\PocTraceAssist\llm\`에 두고, 임베딩 폴더와 섞지 않는다.

## 인터넷 없이 노트북에서 준비

노트북에 이미 torch CPU + transformers가 있으면, 인터넷 PC 대신 노트북에서 ONNX를 만들 수 있다. 노트북이 외부망이면 Hugging Face에서 바로 받는 편이 단순하다.

노트북에서 내보낼 때:

1. `ai-llm`의 transformers로 MiniLM을 연다. 모델 가중치가 노트북에 없으면 외부망에서 받아야 한다.
2. `optimum` 또는 `torch.onnx.export`로 ONNX를 만든다. optimum wheel도 오프라인이면 미리 받아 둔다.
3. 가능하면 INT8로 양자화한다. 만든 파일의 SHA-256을 적는다.
4. 이후 반입은 위 SVDI 절차와 같다.

노트북의 TinyLlama·Qwen GGUF를 임베딩 모델로 쓰지 않는다. 그 파일은 나중에 생성 문장을 다듬을 때만 본다.

## SVDI에서 실행

Python은 허가 설치 목록에 있다. pip 인터넷은 쓰지 않는다.

```
python -m pip install --no-index --find-links X:\jHOOK\PocTraceAssist\embed\wheels onnxruntime tokenizers
```

실행 위치는 각 사용자 PC다. 모델 파일만 공용 폴더에서 읽는다. 추론 포트는 그 세션의 `127.0.0.1`만 연다.

동작 순서:

1. 질문과 의도 예문(지금 `ChatAssist` Examples)을 같은 토크나이저로 자른다. 최대 128 토큰.
2. ONNX 입력 `input_ids`, `attention_mask`를 넣는다. 모델에 `token_type_ids`가 있으면 0으로 채운다.
3. 출력 토큰 벡터를 attention mask로 평균 내고 L2 정규화한다.
4. 질문 벡터와 각 의도 예문 벡터의 코사인 유사도를 구한다.
5. 최고 점수가 기준(초안 0.55) 미만이면 기존 규칙+FuzzySharp 결과를 쓴다.
6. 고른 의도의 숫자·Tag는 지금처럼 Cache·Job 조회가 반환한다.

확인:

```
python -c "import onnxruntime as ort; print(ort.get_available_providers())"
```

`CPUExecutionProvider`가 보이면 된다. 모델이 없거나 Python이 없으면 Web은 지금 규칙형으로 답한다.

메모리: INT8 모델은 대략 수백 MB다. S5D Cache를 올린 뒤 남는 RAM을 먼저 본다. Web 예상 메모리는 Cache 폴더 크기 × `MemoryEstimateFactor` + 300MB다.

## Web에 붙일 때

- `/api/chat` 계약은 유지한다. 임베딩은 의도만 바꾼다.
- 모델 경로를 exe.config에 두고, 파일이 없으면 FuzzySharp로 돌아간다.
- GraphCache 버전, TraceEngine, Admin 경로는 바꾸지 않는다.
- 생성 LLM(Qwen/TinyLlama + llama.cpp)은 임베딩으로 부족한 문장이 남은 다음이다.

## 아직 확인하지 않은 것

- SVDI Python 버전과 AVX2 지원
- 받은 ONNX·wheel의 현장 SHA-256
- S5D Cache 로드 후 남는 RAM
- INT8 모델이 현장 문장에서 FuzzySharp보다 나은지
