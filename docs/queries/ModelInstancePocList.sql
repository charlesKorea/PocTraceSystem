-- 주어진 model template id 목록의 설비 라이브러리 POC 기본정보.
--
-- 흐름:
--   #ids → TB_MODELTEMPLATES (MODEL_TEMPLATE_ID)
--   → TB_POCTEMPLATES (OWNER_ID = MODEL_TEMPLATE_ID)
--
-- 주의: TB_POCTEMPLATES 에 MODEL_TEMPLATE_ID 열은 없다 (msg 207).
--       라이브러리 소속은 OWNER_ID 로 모델템플릿을 가리킨다.
-- TB_MODELINSTANCES 는 쓰지 않는다.
--
-- Material: TB_MODELTEMPLATES.MATERIAL_ID → TB_MATERIALS.DISPLAY_NM
-- Utility / name / size / XYZ: TB_POCTEMPLATES (+ PIPESIZE)
-- Position: POSX/POSY/POSZ 반올림 없음
--
-- DDW GUID → CONVERT(uniqueidentifier, ...). TRY_CONVERT/TRY_CAST 금지.
-- live: version_sequence < 1000000000.
--
-- ========== Excel A열 넣는 법 ==========
-- 1) A열 model template GUID 복사 → 아래 @guid_list = N' ... ' 안쪽에 붙여넣기.
-- 2) 스크립트 전체 실행.

SET NOCOUNT ON;
SET TRANSACTION ISOLATION LEVEL READ UNCOMMITTED;

-- 0) 조인 키 확인용 (한 번만 보면 됨). OWNER_ID / POS* / CONNECTION_ORDER 존재 여부.
SELECT
    COLUMN_NAME,
    DATA_TYPE,
    CHARACTER_MAXIMUM_LENGTH
FROM remote_monami.monami.INFORMATION_SCHEMA.COLUMNS
WHERE LOWER(TABLE_NAME) = N'tb_poctemplates'
  AND (
        LOWER(COLUMN_NAME) LIKE N'%model%'
     OR LOWER(COLUMN_NAME) LIKE N'%owner%'
     OR LOWER(COLUMN_NAME) LIKE N'%template%'
     OR LOWER(COLUMN_NAME) LIKE N'%pos%'
     OR LOWER(COLUMN_NAME) LIKE N'%order%'
     OR LOWER(COLUMN_NAME) LIKE N'%pipe%'
     OR LOWER(COLUMN_NAME) LIKE N'%util%'
     OR LOWER(COLUMN_NAME) LIKE N'%equip%'
     OR LOWER(COLUMN_NAME) LIKE N'%material%'
  )
ORDER BY ORDINAL_POSITION;

IF OBJECT_ID('tempdb..#ids') IS NOT NULL DROP TABLE #ids;
CREATE TABLE #ids (
    template_id uniqueidentifier NOT NULL PRIMARY KEY
);

-- ▼ Excel A열 model template GUID (한 줄에 하나)
DECLARE @guid_list nvarchar(max) = N'
00000000-0000-0000-0000-000000000000
';

SET @guid_list = REPLACE(@guid_list, NCHAR(13) + NCHAR(10), NCHAR(10));
SET @guid_list = REPLACE(@guid_list, NCHAR(13), NCHAR(10));
SET @guid_list = REPLACE(@guid_list, N'{', N'');
SET @guid_list = REPLACE(@guid_list, N'}', N'');

;WITH raw_lines AS (
    SELECT LTRIM(RTRIM(T.c.value(N'.', N'nvarchar(100)'))) AS guid_text
    FROM (
        SELECT CONVERT(xml, N'<r><i>' + REPLACE(@guid_list, NCHAR(10), N'</i><i>') + N'</i></r>') AS x
    ) AS X
    CROSS APPLY X.x.nodes(N'/r/i') AS T(c)
),
clean AS (
    SELECT guid_text
    FROM raw_lines
    WHERE LEN(guid_text) = 36
      AND guid_text NOT LIKE N'%[^0-9A-Fa-f-]%'
      AND guid_text <> N'00000000-0000-0000-0000-000000000000'
)
INSERT INTO #ids (template_id)
SELECT DISTINCT CONVERT(uniqueidentifier, guid_text)
FROM clean;

SELECT COUNT(1) AS id_count FROM #ids;

SELECT
    CONVERT(nvarchar(36), CONVERT(uniqueidentifier, mt.MODEL_TEMPLATE_ID)) AS model_template_id,
    -- 1. Model name
    COALESCE(
        NULLIF(LTRIM(RTRIM(CONVERT(nvarchar(512), mt.DISPLAY_NM))), N''),
        LTRIM(RTRIM(CONVERT(nvarchar(512), mt.MODEL_TEMPLATE_NM)))
    ) AS model_name,
    -- 2. Poc order (템플릿에 CONNECTION_ORDER 없으면 이름 순 번호)
    ROW_NUMBER() OVER (
        PARTITION BY CONVERT(uniqueidentifier, mt.MODEL_TEMPLATE_ID)
        ORDER BY LTRIM(RTRIM(CONVERT(nvarchar(512), pt.POC_TEMPLATE_NM)))
    ) AS poc_order,
    -- 3. Poc name
    LTRIM(RTRIM(CONVERT(nvarchar(512), pt.POC_TEMPLATE_NM))) AS poc_name,
    -- 4. Poc utility
    LTRIM(RTRIM(CONVERT(nvarchar(256), u.UTILITY_NM))) AS poc_utility,
    -- 5. Poc material (모델템플릿 MATERIAL_ID)
    LTRIM(RTRIM(CONVERT(nvarchar(512), mat.DISPLAY_NM))) AS poc_material,
    -- 6. Poc size
    CAST(
        COALESCE(
            NULLIF(CONVERT(float, psz.DIAMETER), 0),
            NULLIF(CONVERT(float, psz.WIDTH), 0),
            0
        ) AS float
    ) AS poc_size,
    -- 7~9. Position (반올림 없음)
    CONVERT(float, pt.POSX) AS poc_position_x,
    CONVERT(float, pt.POSY) AS poc_position_y,
    CONVERT(float, pt.POSZ) AS poc_position_z,
    CONVERT(nvarchar(36), CONVERT(uniqueidentifier, pt.POC_TEMPLATE_ID)) AS poc_template_id
FROM remote_monami.monami.dbo.TB_MODELTEMPLATES AS mt WITH (NOLOCK)
INNER JOIN #ids AS ids
    ON ids.template_id = CONVERT(uniqueidentifier, mt.MODEL_TEMPLATE_ID)
INNER JOIN remote_monami.monami.dbo.TB_POCTEMPLATES AS pt WITH (NOLOCK)
    -- MODEL_TEMPLATE_ID 열 없음. OWNER_ID = 모델템플릿 id.
    ON CONVERT(uniqueidentifier, pt.OWNER_ID) = CONVERT(uniqueidentifier, mt.MODEL_TEMPLATE_ID)
   AND pt.version_sequence < 1000000000
   AND LTRIM(RTRIM(CONVERT(nvarchar(32), pt.EQUIPMENT_YN))) = N'1'
LEFT JOIN remote_monami.monami.dbo.TB_MATERIALS AS mat WITH (NOLOCK)
    ON mat.MATERIAL_ID = mt.MATERIAL_ID
   AND mat.version_sequence < 1000000000
LEFT JOIN remote_monami.monami.dbo.TB_UTILITIES AS u WITH (NOLOCK)
    ON u.UTILITY_ID = pt.UTILITY_ID
   AND u.version_sequence < 1000000000
LEFT JOIN remote_monami.monami.dbo.TB_PIPESIZE AS psz WITH (NOLOCK)
    ON psz.PIPESIZE_ID = pt.PIPESIZE_ID
   AND psz.version_sequence < 1000000000
WHERE mt.version_sequence < 1000000000
ORDER BY
    model_name,
    model_template_id,
    poc_order,
    poc_name;
