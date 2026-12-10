-- 주어진 model instance id 목록 → 설비 라이브러리(Modeltemplates) 기준 POC 기본정보.
--
-- 흐름 (DDW_Trace_Flow_KO.md 와 동일):
--   modelinstances(id) → model_template_id
--   → modeltemplates (이름·MATERIAL_ID)
--   → poctemplates (model_template_id, equipment_yn=1) 라이브러리 POC
--   → (선택) pocinstances 같은 설비에 배치된 행으로 order·XYZ 보강
--
-- Material: TB_MODELTEMPLATES.MATERIAL_ID → TB_MATERIALS.DISPLAY_NM
--   (TB_MODELINSTANCES.MATERIAL_ID 를 쓰지 않는다)
--
-- DDW 화면 GUID → CONVERT(uniqueidentifier, ...). TRY_CONVERT/TRY_CAST 금지.
-- live: version_sequence < 1000000000.
--
-- ========== Excel A열 넣는 법 ==========
-- 1) A열 GUID 복사 → 아래 @guid_list = N' ... ' 안쪽에 붙여넣기.
-- 2) 스크립트 전체 실행. id_count 확인.

SET NOCOUNT ON;
SET TRANSACTION ISOLATION LEVEL READ UNCOMMITTED;

IF OBJECT_ID('tempdb..#ids') IS NOT NULL DROP TABLE #ids;
CREATE TABLE #ids (
    model_instance_id uniqueidentifier NOT NULL PRIMARY KEY
);

-- ▼ Excel A열 GUID (한 줄에 하나)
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
INSERT INTO #ids (model_instance_id)
SELECT DISTINCT CONVERT(uniqueidentifier, guid_text)
FROM clean;

SELECT COUNT(1) AS id_count FROM #ids;

SELECT
    CONVERT(nvarchar(36), CONVERT(uniqueidentifier, mi.INSTANCE_ID)) AS model_instance_id,
    CONVERT(nvarchar(36), CONVERT(uniqueidentifier, mt.MODEL_TEMPLATE_ID)) AS model_template_id,
    -- 1. Model name (라이브러리 display 우선, 없으면 instance 이름)
    COALESCE(
        NULLIF(LTRIM(RTRIM(CONVERT(nvarchar(512), mt.DISPLAY_NM))), N''),
        NULLIF(LTRIM(RTRIM(CONVERT(nvarchar(512), mt.MODEL_TEMPLATE_NM))), N''),
        LTRIM(RTRIM(CONVERT(nvarchar(512), mi.INSTANCE_NM)))
    ) AS model_name,
    -- 2. Poc order (배치 POC connection_order, 없으면 템플릿 이름 순 번호)
    COALESCE(
        CONVERT(int, p.CONNECTION_ORDER),
        ROW_NUMBER() OVER (
            PARTITION BY CONVERT(uniqueidentifier, mi.INSTANCE_ID)
            ORDER BY LTRIM(RTRIM(CONVERT(nvarchar(512), pt.POC_TEMPLATE_NM)))
        )
    ) AS poc_order,
    -- 3. Poc name (라이브러리)
    LTRIM(RTRIM(CONVERT(nvarchar(512), pt.POC_TEMPLATE_NM))) AS poc_name,
    -- 4. Poc utility (라이브러리 utility_id)
    LTRIM(RTRIM(CONVERT(nvarchar(256), u.UTILITY_NM))) AS poc_utility,
    -- 5. Poc material (모델템플릿 MATERIAL_ID → materials.display_nm)
    LTRIM(RTRIM(CONVERT(nvarchar(512), mat.DISPLAY_NM))) AS poc_material,
    -- 6. Poc size (템플릿 PIPESIZE, 배치 POC diameter/width 보강)
    CAST(
        COALESCE(
            NULLIF(CONVERT(float, psz.DIAMETER), 0),
            NULLIF(CONVERT(float, psz.WIDTH), 0),
            NULLIF(CONVERT(float, p.DIAMETER), 0),
            NULLIF(CONVERT(float, p.WIDTH), 0),
            0
        ) AS float
    ) AS poc_size,
    -- 7~9. Position (배치된 pocinstances 좌표. 라이브러리만 있으면 NULL)
    CAST(ROUND(CONVERT(float, p.POSX), 1) AS float) AS poc_position_x,
    CAST(ROUND(CONVERT(float, p.POSY), 1) AS float) AS poc_position_y,
    CAST(ROUND(CONVERT(float, p.POSZ), 1) AS float) AS poc_position_z,
    CONVERT(nvarchar(36), CONVERT(uniqueidentifier, pt.POC_TEMPLATE_ID)) AS poc_template_id,
    CASE
        WHEN p.INSTANCE_ID IS NULL THEN NULL
        ELSE CONVERT(nvarchar(36), CONVERT(uniqueidentifier, p.INSTANCE_ID))
    END AS poc_instance_id
FROM remote_monami.monami.dbo.TB_MODELINSTANCES AS mi WITH (NOLOCK)
INNER JOIN #ids AS ids
    ON ids.model_instance_id = CONVERT(uniqueidentifier, mi.INSTANCE_ID)
INNER JOIN remote_monami.monami.dbo.TB_MODELTEMPLATES AS mt WITH (NOLOCK)
    ON mt.MODEL_TEMPLATE_ID = mi.MODEL_TEMPLATE_ID
   AND mt.version_sequence < 1000000000
INNER JOIN remote_monami.monami.dbo.TB_POCTEMPLATES AS pt WITH (NOLOCK)
    ON pt.MODEL_TEMPLATE_ID = mt.MODEL_TEMPLATE_ID
   AND pt.version_sequence < 1000000000
   -- 설비 라이브러리 POC만 (노즐 등 비설비 제외)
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
LEFT JOIN remote_monami.monami.dbo.TB_POCINSTANCES AS p WITH (NOLOCK)
    ON p.POC_TEMPLATE_ID = pt.POC_TEMPLATE_ID
   AND CONVERT(uniqueidentifier, p.OWNER_INSTANCE_ID) = CONVERT(uniqueidentifier, mi.INSTANCE_ID)
   AND p.version_sequence < 1000000000
   AND LTRIM(RTRIM(CONVERT(nvarchar(32), p.OWNER_TYPE))) = N'768'
WHERE mi.version_sequence < 1000000000
ORDER BY
    model_name,
    model_instance_id,
    poc_order,
    poc_name;
