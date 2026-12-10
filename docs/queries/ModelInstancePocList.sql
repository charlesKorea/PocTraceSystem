-- 주어진 model template id 목록의 설비 라이브러리 POC 기본정보.
--
-- 흐름 (DDW_Trace_Flow + DdwSql 캐시 조인 규칙):
--   Excel GUID → #ids.template_id varbinary(16)
--   → TB_MODELTEMPLATES.MODEL_TEMPLATE_ID (binary = binary)
--   → TB_POCTEMPLATES.MODEL_TEMPLATE_ID (binary = binary)
--
-- CONVERT(uniqueidentifier, ...) 는
--   1) Excel 문자열 → varbinary 입력
--   2) 결과 그리드에 GUID 문자열로 보여줄 때
-- 에만 쓴다. 테이블끼리 ID 조인에는 쓰지 않는다 (DdwSql: mt.MODEL_TEMPLATE_ID = mi.MODEL_TEMPLATE_ID).
--
-- TB_MODELINSTANCES 는 쓰지 않는다.
-- Material: TB_MODELTEMPLATES.MATERIAL_ID → TB_MATERIALS.DISPLAY_NM
-- Position: TB_POCTEMPLATES.POSX/Y/Z (반올림 없음)
-- EQUIPMENT_YN 은 필터하지 않고 결과 열로만 둔다 (0이면 행이 다 떨어질 수 있음).
--
-- TRY_CONVERT / TRY_CAST 금지.
-- live: version_sequence < 1000000000.
--
-- ========== Excel A열 넣는 법 ==========
-- 1) A열 model template GUID 복사 → 아래 @guid_list = N' ... ' 안쪽에 붙여넣기.
-- 2) 스크립트 전체를 한 번에 실행.

SET NOCOUNT ON;
SET TRANSACTION ISOLATION LEVEL READ UNCOMMITTED;

BEGIN TRY DROP TABLE #ids; END TRY BEGIN CATCH END CATCH;
BEGIN TRY DROP TABLE #model_template_ids; END TRY BEGIN CATCH END CATCH;

-- 캐시/Trace와 같이 ID는 varbinary(16)로 둔다.
CREATE TABLE #model_template_ids (
    template_id varbinary(16) NOT NULL PRIMARY KEY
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
INSERT INTO #model_template_ids (template_id)
SELECT DISTINCT CONVERT(varbinary(16), CONVERT(uniqueidentifier, guid_text))
FROM clean;

SELECT COUNT(1) AS id_count FROM #model_template_ids;

SELECT
    CONVERT(nvarchar(36), CONVERT(uniqueidentifier, mt.MODEL_TEMPLATE_ID)) AS model_template_id,
    -- 1. Model name
    COALESCE(
        NULLIF(LTRIM(RTRIM(CONVERT(nvarchar(512), mt.DISPLAY_NM))), N''),
        LTRIM(RTRIM(CONVERT(nvarchar(512), mt.MODEL_TEMPLATE_NM)))
    ) AS model_name,
    -- 2. Poc order
    ROW_NUMBER() OVER (
        PARTITION BY mt.MODEL_TEMPLATE_ID
        ORDER BY LTRIM(RTRIM(CONVERT(nvarchar(512), pt.POC_TEMPLATE_NM)))
    ) AS poc_order,
    -- 3. Poc name
    LTRIM(RTRIM(CONVERT(nvarchar(512), pt.POC_TEMPLATE_NM))) AS poc_name,
    -- 4. Poc utility
    LTRIM(RTRIM(CONVERT(nvarchar(256), u.UTILITY_NM))) AS poc_utility,
    -- 5. Poc material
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
    CONVERT(nvarchar(36), CONVERT(uniqueidentifier, pt.POC_TEMPLATE_ID)) AS poc_template_id,
    pt.EQUIPMENT_YN AS equipment_yn
FROM remote_monami.monami.dbo.TB_MODELTEMPLATES AS mt WITH (NOLOCK)
INNER JOIN #model_template_ids AS ids
    ON ids.template_id = mt.MODEL_TEMPLATE_ID
INNER JOIN remote_monami.monami.dbo.TB_POCTEMPLATES AS pt WITH (NOLOCK)
    ON pt.MODEL_TEMPLATE_ID = mt.MODEL_TEMPLATE_ID
   AND pt.version_sequence < 1000000000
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
