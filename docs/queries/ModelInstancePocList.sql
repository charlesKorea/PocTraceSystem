-- 주어진 model instance id 목록의 설비 POC 목록을 뽑는다.
-- DDW 화면 GUID 문자열(예: 00a44000-....) → DB varbinary(16) 조인은
-- CONVERT(uniqueidentifier, INSTANCE_ID) 로 맞춘다.
-- TRY_CONVERT / TRY_CAST 금지. binary ID만 CONVERT(uniqueidentifier, ...).
--
-- 대상: OWNER_TYPE = 768 (모델 POC). live만 (version_sequence < 1e9).
-- Material: TB_MODELINSTANCES.MATERIAL_ID → TB_MATERIALS.DISPLAY_NM (LEFT JOIN).
-- Size: POC DIAMETER/WIDTH, 없으면 템플릿 PIPESIZE.
--
-- ========== Excel A열 230행 넣는 법 (권장) ==========
-- 1) Excel A열 GUID만 복사 (Ctrl+C).
-- 2) 아래 @guid_list = N' ... ' 안쪽을 비우고 붙여넣기.
--    줄바꿈 그대로 두면 된다. 한 줄에 하나.
-- 3) 스크립트 전체 실행.
--
-- 대안) Excel B2에 수식 후 B열 복사 → INSERT VALUES 로 붙여넣기:
--   ="    (CONVERT(uniqueidentifier, N'"&A2&"')),"
--
-- SSMS에서 스크립트 전체를 실행한다.

SET NOCOUNT ON;
SET TRANSACTION ISOLATION LEVEL READ UNCOMMITTED;

IF OBJECT_ID('tempdb..#ids') IS NOT NULL DROP TABLE #ids;
CREATE TABLE #ids (
    model_instance_id uniqueidentifier NOT NULL PRIMARY KEY
);

-- ▼ Excel A열을 여기 안쪽에 한 번에 붙여넣는다 (줄바꿈 유지).
DECLARE @guid_list nvarchar(max) = N'
00000000-0000-0000-0000-000000000000
';

-- 줄바꿈 정규화 + {GUID} 형태 제거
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

-- 몇 건 들어갔는지 확인
SELECT COUNT(1) AS id_count FROM #ids;

SELECT
    CONVERT(nvarchar(36), CONVERT(uniqueidentifier, mi.INSTANCE_ID)) AS model_instance_id,
    COALESCE(
        NULLIF(LTRIM(RTRIM(CONVERT(nvarchar(512), mi.INSTANCE_NM))), N''),
        LTRIM(RTRIM(CONVERT(nvarchar(512), mt.DISPLAY_NM)))
    ) AS model_name,
    CONVERT(int, p.CONNECTION_ORDER) AS poc_order,
    LTRIM(RTRIM(CONVERT(nvarchar(512), pt.POC_TEMPLATE_NM))) AS poc_name,
    COALESCE(
        NULLIF(LTRIM(RTRIM(CONVERT(nvarchar(256), iu.UTILITY_NM))), N''),
        LTRIM(RTRIM(CONVERT(nvarchar(256), tu.UTILITY_NM)))
    ) AS poc_utility,
    LTRIM(RTRIM(CONVERT(nvarchar(512), mat.DISPLAY_NM))) AS poc_material,
    CAST(
        COALESCE(
            NULLIF(CONVERT(float, p.DIAMETER), 0),
            NULLIF(CONVERT(float, p.WIDTH), 0),
            NULLIF(CONVERT(float, psz.DIAMETER), 0),
            NULLIF(CONVERT(float, psz.WIDTH), 0),
            0
        ) AS float
    ) AS poc_size,
    CAST(ROUND(ISNULL(CONVERT(float, p.POSX), 0), 1) AS float) AS poc_position_x,
    CAST(ROUND(ISNULL(CONVERT(float, p.POSY), 0), 1) AS float) AS poc_position_y,
    CAST(ROUND(ISNULL(CONVERT(float, p.POSZ), 0), 1) AS float) AS poc_position_z,
    CONVERT(nvarchar(36), CONVERT(uniqueidentifier, p.INSTANCE_ID)) AS poc_instance_id
FROM remote_monami.monami.dbo.TB_MODELINSTANCES AS mi WITH (NOLOCK)
INNER JOIN #ids AS ids
    ON ids.model_instance_id = CONVERT(uniqueidentifier, mi.INSTANCE_ID)
LEFT JOIN remote_monami.monami.dbo.TB_MODELTEMPLATES AS mt WITH (NOLOCK)
    ON mt.MODEL_TEMPLATE_ID = mi.MODEL_TEMPLATE_ID
   AND mt.version_sequence < 1000000000
LEFT JOIN remote_monami.monami.dbo.TB_MATERIALS AS mat WITH (NOLOCK)
    ON mat.MATERIAL_ID = mi.MATERIAL_ID
   AND mat.version_sequence < 1000000000
INNER JOIN remote_monami.monami.dbo.TB_POCINSTANCES AS p WITH (NOLOCK)
    ON CONVERT(uniqueidentifier, p.OWNER_INSTANCE_ID) = CONVERT(uniqueidentifier, mi.INSTANCE_ID)
   AND p.version_sequence < 1000000000
   AND LTRIM(RTRIM(CONVERT(nvarchar(32), p.OWNER_TYPE))) = N'768'
LEFT JOIN remote_monami.monami.dbo.TB_POCTEMPLATES AS pt WITH (NOLOCK)
    ON pt.POC_TEMPLATE_ID = p.POC_TEMPLATE_ID
   AND pt.version_sequence < 1000000000
LEFT JOIN remote_monami.monami.dbo.TB_PIPESIZE AS psz WITH (NOLOCK)
    ON psz.PIPESIZE_ID = COALESCE(p.PIPESIZE_ID, pt.PIPESIZE_ID)
   AND psz.version_sequence < 1000000000
LEFT JOIN remote_monami.monami.dbo.TB_UTILITIES AS iu WITH (NOLOCK)
    ON iu.UTILITY_ID = p.UTILITY_ID
   AND iu.version_sequence < 1000000000
LEFT JOIN remote_monami.monami.dbo.TB_UTILITIES AS tu WITH (NOLOCK)
    ON tu.UTILITY_ID = pt.UTILITY_ID
   AND tu.version_sequence < 1000000000
WHERE mi.version_sequence < 1000000000
ORDER BY
    model_name,
    model_instance_id,
    poc_order,
    poc_name;
