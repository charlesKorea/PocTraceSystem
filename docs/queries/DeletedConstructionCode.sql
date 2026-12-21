-- Construction-code 가 @ConstructionCode 인 설비가 누구에 의해 언제 삭제됐는지 찾는다.
-- 기본값 aaaa. 다른 코드는 아래 변수만 바꾼다.
--
-- 삭제 판정 (DDW_SVDI_Results_KO.md):
--   TB_MODELINSTANCES 행은 지워지지 않고 남는다.
--   version_sequence >= 1000000000 이면 삭제 행이다.
--   삭제 시각은 그 행의 LAST_UPDATE 다.
-- 작업자:
--   삭제 version_sequence = TB_VERSIONS.VERSION_NUMBER → USER_ID → TB_NEW_USERS.
--   삭제 스탬프가 원래 version + 1000000000 이면 VERSION_NUMBER 가
--   version_sequence - 1000000000 과 맞을 수 있다. 정확 일치를 먼저 쓰고, 없으면 이 값을 쓴다.
--
-- 건설코드는 삭제 때 속성 행도 version_sequence >= 1000000000 이 될 수 있다.
--   그래서 TB_ATTRIBUTES 는 live 만 보지 않고, 값이 @ConstructionCode 인 행을 모두 본다.
--   TB_ATTRIBUTES_HIST 에도 같은 값이 있으면 포함한다.
--   HIST 테이블이 없으면 AttrHit 의 HIST SELECT 를 주석 처리한다.
--
-- 같은 코드의 live 설비(version_sequence < 1000000000)는 이 결과에 넣지 않는다.
-- @ConstructionCode 를 고친 뒤 스크립트 전체를 실행한다. 변수 때문에 GO 로 나누지 않는다.
-- TRY_CONVERT / TRY_CAST 금지. binary ID만 CONVERT(uniqueidentifier, ...).
-- 테이블끼리 ID 조인은 binary = binary.
-- Division 조인: binary DIVISION_ID → uniqueidentifier → nvarchar(36)
--   후 템플릿 문자 ID trim/lower 비교.
-- 예약어 별칭 금지.
-- Linked Server: remote_monami.monami.dbo

SET NOCOUNT ON;
SET TRANSACTION ISOLATION LEVEL READ UNCOMMITTED;

DECLARE @ConstructionCode nvarchar(512) = N'aaaa';
DECLARE @CodeKey nvarchar(512) = LOWER(LTRIM(RTRIM(@ConstructionCode)));

IF OBJECT_ID('tempdb..#code_owner') IS NOT NULL DROP TABLE #code_owner;
IF OBJECT_ID('tempdb..#deleted') IS NOT NULL DROP TABLE #deleted;
IF OBJECT_ID('tempdb..#tag') IS NOT NULL DROP TABLE #tag;

CREATE TABLE #code_owner (
    instance_id_raw varbinary(16) NOT NULL,
    construction_code nvarchar(512) NULL,
    attr_version_sequence bigint NULL,
    attr_source nvarchar(32) NULL
);

INSERT INTO #code_owner (
    instance_id_raw, construction_code, attr_version_sequence, attr_source
)
SELECT
    hit.OWNER_ID,
    hit.construction_code,
    hit.attr_version_sequence,
    hit.attr_source
FROM (
    SELECT
        a.OWNER_ID,
        LTRIM(RTRIM(CONVERT(nvarchar(512), a.ATTRIBUTE_VAL))) AS construction_code,
        CONVERT(bigint, a.VERSION_SEQUENCE) AS attr_version_sequence,
        N'TB_ATTRIBUTES' AS attr_source,
        ROW_NUMBER() OVER
        (
            PARTITION BY a.OWNER_ID
            ORDER BY a.VERSION_SEQUENCE DESC
        ) AS AttrRank
    FROM remote_monami.monami.dbo.TB_ATTRIBUTES AS a WITH (NOLOCK)
    WHERE LOWER(LTRIM(RTRIM(CONVERT(nvarchar(256), a.ATTRIBUTE_NM)))) = N'construction-code'
      AND LOWER(LTRIM(RTRIM(CONVERT(nvarchar(512), a.ATTRIBUTE_VAL)))) = @CodeKey
      AND a.OWNER_ID IS NOT NULL

    UNION ALL

    SELECT
        h.OWNER_ID,
        LTRIM(RTRIM(CONVERT(nvarchar(512), h.ATTRIBUTE_VAL))) AS construction_code,
        CONVERT(bigint, h.VERSION_SEQUENCE) AS attr_version_sequence,
        N'TB_ATTRIBUTES_HIST' AS attr_source,
        ROW_NUMBER() OVER
        (
            PARTITION BY h.OWNER_ID
            ORDER BY h.VERSION_SEQUENCE DESC
        ) AS AttrRank
    FROM remote_monami.monami.dbo.TB_ATTRIBUTES_HIST AS h WITH (NOLOCK)
    WHERE LOWER(LTRIM(RTRIM(CONVERT(nvarchar(256), h.ATTRIBUTE_NM)))) = N'construction-code'
      AND LOWER(LTRIM(RTRIM(CONVERT(nvarchar(512), h.ATTRIBUTE_VAL)))) = @CodeKey
      AND h.OWNER_ID IS NOT NULL
) AS hit
WHERE hit.AttrRank = 1;

CREATE CLUSTERED INDEX ix_code_owner ON #code_owner(instance_id_raw);

-- 같은 owner 가 live 속성과 HIST 에 둘 다 있으면 live/삭제 속성 쪽을 남긴다.
DELETE h
FROM #code_owner AS h
INNER JOIN #code_owner AS a
    ON a.instance_id_raw = h.instance_id_raw
   AND a.attr_source = N'TB_ATTRIBUTES'
WHERE h.attr_source = N'TB_ATTRIBUTES_HIST';

CREATE TABLE #deleted (
    instance_id_raw varbinary(16) NOT NULL,
    instance_id uniqueidentifier NOT NULL,
    instance_nm nvarchar(512) NULL,
    template_name nvarchar(512) NULL,
    division_name nvarchar(256) NULL,
    subdivision1 nvarchar(256) NULL,
    subdivision2 nvarchar(256) NULL,
    pos_x decimal(19,2) NULL,
    pos_y decimal(19,2) NULL,
    pos_z decimal(19,2) NULL,
    delete_version_sequence bigint NULL,
    model_last_update datetime2 NULL,
    construction_code nvarchar(512) NULL,
    attr_version_sequence bigint NULL,
    attr_source nvarchar(32) NULL
);

INSERT INTO #deleted (
    instance_id_raw, instance_id, instance_nm, template_name,
    division_name, subdivision1, subdivision2,
    pos_x, pos_y, pos_z,
    delete_version_sequence, model_last_update,
    construction_code, attr_version_sequence, attr_source
)
SELECT
    mi.INSTANCE_ID,
    CONVERT(uniqueidentifier, mi.INSTANCE_ID),
    LTRIM(RTRIM(CONVERT(nvarchar(512), mi.INSTANCE_NM))),
    COALESCE(
        NULLIF(LTRIM(RTRIM(CONVERT(nvarchar(512), mt.DISPLAY_NM))), N''),
        LTRIM(RTRIM(CONVERT(nvarchar(512), mi.INSTANCE_NM)))
    ),
    CONVERT(nvarchar(256), div0.DIVISION_VALUE),
    CONVERT(nvarchar(256), div1.DIVISION_VALUE),
    CONVERT(nvarchar(256), div2.DIVISION_VALUE),
    CONVERT(decimal(19,2), mi.POSX),
    CONVERT(decimal(19,2), mi.POSY),
    CONVERT(decimal(19,2), mi.POSZ),
    CONVERT(bigint, mi.VERSION_SEQUENCE),
    mi.LAST_UPDATE,
    o.construction_code,
    o.attr_version_sequence,
    o.attr_source
FROM #code_owner AS o
INNER JOIN remote_monami.monami.dbo.TB_MODELINSTANCES AS mi WITH (NOLOCK)
    ON mi.INSTANCE_ID = o.instance_id_raw
LEFT JOIN remote_monami.monami.dbo.TB_MODELTEMPLATES AS mt WITH (NOLOCK)
    ON mt.MODEL_TEMPLATE_ID = mi.MODEL_TEMPLATE_ID
   AND mt.VERSION_SEQUENCE < 1000000000
LEFT JOIN remote_monami.monami.dbo.TB_DIVISION AS div0 WITH (NOLOCK)
    ON LOWER(CONVERT(nvarchar(36), CONVERT(uniqueidentifier, div0.DIVISION_ID)))
       = LOWER(LTRIM(RTRIM(CONVERT(nvarchar(128), mt.DIVISION_ID))))
   AND div0.VERSION_SEQUENCE < 1000000000
LEFT JOIN remote_monami.monami.dbo.TB_DIVISION AS div1 WITH (NOLOCK)
    ON LOWER(CONVERT(nvarchar(36), CONVERT(uniqueidentifier, div1.DIVISION_ID)))
       = LOWER(LTRIM(RTRIM(CONVERT(nvarchar(128), mt.SUBDIVISION_1_ID))))
   AND div1.VERSION_SEQUENCE < 1000000000
LEFT JOIN remote_monami.monami.dbo.TB_DIVISION AS div2 WITH (NOLOCK)
    ON LOWER(CONVERT(nvarchar(36), CONVERT(uniqueidentifier, div2.DIVISION_ID)))
       = LOWER(LTRIM(RTRIM(CONVERT(nvarchar(128), mt.SUBDIVISION_2_ID))))
   AND div2.VERSION_SEQUENCE < 1000000000
WHERE mi.VERSION_SEQUENCE >= 1000000000;

CREATE CLUSTERED INDEX ix_deleted ON #deleted(instance_id_raw);

CREATE TABLE #tag (
    instance_id_raw varbinary(16) NOT NULL,
    tag nvarchar(512) NULL
);

INSERT INTO #tag (instance_id_raw, tag)
SELECT
    ranked.instance_id_raw,
    ranked.tag
FROM (
    SELECT
        d.instance_id_raw,
        LTRIM(RTRIM(CONVERT(nvarchar(512), a.ATTRIBUTE_VAL))) AS tag,
        ROW_NUMBER() OVER
        (
            PARTITION BY d.instance_id_raw
            ORDER BY a.VERSION_SEQUENCE DESC
        ) AS TagRank
    FROM #deleted AS d
    INNER JOIN remote_monami.monami.dbo.TB_ATTRIBUTES AS a WITH (NOLOCK)
        ON a.OWNER_ID = d.instance_id_raw
    WHERE LOWER(LTRIM(RTRIM(CONVERT(nvarchar(256), a.ATTRIBUTE_NM)))) = N'tag'
      AND a.ATTRIBUTE_VAL IS NOT NULL
      AND LTRIM(RTRIM(CONVERT(nvarchar(512), a.ATTRIBUTE_VAL))) <> N''
) AS ranked
WHERE ranked.TagRank = 1;

CREATE CLUSTERED INDEX ix_tag ON #tag(instance_id_raw);

SELECT
    d.instance_id AS InstanceId,
    d.template_name AS TemplateName,
    d.instance_nm AS InstanceName,
    tag.tag AS Tag,
    d.construction_code AS ConstructionCode,
    d.division_name AS Division,
    d.subdivision1 AS Subdivision1,
    d.subdivision2 AS Subdivision2,
    d.pos_x AS PosX,
    d.pos_y AS PosY,
    d.pos_z AS PosZ,
    d.delete_version_sequence AS DeleteVersionSequence,
    COALESCE(vExact.VERSION_NUMBER, vMinus.VERSION_NUMBER) AS DeleteVersionNumber,
    COALESCE(vExact.LAST_UPDATE, vMinus.LAST_UPDATE, d.model_last_update) AS DeletedAt,
    d.model_last_update AS ModelLastUpdate,
    CONVERT(nvarchar(256), COALESCE(nuExact.LOGIN_ID, nuMinus.LOGIN_ID)) AS DeletedByLoginId,
    CONVERT(nvarchar(256), COALESCE(nuExact.USER_NAME, nuMinus.USER_NAME)) AS DeletedByUserName,
    CONVERT(nvarchar(256), COALESCE(nuExact.COMPANY_NAME, nuMinus.COMPANY_NAME)) AS DeletedByCompany,
    d.attr_source AS ConstructionCodeSource,
    d.attr_version_sequence AS ConstructionCodeVersionSequence
FROM #deleted AS d
LEFT JOIN #tag AS tag
    ON tag.instance_id_raw = d.instance_id_raw
LEFT JOIN remote_monami.monami.dbo.TB_VERSIONS AS vExact WITH (NOLOCK)
    ON vExact.VERSION_NUMBER = d.delete_version_sequence
LEFT JOIN remote_monami.monami.dbo.TB_NEW_USERS AS nuExact WITH (NOLOCK)
    ON nuExact.USER_ID = vExact.USER_ID
LEFT JOIN remote_monami.monami.dbo.TB_VERSIONS AS vMinus WITH (NOLOCK)
    ON vExact.VERSION_NUMBER IS NULL
   AND d.delete_version_sequence >= 1000000000
   AND vMinus.VERSION_NUMBER = d.delete_version_sequence - 1000000000
LEFT JOIN remote_monami.monami.dbo.TB_NEW_USERS AS nuMinus WITH (NOLOCK)
    ON nuMinus.USER_ID = vMinus.USER_ID
ORDER BY
    COALESCE(vExact.LAST_UPDATE, vMinus.LAST_UPDATE, d.model_last_update) DESC,
    d.template_name,
    d.instance_id;

DROP TABLE #tag;
DROP TABLE #deleted;
DROP TABLE #code_owner;
