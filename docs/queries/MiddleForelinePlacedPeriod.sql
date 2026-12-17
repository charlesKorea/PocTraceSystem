-- 특정 기간에 최초 배치된 middle foreline 목록.
-- MiddleForelineAlign.sql 의 middle 정의 + AllPlacedEquipment.sql 의 최초 배치 시각.
--
-- middle foreline: Subdivision1 = 기타, Subdivision2 = middle foreline
--   live TB_MODELINSTANCES (version_sequence < 1000000000)
-- 기간: live ∪ TB_MODELINSTANCES_HIST 의 최소 version_sequence
--   → TB_VERSIONS.LAST_UPDATE (없으면 그 행 LAST_UPDATE)
--   이 시각이 @From 이상 @To 이하인 행만
--   이후 삭제(version_sequence >= 1000000000)된 인스턴스는 제외
--
-- 건설코드: TB_ATTRIBUTES.ATTRIBUTE_NM = Construction-code
-- Main Tool: 같은 건설코드(trim, 대소문자 무시)의 live 설비
--   Subdivision1 = 1-MAIN TOOL
--   콤비 대표만, 피팅/노즐/Delete/(0,0,0)/POSZ>=100000 제외
--   (EquipmentCoordDuplicates.sql · AllPlacedEquipment.sql 과 같은 모수)
-- 같은 코드에 Main Tool 이 여러 개면 Sub1/Sub2/Tag/Name/InstanceId 를
--   ' | ' 로 이어 붙인다. 정렬은 Subdivision2, TemplateName, InstanceId 라 열이 같은 순서다.
--   MainToolMatchCount 로 건수를 본다. 매핑이 없으면 그 열은 NULL, 건수는 0.
--
-- @From / @To 를 고친 뒤 스크립트 전체를 실행한다.
-- 변수 때문에 GO 로 배치를 나누지 않는다.
-- TRY_CONVERT / TRY_CAST 금지. binary ID만 CONVERT(uniqueidentifier, ...).
-- Division 조인: binary DIVISION_ID → uniqueidentifier → nvarchar(36)
--   후 템플릿 문자 ID trim/lower 비교.
-- 예약어 별칭 금지.
-- Linked Server: remote_monami.monami.dbo

SET NOCOUNT ON;
SET TRANSACTION ISOLATION LEVEL READ UNCOMMITTED;

DECLARE @From datetime2 = '2026-01-01';
DECLARE @To   datetime2 = '2026-12-31 23:59:59';

IF OBJECT_ID('tempdb..#mid') IS NOT NULL DROP TABLE #mid;
IF OBJECT_ID('tempdb..#first_stamp') IS NOT NULL DROP TABLE #first_stamp;
IF OBJECT_ID('tempdb..#mid_attr') IS NOT NULL DROP TABLE #mid_attr;
IF OBJECT_ID('tempdb..#main') IS NOT NULL DROP TABLE #main;
IF OBJECT_ID('tempdb..#main_attr') IS NOT NULL DROP TABLE #main_attr;
IF OBJECT_ID('tempdb..#main_hit') IS NOT NULL DROP TABLE #main_hit;

CREATE TABLE #mid (
    instance_id_raw varbinary(16) NOT NULL,
    instance_id uniqueidentifier NOT NULL,
    template_name nvarchar(512) NULL,
    pos_x decimal(19,2) NULL,
    pos_y decimal(19,2) NULL,
    pos_z decimal(19,2) NULL,
    live_version_sequence bigint NULL
);

INSERT INTO #mid (
    instance_id_raw, instance_id, template_name,
    pos_x, pos_y, pos_z, live_version_sequence
)
SELECT
    mi.INSTANCE_ID,
    CONVERT(uniqueidentifier, mi.INSTANCE_ID),
    COALESCE(
        NULLIF(LTRIM(RTRIM(CONVERT(nvarchar(512), mt.DISPLAY_NM))), N''),
        LTRIM(RTRIM(CONVERT(nvarchar(512), mi.INSTANCE_NM)))
    ),
    CONVERT(decimal(19,2), mi.POSX),
    CONVERT(decimal(19,2), mi.POSY),
    CONVERT(decimal(19,2), mi.POSZ),
    CONVERT(bigint, mi.VERSION_SEQUENCE)
FROM remote_monami.monami.dbo.TB_MODELINSTANCES AS mi WITH (NOLOCK)
LEFT JOIN remote_monami.monami.dbo.TB_MODELTEMPLATES AS mt WITH (NOLOCK)
    ON mt.MODEL_TEMPLATE_ID = mi.MODEL_TEMPLATE_ID
   AND mt.VERSION_SEQUENCE < 1000000000
LEFT JOIN remote_monami.monami.dbo.TB_DIVISION AS div1 WITH (NOLOCK)
    ON LOWER(CONVERT(nvarchar(36), CONVERT(uniqueidentifier, div1.DIVISION_ID)))
       = LOWER(LTRIM(RTRIM(CONVERT(nvarchar(128), mt.SUBDIVISION_1_ID))))
   AND div1.VERSION_SEQUENCE < 1000000000
LEFT JOIN remote_monami.monami.dbo.TB_DIVISION AS div2 WITH (NOLOCK)
    ON LOWER(CONVERT(nvarchar(36), CONVERT(uniqueidentifier, div2.DIVISION_ID)))
       = LOWER(LTRIM(RTRIM(CONVERT(nvarchar(128), mt.SUBDIVISION_2_ID))))
   AND div2.VERSION_SEQUENCE < 1000000000
WHERE mi.VERSION_SEQUENCE < 1000000000
  AND LOWER(LTRIM(RTRIM(CONVERT(nvarchar(256), div1.DIVISION_VALUE)))) = N'기타'
  AND LOWER(LTRIM(RTRIM(CONVERT(nvarchar(256), div2.DIVISION_VALUE)))) = N'middle foreline';

CREATE CLUSTERED INDEX ix_mid ON #mid(instance_id_raw);

CREATE TABLE #first_stamp (
    instance_id_raw varbinary(16) NOT NULL,
    version_sequence bigint NOT NULL,
    model_last_update datetime2 NULL
);

;WITH StampUnion AS
(
    SELECT
        m.instance_id_raw,
        CONVERT(bigint, h.VERSION_SEQUENCE) AS version_sequence,
        h.LAST_UPDATE AS model_last_update
    FROM #mid AS m
    INNER JOIN remote_monami.monami.dbo.TB_MODELINSTANCES_HIST AS h WITH (NOLOCK)
        ON h.INSTANCE_ID = m.instance_id_raw
    WHERE h.VERSION_SEQUENCE IS NOT NULL
      AND CONVERT(bigint, h.VERSION_SEQUENCE) < 1000000000

    UNION ALL

    SELECT
        m.instance_id_raw,
        m.live_version_sequence,
        mi.LAST_UPDATE
    FROM #mid AS m
    INNER JOIN remote_monami.monami.dbo.TB_MODELINSTANCES AS mi WITH (NOLOCK)
        ON mi.INSTANCE_ID = m.instance_id_raw
    WHERE m.live_version_sequence IS NOT NULL
),
StampMin AS
(
    SELECT
        su.instance_id_raw,
        su.version_sequence,
        su.model_last_update,
        ROW_NUMBER() OVER
        (
            PARTITION BY su.instance_id_raw
            ORDER BY
                su.version_sequence ASC,
                su.model_last_update ASC
        ) AS StampRank
    FROM StampUnion AS su
)
INSERT INTO #first_stamp (instance_id_raw, version_sequence, model_last_update)
SELECT
    sm.instance_id_raw,
    sm.version_sequence,
    sm.model_last_update
FROM StampMin AS sm
WHERE sm.StampRank = 1;

CREATE CLUSTERED INDEX ix_first_stamp ON #first_stamp(instance_id_raw);

DELETE m
FROM #mid AS m
LEFT JOIN #first_stamp AS fs
    ON fs.instance_id_raw = m.instance_id_raw
LEFT JOIN remote_monami.monami.dbo.TB_VERSIONS AS v WITH (NOLOCK)
    ON v.VERSION_NUMBER = fs.version_sequence
WHERE COALESCE(v.LAST_UPDATE, fs.model_last_update) IS NULL
   OR COALESCE(v.LAST_UPDATE, fs.model_last_update) < @From
   OR COALESCE(v.LAST_UPDATE, fs.model_last_update) > @To;

CREATE TABLE #mid_attr (
    instance_id_raw varbinary(16) NOT NULL,
    tag nvarchar(512) NULL,
    construction_code nvarchar(512) NULL,
    construction_key nvarchar(512) NULL
);

INSERT INTO #mid_attr (instance_id_raw, tag, construction_code, construction_key)
SELECT
    m.instance_id_raw,
    MAX(CASE
            WHEN LOWER(LTRIM(RTRIM(CONVERT(nvarchar(256), a.ATTRIBUTE_NM)))) = N'tag'
            THEN LTRIM(RTRIM(CONVERT(nvarchar(512), a.ATTRIBUTE_VAL)))
        END),
    MAX(CASE
            WHEN LOWER(LTRIM(RTRIM(CONVERT(nvarchar(256), a.ATTRIBUTE_NM)))) = N'construction-code'
            THEN LTRIM(RTRIM(CONVERT(nvarchar(512), a.ATTRIBUTE_VAL)))
        END),
    LOWER(LTRIM(RTRIM(MAX(CASE
            WHEN LOWER(LTRIM(RTRIM(CONVERT(nvarchar(256), a.ATTRIBUTE_NM)))) = N'construction-code'
            THEN LTRIM(RTRIM(CONVERT(nvarchar(512), a.ATTRIBUTE_VAL)))
        END))))
FROM #mid AS m
INNER JOIN remote_monami.monami.dbo.TB_ATTRIBUTES AS a WITH (NOLOCK)
    ON a.OWNER_ID = m.instance_id_raw
WHERE a.VERSION_SEQUENCE < 1000000000
  AND LOWER(LTRIM(RTRIM(CONVERT(nvarchar(256), a.ATTRIBUTE_NM)))) IN (N'tag', N'construction-code')
GROUP BY m.instance_id_raw;

CREATE CLUSTERED INDEX ix_mid_attr ON #mid_attr(instance_id_raw);

DELETE m
FROM #mid AS m
INNER JOIN #mid_attr AS a
    ON a.instance_id_raw = m.instance_id_raw
WHERE ISNULL(a.construction_key, N'') LIKE N'%delete%';

CREATE TABLE #main (
    instance_id_raw varbinary(16) NOT NULL,
    instance_id uniqueidentifier NOT NULL,
    template_name nvarchar(512) NULL,
    subdivision1 nvarchar(256) NULL,
    subdivision2 nvarchar(256) NULL
);

INSERT INTO #main (
    instance_id_raw, instance_id, template_name, subdivision1, subdivision2
)
SELECT
    mi.INSTANCE_ID,
    CONVERT(uniqueidentifier, mi.INSTANCE_ID),
    COALESCE(
        NULLIF(LTRIM(RTRIM(CONVERT(nvarchar(512), mt.DISPLAY_NM))), N''),
        LTRIM(RTRIM(CONVERT(nvarchar(512), mi.INSTANCE_NM)))
    ),
    CONVERT(nvarchar(256), div1.DIVISION_VALUE),
    CONVERT(nvarchar(256), div2.DIVISION_VALUE)
FROM remote_monami.monami.dbo.TB_MODELINSTANCES AS mi WITH (NOLOCK)
LEFT JOIN remote_monami.monami.dbo.TB_MODELTEMPLATES AS mt WITH (NOLOCK)
    ON mt.MODEL_TEMPLATE_ID = mi.MODEL_TEMPLATE_ID
   AND mt.VERSION_SEQUENCE < 1000000000
LEFT JOIN remote_monami.monami.dbo.TB_DIVISION AS div1 WITH (NOLOCK)
    ON LOWER(CONVERT(nvarchar(36), CONVERT(uniqueidentifier, div1.DIVISION_ID)))
       = LOWER(LTRIM(RTRIM(CONVERT(nvarchar(128), mt.SUBDIVISION_1_ID))))
   AND div1.VERSION_SEQUENCE < 1000000000
LEFT JOIN remote_monami.monami.dbo.TB_DIVISION AS div2 WITH (NOLOCK)
    ON LOWER(CONVERT(nvarchar(36), CONVERT(uniqueidentifier, div2.DIVISION_ID)))
       = LOWER(LTRIM(RTRIM(CONVERT(nvarchar(128), mt.SUBDIVISION_2_ID))))
   AND div2.VERSION_SEQUENCE < 1000000000
WHERE mi.VERSION_SEQUENCE < 1000000000
  AND LOWER(LTRIM(RTRIM(CONVERT(nvarchar(256), div1.DIVISION_VALUE)))) = N'1-main tool'
  AND CONVERT(decimal(19,2), mi.POSX) IS NOT NULL
  AND CONVERT(decimal(19,2), mi.POSY) IS NOT NULL
  AND CONVERT(decimal(19,2), mi.POSZ) IS NOT NULL
  AND NOT (
        CONVERT(decimal(19,2), mi.POSX) = 0
        AND CONVERT(decimal(19,2), mi.POSY) = 0
        AND CONVERT(decimal(19,2), mi.POSZ) = 0
      )
  AND CONVERT(bigint, ROUND(CONVERT(float, mi.POSZ), 0)) < 100000
  AND (
        mi.PARENT_INSTANCE_ID IS NULL
        OR CONVERT(uniqueidentifier, mi.PARENT_INSTANCE_ID)
           = CONVERT(uniqueidentifier, 0x00000000000000000000000000000000)
      )
  AND (
        mi.MODEL_TYPE IS NULL
        OR CONVERT(bigint, mi.MODEL_TYPE) NOT IN (
            50856202,
            51382287,
            50465023,
            50462976,
            50462977,
            50462978,
            50462980,
            50462981,
            50856193,
            50856194,
            50856198,
            50856200,
            50856201,
            50856447,
            50857988,
            51380481,
            51380484,
            51380485,
            51380735
        )
      )
  AND LOWER(COALESCE(
        NULLIF(LTRIM(RTRIM(CONVERT(nvarchar(512), mt.DISPLAY_NM))), N''),
        LTRIM(RTRIM(CONVERT(nvarchar(512), mi.INSTANCE_NM))),
        N''
      )) NOT LIKE N'%nozzle%'
  AND LOWER(COALESCE(
        NULLIF(LTRIM(RTRIM(CONVERT(nvarchar(512), mt.DISPLAY_NM))), N''),
        LTRIM(RTRIM(CONVERT(nvarchar(512), mi.INSTANCE_NM))),
        N''
      )) NOT LIKE N'%노즐%';

CREATE CLUSTERED INDEX ix_main ON #main(instance_id_raw);

CREATE TABLE #main_attr (
    instance_id_raw varbinary(16) NOT NULL,
    tag nvarchar(512) NULL,
    construction_key nvarchar(512) NULL
);

INSERT INTO #main_attr (instance_id_raw, tag, construction_key)
SELECT
    e.instance_id_raw,
    MAX(CASE
            WHEN LOWER(LTRIM(RTRIM(CONVERT(nvarchar(256), a.ATTRIBUTE_NM)))) = N'tag'
            THEN LTRIM(RTRIM(CONVERT(nvarchar(512), a.ATTRIBUTE_VAL)))
        END),
    LOWER(LTRIM(RTRIM(MAX(CASE
            WHEN LOWER(LTRIM(RTRIM(CONVERT(nvarchar(256), a.ATTRIBUTE_NM)))) = N'construction-code'
            THEN LTRIM(RTRIM(CONVERT(nvarchar(512), a.ATTRIBUTE_VAL)))
        END))))
FROM #main AS e
INNER JOIN remote_monami.monami.dbo.TB_ATTRIBUTES AS a WITH (NOLOCK)
    ON a.OWNER_ID = e.instance_id_raw
WHERE a.VERSION_SEQUENCE < 1000000000
  AND LOWER(LTRIM(RTRIM(CONVERT(nvarchar(256), a.ATTRIBUTE_NM)))) IN (N'tag', N'construction-code')
GROUP BY e.instance_id_raw;

CREATE CLUSTERED INDEX ix_main_attr ON #main_attr(instance_id_raw);

DELETE a
FROM #main_attr AS a
WHERE ISNULL(a.construction_key, N'') = N''
   OR a.construction_key LIKE N'%delete%';

CREATE TABLE #main_hit (
    middle_id_raw varbinary(16) NOT NULL,
    main_instance_id uniqueidentifier NOT NULL,
    main_name nvarchar(512) NULL,
    main_tag nvarchar(512) NULL,
    main_sub1 nvarchar(256) NULL,
    main_sub2 nvarchar(256) NULL
);

INSERT INTO #main_hit (
    middle_id_raw, main_instance_id, main_name, main_tag, main_sub1, main_sub2
)
SELECT
    m.instance_id_raw,
    e.instance_id,
    e.template_name,
    ma.tag,
    e.subdivision1,
    e.subdivision2
FROM #mid AS m
INNER JOIN #mid_attr AS attr
    ON attr.instance_id_raw = m.instance_id_raw
INNER JOIN #main_attr AS ma
    ON ma.construction_key = attr.construction_key
INNER JOIN #main AS e
    ON e.instance_id_raw = ma.instance_id_raw
WHERE attr.construction_key IS NOT NULL
  AND attr.construction_key <> N'';

CREATE CLUSTERED INDEX ix_main_hit ON #main_hit(middle_id_raw);

SELECT
    m.instance_id AS InstanceId,
    m.template_name AS TemplateName,
    m.pos_x AS PosX,
    m.pos_y AS PosY,
    m.pos_z AS PosZ,
    attr.tag AS Tag,
    attr.construction_code AS ConstructionCode,
    COALESCE(v.LAST_UPDATE, fs.model_last_update) AS FirstPlacementTime,
    fs.version_sequence AS VersionSequence,
    CONVERT(nvarchar(256), nu.USER_NAME) AS UserName,
    (
        SELECT COUNT(*)
        FROM #main_hit AS h
        WHERE h.middle_id_raw = m.instance_id_raw
    ) AS MainToolMatchCount,
    STUFF((
        SELECT N' | ' + ISNULL(h.main_sub1, N'')
        FROM #main_hit AS h
        WHERE h.middle_id_raw = m.instance_id_raw
        ORDER BY h.main_sub2, h.main_name, h.main_instance_id
        FOR XML PATH(''), TYPE
    ).value(N'.', N'nvarchar(max)'), 1, 3, N'') AS MainToolSubdivision1,
    STUFF((
        SELECT N' | ' + ISNULL(h.main_sub2, N'')
        FROM #main_hit AS h
        WHERE h.middle_id_raw = m.instance_id_raw
        ORDER BY h.main_sub2, h.main_name, h.main_instance_id
        FOR XML PATH(''), TYPE
    ).value(N'.', N'nvarchar(max)'), 1, 3, N'') AS MainToolSubdivision2,
    STUFF((
        SELECT N' | ' + ISNULL(h.main_tag, N'')
        FROM #main_hit AS h
        WHERE h.middle_id_raw = m.instance_id_raw
        ORDER BY h.main_sub2, h.main_name, h.main_instance_id
        FOR XML PATH(''), TYPE
    ).value(N'.', N'nvarchar(max)'), 1, 3, N'') AS MainToolTag,
    STUFF((
        SELECT N' | ' + ISNULL(h.main_name, N'')
        FROM #main_hit AS h
        WHERE h.middle_id_raw = m.instance_id_raw
        ORDER BY h.main_sub2, h.main_name, h.main_instance_id
        FOR XML PATH(''), TYPE
    ).value(N'.', N'nvarchar(max)'), 1, 3, N'') AS MainToolName,
    STUFF((
        SELECT N' | ' + CONVERT(nvarchar(36), h.main_instance_id)
        FROM #main_hit AS h
        WHERE h.middle_id_raw = m.instance_id_raw
        ORDER BY h.main_sub2, h.main_name, h.main_instance_id
        FOR XML PATH(''), TYPE
    ).value(N'.', N'nvarchar(max)'), 1, 3, N'') AS MainToolInstanceId
FROM #mid AS m
LEFT JOIN #first_stamp AS fs
    ON fs.instance_id_raw = m.instance_id_raw
LEFT JOIN remote_monami.monami.dbo.TB_VERSIONS AS v WITH (NOLOCK)
    ON v.VERSION_NUMBER = fs.version_sequence
LEFT JOIN remote_monami.monami.dbo.TB_NEW_USERS AS nu WITH (NOLOCK)
    ON nu.USER_ID = v.USER_ID
LEFT JOIN #mid_attr AS attr
    ON attr.instance_id_raw = m.instance_id_raw
ORDER BY
    COALESCE(v.LAST_UPDATE, fs.model_last_update),
    attr.construction_code,
    m.template_name,
    m.instance_id;

DROP TABLE #main_hit;
DROP TABLE #main_attr;
DROP TABLE #main;
DROP TABLE #mid_attr;
DROP TABLE #first_stamp;
DROP TABLE #mid;
