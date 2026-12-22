# Web 대화용 작은 ONNX 임베딩 실행·반입

이 문서는 **의도 분류만** 임베딩으로 보강하는 방법이다. 검수 숫자·Tag 사실은 계속 GraphCache·Job·검수 기록이 답한다. 현재 Web 코드는 규칙+FuzzySharp만 실행한다.

Cloud VM(Windows, Python 3.12.10)에서 INT8 모델을 CPU로 열어 384차원 벡터를 만들었다. 같은 시험에서 짧은 한국어 문장의 코사인 점수는 의도끼리 너무 가까웠다. **이 모델을 Web 의도 분류에 바로 붙이지 않는다.** 규칙은 그대로 두고, 현장 문장으로 다시 재기 전까지 실행 확인용으로만 둔다.

## 무엇을 고르나

SVDI CPU 2.2GHz, RAM 32GB, GPU 없음. 1회 반입 **500MB**.

| 후보 | 파일 | 크기 | 용도 |
|------|------|------|------|
| **권장** `paraphrase-multilingual-MiniLM-L12-v2` INT8 | `onnx/model_quint8_avx2.onnx` | 118,453,870 bytes | 한·중·영 문장 벡터. Intel AVX2 |
| 같은 모델 FP32 | `onnx/model.onnx` | 470,301,610 bytes | INT8이 안 열릴 때만 |
| 런타임 | `onnxruntime` 1.32.0 Windows x64 | 16,698,767 bytes (cp312) | Python에서 ONNX 실행 |

임베딩 차원 384. 생성 모델이 아니다. `onnx/` 폴더 전체는 받지 않는다.

노트북 `ai-llm`의 TinyLlama 1.1B Q4, Qwen2.5-0.5B Q4, Ollama, llama.cpp, torch+transformers는 **문장 생성**용이다. 임베딩 1차에 쓰지 않는다.

## 받을 파일 (인터넷 PC)

받은 직후 아래 SHA-256과 대조한다. Cloud VM에서 INT8 모델·토크나이저·아래 wheel을 받아 해시를 확인했다.

### 모델·토크나이저

페이지: https://huggingface.co/sentence-transformers/paraphrase-multilingual-MiniLM-L12-v2/tree/main/onnx

| 파일 | 직접 받기 | bytes | SHA-256 |
|------|-----------|------:|---------|
| `model_quint8_avx2.onnx` | https://huggingface.co/sentence-transformers/paraphrase-multilingual-MiniLM-L12-v2/resolve/main/onnx/model_quint8_avx2.onnx | 118453870 | `98a01d88b7de996cdea58c32ca71208c09968d143798814b2ea09d3439dc334f` |
| `model.onnx` (예비) | https://huggingface.co/sentence-transformers/paraphrase-multilingual-MiniLM-L12-v2/resolve/main/onnx/model.onnx | 470301610 | `10f7a088420252b26caf819236ca2c9d2987afd0fc06fec7553b542a5655a05a` |
| `tokenizer.json` | https://huggingface.co/sentence-transformers/paraphrase-multilingual-MiniLM-L12-v2/resolve/main/tokenizer.json | 9081518 | `2c3387be76557bd40970cec13153b3bbf80407865484b209e655e5e4729076b8` |
| `sentencepiece.bpe.model` | https://huggingface.co/sentence-transformers/paraphrase-multilingual-MiniLM-L12-v2/resolve/main/sentencepiece.bpe.model | 5069051 | `cfc8146abe2a0488e9e2a0c56de7952f7c11ab059eca145a0a727afce0db2865` |
| `tokenizer_config.json` | https://huggingface.co/sentence-transformers/paraphrase-multilingual-MiniLM-L12-v2/resolve/main/tokenizer_config.json | 526 | `5036ea374ffedd706e3bef33e2e0d6953cb868ef8a490e76e32ba0faa37a6b9b` |
| `special_tokens_map.json` | https://huggingface.co/sentence-transformers/paraphrase-multilingual-MiniLM-L12-v2/resolve/main/special_tokens_map.json | 239 | `378eb3bf733eb16e65792d7e3fda5b8a4631387ca04d2015199c4d4f22ae554d` |
| `config.json` | https://huggingface.co/sentence-transformers/paraphrase-multilingual-MiniLM-L12-v2/resolve/main/config.json | 645 | `6300193cb75e01cf80c96decef7187dfb33094d97cc1490b7ead6ff134476e4e` |

FP32 `model.onnx` 해시는 Hugging Face LFS 값이다. Cloud VM은 INT8만 받아 해시를 다시 계산했다.

```
huggingface-cli download sentence-transformers/paraphrase-multilingual-MiniLM-L12-v2 --include "onnx/model_quint8_avx2.onnx" --include "tokenizer.json" --include "sentencepiece.bpe.model" --include "tokenizer_config.json" --include "special_tokens_map.json" --include "config.json" --local-dir MiniLM-L12
```

### Python wheel

SVDI에서 먼저 `python --version`을 확인한다. 아래 예는 **Python 3.12 x64**다. 3.11이면 `cp312`를 `cp311`로 바꾼다. `tokenizers`는 `cp39-abi3`라 3.9 이상에서 같다.

`onnxruntime`만 넣으면 `flatbuffers`가 없어 설치가 멈춘다. `tokenizers` 1.0.0은 `encode`가 없어 아래 실행 예와 맞지 않는다. **0.21.4**를 쓰고, `--no-deps`로 설치한다. 의존 `huggingface-hub`는 로컬 `tokenizer.json`을 열 때 필요 없었다.

| 파일 | 받기 | bytes | SHA-256 |
|------|------|------:|---------|
| `onnxruntime-1.32.0-cp312-cp312-win_amd64.whl` | https://files.pythonhosted.org/packages/a9/3e/27039badc39a1b01628b6b40b1ff1bf4a886e6dfb2f311c483606b7c86f7/onnxruntime-1.32.0-cp312-cp312-win_amd64.whl | 16698767 | `efe7456952c243a05a53d5b8732953625144642c2f3989094277f6217f0c0c40` |
| `numpy-2.5.5-cp312-cp312-win_amd64.whl` | https://files.pythonhosted.org/packages/d1/71/b1ce51834c21020d189332979d38ba7350eb6cd7ca8c8ec424a663b0ca6f/numpy-2.5.5-cp312-cp312-win_amd64.whl | 12580189 | `919eb420662b0b4ba34889df503f3d5329775b0c1d5f7e5f5af4fba8315b1e30` |
| `protobuf-7.37.1-cp310-abi3-win_amd64.whl` | https://files.pythonhosted.org/packages/42/58/ad17a11e101083565f338e9d21aa31bff4a10a81cbfec25f3dc6153bee11/protobuf-7.37.1-cp310-abi3-win_amd64.whl | 473735 | `95e9203bdda228df098d4edee78602d00d31939189cddebd488e2c3990834cc8` |
| `flatbuffers-26.12.11-py3-none-any.whl` | https://files.pythonhosted.org/packages/e6/7f/bcc7654037a71c703a330be75a85a76b0b548c8d0edbfe092a662d268724/flatbuffers-26.12.11-py3-none-any.whl | 30962 | `d66fbef33012bcb895eed8254f91ced8c3d5ef4ed6019ae3fe96195edd53e6b3` |
| `packaging-26.4-py3-none-any.whl` | https://files.pythonhosted.org/packages/ba/7b/5504f91c9c2733f693d7759e50ede5d27119d4da7e5836c46d3b5ff81d56/packaging-26.4-py3-none-any.whl | 140049 | `81383611a09c1bc0b08b76e0fd5829d7c6824c65b27a6aee339da133f4233ea2` |
| `tokenizers-0.21.4-cp39-abi3-win_amd64.whl` | https://files.pythonhosted.org/packages/41/f2/fd673d979185f5dcbac4be7d09461cbb99751554ffb6718d0013af8604cb/tokenizers-0.21.4-cp39-abi3-win_amd64.whl | 2507568 | `475d807a5c3eb72c59ad9b5fcdb254f6e17f53dfcbb9903233b0dfa9c943b597` |

목록 페이지: https://pypi.org/project/onnxruntime/#files · https://pypi.org/project/numpy/#files · https://pypi.org/project/tokenizers/0.21.4/#files

`onnxruntime` import가 `DLL load failed`이면 Visual C++ 재배포 패키지 x64가 없다. `C:\Windows\System32\vcruntime140.dll`과 `msvcp140.dll`을 본다.

- 받기: https://aka.ms/vs/17/release/vc_redist.x64.exe
- Cloud VM에서 받은 파일: 25,635,768 bytes, SHA-256 `cc0ff0eb1dc3f5188ae6300faef32bf5beeba4bdd6e8e445a9184072096b713b`
- 설치: `vc_redist.x64.exe /install /quiet /norestart`
- 이 설치 파일도 500MB 안이다. SVDI에 이미 DLL이 있으면 넣지 않는다.

## SVDI 반입 (1회 500MB)

INT8 모델 + 토크나이저 + 위 wheel + VC 재배포 파일을 합쳐도 500MB 안이다. 한 번에 넣어도 되고, 파일마다 나눠도 된다.

1. 인터넷 PC에서 위 파일을 한 폴더에 모은다.
2. 파일마다 이름과 SHA-256을 적는다. 500MB를 넘는 파일만 나눈다. INT8 권장안에는 그런 파일이 없다.
3. 사내 반입 경로로 SVDI에 넣는다.
4. 합친 뒤 해시를 다시 계산한다. 다르면 다시 받는다.
5. 공용 위치 초안: `X:\jHOOK\PocTraceAssist\embed\`
   - 모델·토크나이저: `embed\`
   - wheel: `embed\wheels\`
   - `X:\jHOOK\PocTraceData`와 `X:\jHOOK\DailyReport`에 넣지 않는다.
   - 사용자별 복사본을 만들지 않는다.

FP32 `model.onnx` 470MB는 1회 500MB 안이다. wheel까지 같은 통에 넣으면 500MB를 넘을 수 있으니 모델과 작은 파일을 나눈다.

## 노트북 `ai-llm` 33.6GB

이 폴더는 생성 모델용이다. 임베딩 폴더와 섞지 않는다. 목록: TinyLlama 1.1B Q4, Qwen2.5-0.5B Q4, OllamaSetup, llama.cpp CPU, torch CPU + transformers.

1. 노트북에서 파일별 크기를 잰다. 이 저장소에는 그 폴더가 없어 개별 크기는 확인하지 못했다.
2. 500MB 이하 파일은 그대로 옮긴다.
3. 500MB를 넘는 파일만 490MB 조각으로 나눈다. 조각 이름에 원래 파일명·순번·전체 조각 수를 넣는다.
4. SVDI에서 조각을 이름 순으로 이어 붙인 뒤 원래 파일의 SHA-256과 대조한다.
5. GGUF·llama.cpp는 `X:\jHOOK\PocTraceAssist\llm\`에 둔다.

폴더 전체를 한 덩어리로 묶으면 33.6GB ÷ 500MB라서 약 70회가 된다. 파일 단위가 횟수를 줄인다. TinyLlama Q4와 torch 묶음은 500MB를 넘을 수 있다. Qwen2.5-0.5B Q4는 보통 그 아래다. 실제 값은 노트북에서 잰다.

인터넷 없이 노트북 torch로 MiniLM ONNX를 만들 수는 있다. 가중치가 노트북에 없으면 외부망에서 받아야 한다. 외부망이 되면 Hugging Face의 INT8 파일을 받는 편이 단순하다. 직접 만든 ONNX는 위 공개 해시와 다를 수 있으니 만든 파일의 SHA-256을 따로 적는다.

## SVDI에서 실행

Python은 허가 설치 목록에 있다. pip 인터넷은 쓰지 않는다. 실행은 각 사용자 PC다. 모델만 공용 폴더에서 읽는다.

```
python -m pip install --no-index --find-links X:\jHOOK\PocTraceAssist\embed\wheels onnxruntime numpy protobuf flatbuffers packaging
python -m pip install --no-deps --no-index X:\jHOOK\PocTraceAssist\embed\wheels\tokenizers-0.21.4-cp39-abi3-win_amd64.whl
python -c "import onnxruntime as ort; print(ort.get_available_providers())"
```

`CPUExecutionProvider`가 보이면 된다.

실행 확인용 스크립트. 질문 하나를 벡터로 만들고, 예문과의 코사인만 출력한다. Web은 이 결과를 쓰지 않는다.

```python
import numpy as np
import onnxruntime as ort
from tokenizers import Tokenizer

root = r"X:\jHOOK\PocTraceAssist\embed"
tok = Tokenizer.from_file(root + r"\tokenizer.json")
tok.enable_truncation(max_length=128)
sess = ort.InferenceSession(
    root + r"\model_quint8_avx2.onnx",
    providers=["CPUExecutionProvider"])

def embed(text):
    enc = tok.encode(text)
    ids = np.array([enc.ids], dtype=np.int64)
    mask = np.array([enc.attention_mask], dtype=np.int64)
    feeds = {
        "input_ids": ids,
        "attention_mask": mask,
        "token_type_ids": np.zeros_like(ids),
    }
    hidden = sess.run(None, feeds)[0]
    weight = mask.astype(np.float32)[:, :, None]
    vec = (hidden * weight).sum(axis=1) / np.clip(weight.sum(axis=1), 1e-9, None)
    vec = vec[0]
    return vec / np.linalg.norm(vec)

q = embed("캐시 상태 알려줘")
ex = embed("캐시 올라왔어")
print(float(np.dot(q, ex)))
```

모델 입력은 `input_ids`, `attention_mask`, `token_type_ids`다. 출력은 `last_hidden_state`다. attention mask로 평균 내고 L2 정규화한다. 최대 128토큰.

Cloud VM에서 같은 방식으로 `ChatAssist` 예문과 비교한 결과:

| 질문 | 1위 | 점수 | 2위와 차이 |
|------|-----|------|-----------|
| 캐시 상태 알려줘 | cache | 1.000 | 0.046 |
| 캐쉬 올라왔냐 | cache | 0.985 | 0.014 |
| 불량 몇 대야 | count | 1.000 | 0.330 |
| 작업 몇 퍼센트야 | license | 0.920 | 0.002 |
| 미배치 뭐 있어 | progress | 0.959 | 0.002 |
| 오늘 날씨 | progress | 0.617 | 0.008 |

예문과 글자가 같으면 1.000이 나온다. 조금만 바꿔도 다른 의도가 1위가 되고, 무관한 “오늘 날씨”도 0.617이다. 초안에 있던 기준 0.55는 이 문장들에서 쓸 수 없다. 1위와 2위 차이도 대부분 0.05 아래라 차이 기준도 아직 정하지 않는다.

그래서 Web은 계속 키워드 다음 FuzzySharp(70)만 쓴다. 모델 파일이 없어도 지금과 같이 답한다.

메모리: INT8 모델 추론은 이 VM에서 질문 여러 개를 0.1초 안에 끝냈다. SVDI에서 S5D Cache를 올린 뒤 남는 RAM은 재지 않았다. Web 예상 메모리는 Cache 폴더 크기 × `MemoryEstimateFactor` + 300MB다.

## Web에 붙일 때

- 현장 문장으로 1위가 맞고, 2위와 차이가 벌어지는 기준이 나오기 전에는 붙이지 않는다.
- 붙이더라도 `/api/chat` 계약은 유지한다. 임베딩은 의도만 바꾼다.
- 숫자·Tag는 지금처럼 Cache·Job 조회가 반환한다.
- GraphCache 버전, TraceEngine, Admin 경로는 바꾸지 않는다.
- 생성 LLM(Qwen/TinyLlama + llama.cpp)은 그다음이다.

## 아직 확인하지 않은 것

- SVDI Python 버전, AVX2, VC++ DLL
- 반입 후 현장 SHA-256
- S5D Cache 로드 후 남는 RAM
- 노트북 `ai-llm` 파일별 실제 크기
- FP32 `model.onnx`를 Cloud VM에서 다시 받아 해시한 값
- 현장 문장에서 FuzzySharp보다 나은지
