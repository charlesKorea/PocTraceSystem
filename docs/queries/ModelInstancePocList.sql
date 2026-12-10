-- 주어진 model instance id 목록의 설비 POC 목록을 뽑는다.
-- DDW 화면 GUID 문자열(예: 00a44000-....) → DB varbinary(16) 조인은
-- CONVERT(uniqueidentifier, INSTANCE_ID) 로 맞춘다.
-- TRY_CONVERT / TRY_CAST 금지. binary ID만 CONVERT(uniqueidentifier, ...).
--
-- 대상: OWNER_TYPE = 768 (모델 POC). live만 (version_sequence < 1e9).
-- Material: TB_MODELINSTANCES.MATERIAL_ID → TB_MATERIALS.DISPLAY_NM (LEFT JOIN).
-- Size: POC DIAMETER/WIDTH, 없으면 템플릿 PIPESIZE.
--
-- 사용: 1) #ids 에 GUID 문자열을 INSERT 한 뒤 2) 아래 SELECT 실행.
-- SSMS에서 스크립트 전체를 실행한다.

SET NOCOUNT ON;
SET TRANSACTION ISOLATION LEVEL READ UNCOMMITTED;

IF OBJECT_ID('tempdb..#ids') IS NOT NULL DROP TABLE #ids;
CREATE TABLE #ids (
    model_instance_id uniqueidentifier NOT NULL PRIMARY KEY
);

-- ▼ 여기 GUID 목록을 채운다 (DDW 화면 표시값, 하이픈 GUID).
INSERT INTO #ids (model_instance_id) VALUES
    (CONVERT(uniqueidentifier, N'00000000-0000-0000-0000-000000000000'));
    -- (CONVERT(uniqueidentifier, N'00a44000-....-....-....-............')),
    -- (CONVERT(uniqueidentifier, N'........-....-....-....-............'));

-- 위 샘플 0 GUID 행은 지우고 실제 id만 남긴다.
DELETE FROM #ids
WHERE model_instance_id = CONVERT(uniqueidentifier, N'00000000-0000-0000-0000-000000000000');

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
