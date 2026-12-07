# S5D/DDW 캐시 용량과 경계정보 검토

## 결론

- 현재 용량만으로 S5D 캐시에 불필요 데이터가 많다고 단정할 수 없다. S5D X1은 `ConnectionPointInstanceLog`만 약 270만 건이라는 코드 주석이 있고, DDW X2-M은 설계 진행량이 작다. 먼저 파일 크기가 아니라 **건수와 레코드당 바이트**를 비교해야 한다.
- 다만 현재 바이너리는 반복 문자열을 매 행 저장하고, S5D Pipe마다 연결 여부와 무관하게 끝점 슬롯 3개를 저장한다. 이 두 항목은 데이터 손실 없이 줄일 수 있는 우선 후보다.
- 설계 밀집도에는 모든 객체의 상세 경계상자를 메인 GraphCache에 추가하지 않는다. **정확한 AABB를 별도 공간 캐시(sidecar)에 타일 단위로 저장**하고 필요할 때만 읽는다.
- 밀집도 화면만 필요하면 개별 AABB보다 **희소 2D/3D 타일 집계(배관 수, 길이, 점유 부피)**가 훨씬 작고 빠르다. 상세 객체 조회가 필요할 때만 AABB sidecar와 packed R-tree를 함께 사용한다.

## 현재 캐시에서 확인한 사실

`BinaryCacheRepository`는 `nodes.bin`, `pocs.bin`, `pipes.bin`, `takeoffs.bin`, `dynprops.bin`을 분리하지만 각 파일은 압축하지 않는다.

주요 고정 비용은 다음과 같다.

| 구분 | 현재 저장 방식 | 최소 추가 크기 |
|---|---|---:|
| Node 좌표 | `double` X/Y/Z | 24 bytes/Node |
| POC 좌표 | `double` X/Y/Z | 24 bytes/POC |
| S5D Pipe 끝점 | 3개 슬롯, 슬롯당 ID·순서·상태·선택적 대상 ID | 75~123 bytes/Pipe |
| 반복 문자열 | Utility, Module, 사용자, 회사, Division, Tag 등을 행마다 UTF-8 저장 | 값 길이만큼 반복 |

`SqlQueries.GetSelectPocs`의 주석에는 X1 POC가 2,709,774건으로 적혀 있다. 이 수량이면 POC 좌표 24 bytes만 약 62 MiB다. GUID와 문자열까지 포함한 `pocs.bin` 300 MB는 데이터량만으로도 가능한 범위다.

S5D와 DDW의 직접 용량 비교가 공정하지 않은 이유:

1. X1과 X2-M의 설계 완성도와 객체 수가 다르다.
2. S5D Pipe는 `EnsureThreeS5dSlots()`로 항상 3개 슬롯을 만든다. DDW는 실제 POC 수만 저장한다.
3. S5D는 Log 테이블에서 `OperationType < 2` 행을 직접 읽는다. 동일 ID의 활성 행이 여러 개면 캐시에 중복 저장될 가능성이 있다.
4. 메모리 초기화 때 Node와 Pipe 일부는 ID Dictionary에서 합쳐지지만, 파일을 쓰기 전에는 중복 제거하지 않는다. 실제 중복률을 측정하지 않고 제거하면 최신 행 선택 규칙이 달라질 수 있으므로 바로 변경하면 안 된다.

관련 코드:

- `PocTrace.Core/Infrastructure/Repositories/BinaryCacheRepository.cs`
- `PocTrace.Core/Infrastructure/PipeSectionFormat.cs`
- `PocTrace.Core/Infrastructure/Data/SqlQueries.cs`
- `PocTrace.Core/Infrastructure/Data/S5dGraphQueryProvider.cs`
- `PocTrace.Core/Infrastructure/Data/DdwGraphMapping.cs`
- `PocTrace.Core/Engine/Cache/GraphCacheManager.cs`

## 먼저 추가할 계측

Admin 캐시 작성 로그에 DB·섹션별로 다음 값을 남겨야 실제 낭비를 판정할 수 있다.

- 전체 행 수, 고유 ID 수, 중복 행 수와 중복률
- 파일 bytes, bytes/row
- Pipe 끝점 수의 평균·최대·분포, 빈 슬롯 수
- 문자열 열별 빈 값 비율, 고유 값 수, UTF-8 총 bytes
- POC Owner 고유 수와 Owner당 POC 분포
- 캐시 로드 후 Dictionary 수와 원본 행 수 차이

판정 기준은 `S5D bytes/row`와 `DDW bytes/row`다. 건수 차이를 제거한 뒤에도 S5D가 크면 포맷 낭비이며, 비슷하면 대부분 설계량 차이다.

## 안전한 경량화 순서

### 1. 중복 계측 후 쓰기 전 정규화

현재 런타임이 실제로 선택하는 행과 동일한 규칙을 공용 함수로 만들고, 그 함수 결과만 저장한다. SQL에서 임의로 `DISTINCT`를 넣지 않는다. 최신 행 판단에는 `OPTIME` 등 명시적 순서가 필요하다.

### 2. 저카디널리티 문자열 사전

Utility, Module, 사용자, 회사, Division/Subdivision처럼 반복이 많은 문자열은 섹션별 문자열 표에 한 번만 저장하고 각 행에는 가변길이 정수 index를 저장한다. Tag, Name처럼 고유도가 높은 열은 실측 후 적용한다.

### 3. S5D Pipe 끝점 전용 압축

S5D의 세 슬롯이라는 사실을 섹션 헤더에 기록하면 매 슬롯의 `ConnectionOrder`와 `Resolution`을 반복 저장할 필요가 없다. 빈 슬롯은 3-bit mask로 표현하고 연결된 GUID만 쓴다. DDW의 가변 끝점 포맷은 그대로 유지한다.

### 4. 청크 압축과 지연 로드

파일 전체 GZip은 시작 시 전체 해제가 필요해 피한다. 독립 청크마다 CRC와 압축 길이를 두고 LZ4/Zstd 계열로 압축하면 손상 구간을 식별하고 필요한 청크만 읽을 수 있다. 새 외부 라이브러리를 도입하기 전 문자열 사전과 끝점 포맷 개선 효과를 먼저 측정한다.

공유 캐시는 계속 한 벌만 유지한다. 사용자별·exe별 복사본은 만들지 않는다. 선택 기능 데이터는 같은 공유 폴더의 sidecar로 두고 Web/UI가 동일 파일을 읽는다.

## Boundary box 권고안

### 정확도 원칙

- 중심점 X/Y/Z만으로는 경계상자를 복원할 수 없다. 긴 직관, Elbow, Tee, 회전 설비에서 실제 범위를 과소평가한다.
- 원본 3D 모델 또는 DB가 가진 세계좌표 경계를 사용한다.
- 변환 행렬이 있으면 로컬 경계의 8개 꼭짓점을 세계좌표로 변환한 뒤 AABB를 다시 계산한다.
- 양자화할 때 최소값은 아래로, 최대값은 위로 반올림한다. 그래야 공간 검색에서 누락(false negative)이 없다.

### 저장 구조

메인 `NodeInfo`, `PipeData`, `PocData`에 6개 좌표를 직접 추가하지 않고 다음 별도 파일을 권장한다.

```text
SpatialCache_{db}/
  manifest.bin       단위, 원점, 양자화 간격, 원본 캐시 세대/checksum
  tiles.idx          타일 키, 파일 offset, 개수, 압축 길이
  bounds.bin         타일별 AABB 레코드
  density.bin        선택 사항: 타일별 count/length/occupied-volume
```

- 넓은 범위의 1차 검색: 고정 XY 타일 또는 Morton/Hilbert 순서
- 객체 교차 검색: 정적으로 빌드한 packed R-tree
- 밀집도 지도: 희소 타일 집계
- Octree: 배관처럼 길고 빈 공간이 많은 데이터에는 구조·갱신 비용이 커서 기본안으로 쓰지 않는다.
- OBB: 정밀 충돌검사에는 유리하지만 크기와 계산량이 크다. 밀집도 broad-phase에는 AABB가 적합하다.

OGC 3D Tiles도 bounding volume과 계층적 타일을 분리한다. OBB는 중심 3개와 방향·반길이 행렬 9개, 총 12개 수를 사용한다. 이 방식은 표현력은 좋지만 이 프로젝트에서 수백만 객체에 바로 넣기에는 크다. 2D 위주의 설계 밀집도는 quadtree/XY 타일, 실제 Z 공간 질의가 주가 될 때만 octree를 검토한다.

GraphCache는 Admin이 주기적으로 통째로 발행하는 정적 스냅샷이므로 동적 R-tree보다 packed Hilbert R-tree가 맞다. JTS HPRtree와 Flatbush도 사각형 중심의 Hilbert 순서로 bulk load하고, 자식 연결을 배열 위치로 암시하여 객체 할당과 메모리를 줄인다.

### 예상 크기

객체 ID 16 bytes와 `int32` AABB 6개를 그대로 저장하면 40 bytes/객체다.

```text
예상 raw bytes = 객체 수 × 40
5,000,000개 = 약 191 MiB
```

타일 내 원점을 기준으로 6개 `int16` offset과 4-byte 객체 ordinal을 쓰면 약 16 bytes/객체다.

```text
5,000,000개 = 약 76 MiB + 타일 index
```

단위와 범위를 확인한 뒤 1 mm 또는 10 mm 간격을 선택한다. 기존 좌표가 소수 0.1 단위까지 있다는 이유만으로 경계도 같은 정밀도가 필요한 것은 아니다. 밀집도라면 10 mm, 간섭 후보 검색까지 하면 1 mm부터 검증한다.

## 단계별 도입안

1. 캐시 계측만 추가해 X1과 X2-M의 counts, unique counts, bytes/row를 수집한다.
2. 문자열 사전과 S5D Pipe 끝점 압축을 별도 캐시 버전으로 만들고 이전 버전 읽기를 유지한다.
3. 한 라인의 실제 원본 경계 1만~10만 건으로 `SpatialCache` 시제품을 만든다.
4. 1 m XY 타일 밀집도와 필요 시 Z 구간을 집계한다.
5. 상세 조회가 필요하면 AABB 레코드와 packed R-tree를 추가한다.
6. 효과가 확인된 뒤 전체 라인으로 확장한다.

## 검증 기준

- 원본 객체 수 = 공간 캐시 객체 수(경계가 없는 객체는 사유별 별도 집계)
- 샘플 객체의 원본 8개 꼭짓점이 양자화 AABB 안에 모두 포함
- 원본 엔진의 영역 교차 결과 대비 false negative 0건
- 타일 경계, 음수 좌표, 매우 긴 Pipe, 회전 설비, Elbow/Tee를 별도 시험
- 동일 입력으로 만든 파일의 checksum이 재생성 시 동일
- 손상 청크가 있으면 전체를 잘못 읽지 않고 해당 청크와 세대를 거부
- 기존 Trace 결과와 Excel 결과가 경량화 전후 동일

## 외부 기술 근거

- [OGC 3D Tiles 1.1 Specification](https://docs.ogc.org/cs/22-025r4/22-025r4.pdf): bounding volume 종류, quadtree/octree implicit tiling
- [LocationTech JTS HPRtree](https://github.com/locationtech/jts/blob/master/modules/core/src/main/java/org/locationtech/jts/index/hprtree/HPRtree.java): 정적 Hilbert-packed R-tree와 배열 기반 계층
- [Flatbush](https://github.com/mourner/flatbush/): 수백만 정적 사각형용 packed Hilbert R-tree, 단일 ArrayBuffer 저장
- [Bullet Quantized BVH](https://github.com/bulletphysics/bullet3/blob/63c4d67e/src/BulletCollision/BroadphaseCollision/btQuantizedBvh.h): 최소값 하향·최대값 상향의 보수적 양자화
- [Quantized BVH 연구](https://arxiv.org/pdf/1901.08088): 낮은 정밀도 AABB가 원본을 완전히 포함해야 false negative가 없고, 양자화 오차는 false positive 증가와 맞바뀐다는 분석
