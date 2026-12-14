-- 기 배치된 설비 목록 추출 (live + 최초 배치 시각)
-- EquipmentCoordDuplicates.sql · DDW_UserVersionAudit.sql 과 같은 monami TbStar / SSMS 규칙.
--
-- 대상: 현재 live TB_MODELINSTANCES (version_sequence < 1000000000)
-- 「설비」모수: Subdivision1 ∈ 1-MAIN TOOL / 2-SUB TOOL / 4-PCS / 7-FACILITY
-- 콤비: PARENT_INSTANCE_ID 없거나 전부 0인 대표만 (부속 제외)
-- 제외: Nozzle·Damper·Architecture·Structure·피팅형 MODEL_TYPE,
--       이름 nozzle/노즐, 건설코드 Delete, (0,0,0), POSZ>=100000
--
-- 출력:
--   InstanceId          DDW display GUID (CONVERT uniqueidentifier)
--   TemplateName        TB_MODELTEMPLATES.DISPLAY_NM (비면 INSTANCE_NM)
--   PosX / PosY / PosZ  live 삽입점 (decimal 19,2)
--   Division / Subdivision1 / Subdivision2
--   FirstPlacementTime  live∪HIST 중 version_sequence 최소행 → TB_VERSIONS.LAST_UPDATE
--   VersionSequence     그 최초 version_sequence
--   UserName            그 최초 version → TB_NEW_USERS.USER_NAME
--   Tag / ConstructionCode  live TB_ATTRIBUTES
--
-- TRY_CONVERT / TRY_CAST 금지. binary INSTANCE_ID만 CONVERT(uniqueidentifier, ...).
-- Division 조인: binary DIVISION_ID → uniqueidentifier → nvarchar(36) 후 템플릿 문자 ID trim/lower 비교.
-- 예약어 별칭 금지. SSMS에서 스크립트 전체를 실행한다.

SET NOCOUNT ON;
SET TRANSACTION ISOLATION LEVEL READ UNCOMMITTED;

IF OBJECT_ID('tempdb..#live_eqp') IS NOT NULL DROP TABLE #live_eqp;
IF OBJECT_ID('tempdb..#first_stamp') IS NOT NULL DROP TABLE #first_stamp;
IF OBJECT_ID('tempdb..#attr_named') IS NOT NULL DROP TABLE #attr_named;
IF OBJECT_ID('tempdb..#eqp_attr') IS NOT NULL DROP TABLE #eqp_attr;
GO

CREATE TABLE #live_eqp (
    instance_id_raw varbinary(16) NOT NULL,
    instance_id uniqueidentifier NOT NULL,
    model_template_id_raw varbinary(16) NULL,
    template_name nvarchar(512) NULL,
    division_name nvarchar(256) NULL,
    subdivision1 nvarchar(256) NULL,
    subdivision2 nvarchar(256) NULL,
    pos_x decimal(19,2) NULL,
    pos_y decimal(19,2) NULL,
    pos_z decimal(19,2) NULL,
    live_version_sequence bigint NULL
);

INSERT INTO #live_eqp (
    instance_id_raw, instance_id, model_template_id_raw, template_name,
    division_name, subdivision1, subdivision2,
    pos_x, pos_y, pos_z, live_version_sequence
)
SELECT
    mi.INSTANCE_ID,
    CONVERT(uniqueidentifier, mi.INSTANCE_ID),
    mi.MODEL_TEMPLATE_ID,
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
    CONVERT(bigint, mi.VERSION_SEQUENCE)
FROM remote_monami.monami.dbo.TB_MODELINSTANCES AS mi WITH (NOLOCK)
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
WHERE mi.VERSION_SEQUENCE < 1000000000
  AND CONVERT(decimal(19,2), mi.POSX) IS NOT NULL
  AND CONVERT(decimal(19,2), mi.POSY) IS NOT NULL
  AND CONVERT(decimal(19,2), mi.POSZ) IS NOT NULL
  AND NOT (
        CONVERT(decimal(19,2), mi.POSX) = 0
        AND CONVERT(decimal(19,2), mi.POSY) = 0
        AND CONVERT(decimal(19,2), mi.POSZ) = 0
      )
  AND CONVERT(bigint, ROUND(CONVERT(float, mi.POSZ), 0)) < 100000
  AND LOWER(LTRIM(RTRIM(CONVERT(nvarchar(256), div1.DIVISION_VALUE)))) IN (
        N'1-main tool',
        N'2-sub tool',
        N'4-pcs',
        N'7-facility'
      )
  AND (
        mi.PARENT_INSTANCE_ID IS NULL
        OR CONVERT(uniqueidentifier, mi.PARENT_INSTANCE_ID)
           = CONVERT(uniqueidentifier, 0x00000000000000000000000000000000)
      )
  AND (
        mi.MODEL_TYPE IS NULL
        OR CONVERT(bigint, mi.MODEL_TYPE) NOT IN (
            50856202, -- Nozzle
            51382287, -- Damper
            50465023, -- Architecture
            50462976, -- StructureBim
            50462977, -- StructureFloor
            50462978, -- StructureWall
            50462980, -- StructureColumn
            50462981, -- Beam
            50856193, -- Elbow
            50856194, -- Tee
            50856198, -- Endcap
            50856200, -- TakeoffModel
            50856201, -- Flange
            50856447, -- EtcFitting
            50857988, -- Reducer
            51380481, -- Valve
            51380484, -- Clamp
            51380485, -- Connector
            51380735  -- Accessory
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

CREATE CLUSTERED INDEX ix_live_eqp ON #live_eqp(instance_id_raw);

-- live ∪ HIST 에서 instance별 최소 version_sequence (최초 배치 스탬프)
CREATE TABLE #first_stamp (
    instance_id_raw varbinary(16) NOT NULL,
    version_sequence bigint NOT NULL,
    model_last_update datetime2 NULL
);

;WITH StampUnion AS
(
    SELECT
        e.instance_id_raw,
        CONVERT(bigint, h.VERSION_SEQUENCE) AS version_sequence,
        h.LAST_UPDATE AS model_last_update
    FROM #live_eqp AS e
    INNER JOIN remote_monami.monami.dbo.TB_MODELINSTANCES_HIST AS h WITH (NOLOCK)
        ON h.INSTANCE_ID = e.instance_id_raw
    WHERE h.VERSION_SEQUENCE IS NOT NULL
      AND CONVERT(bigint, h.VERSION_SEQUENCE) < 1000000000

    UNION ALL

    SELECT
        e.instance_id_raw,
        e.live_version_sequence,
        mi.LAST_UPDATE
    FROM #live_eqp AS e
    INNER JOIN remote_monami.monami.dbo.TB_MODELINSTANCES AS mi WITH (NOLOCK)
        ON mi.INSTANCE_ID = e.instance_id_raw
    WHERE e.live_version_sequence IS NOT NULL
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

CREATE TABLE #attr_named (
    owner_id uniqueidentifier NULL,
    attribute_nm nvarchar(256) NULL,
    attribute_val nvarchar(512) NULL
);

INSERT INTO #attr_named (owner_id, attribute_nm, attribute_val)
SELECT
    CONVERT(uniqueidentifier, a.OWNER_ID),
    CONVERT(nvarchar(256), a.ATTRIBUTE_NM),
    LTRIM(RTRIM(CONVERT(nvarchar(512), a.ATTRIBUTE_VAL)))
FROM remote_monami.monami.dbo.TB_ATTRIBUTES AS a WITH (NOLOCK)
INNER JOIN #live_eqp AS e
    ON e.instance_id = CONVERT(uniqueidentifier, a.OWNER_ID)
WHERE a.VERSION_SEQUENCE < 1000000000
  AND a.ATTRIBUTE_NM IN (N'tag', N'Construction-code')
  AND a.ATTRIBUTE_VAL IS NOT NULL
  AND LTRIM(RTRIM(CONVERT(nvarchar(512), a.ATTRIBUTE_VAL))) <> N'';

CREATE TABLE #eqp_attr (
    owner_id uniqueidentifier NOT NULL,
    tag nvarchar(512) NULL,
    construction_code nvarchar(512) NULL
);

INSERT INTO #eqp_attr (owner_id, tag, construction_code)
SELECT
    a.owner_id,
    MAX(CASE WHEN LOWER(LTRIM(RTRIM(a.attribute_nm))) = N'tag' THEN a.attribute_val END),
    MAX(CASE WHEN LOWER(LTRIM(RTRIM(a.attribute_nm))) = N'construction-code' THEN a.attribute_val END)
FROM #attr_named AS a
WHERE a.owner_id IS NOT NULL
GROUP BY a.owner_id;

DROP TABLE #attr_named;

CREATE CLUSTERED INDEX ix_eqp_attr ON #eqp_attr(owner_id);

-- 건설코드 Delete 설비 제외
DELETE e
FROM #live_eqp AS e
INNER JOIN #eqp_attr AS a
    ON a.owner_id = e.instance_id
WHERE LOWER(ISNULL(a.construction_code, N'')) LIKE N'%delete%';

SELECT
    e.instance_id AS InstanceId,
    e.template_name AS TemplateName,
    e.pos_x AS PosX,
    e.pos_y AS PosY,
    e.pos_z AS PosZ,
    e.division_name AS Division,
    e.subdivision1 AS Subdivision1,
    e.subdivision2 AS Subdivision2,
    COALESCE(v.LAST_UPDATE, fs.model_last_update) AS FirstPlacementTime,
    fs.version_sequence AS VersionSequence,
    CONVERT(nvarchar(256), nu.USER_NAME) AS UserName,
    attr.tag AS Tag,
    attr.construction_code AS ConstructionCode,
    e.live_version_sequence AS LiveVersionSequence
FROM #live_eqp AS e
LEFT JOIN #first_stamp AS fs
    ON fs.instance_id_raw = e.instance_id_raw
LEFT JOIN remote_monami.monami.dbo.TB_VERSIONS AS v WITH (NOLOCK)
    ON v.VERSION_NUMBER = fs.version_sequence
LEFT JOIN remote_monami.monami.dbo.TB_NEW_USERS AS nu WITH (NOLOCK)
    ON nu.USER_ID = v.USER_ID
LEFT JOIN #eqp_attr AS attr
    ON attr.owner_id = e.instance_id
ORDER BY
    e.division_name,
    e.subdivision1,
    e.subdivision2,
    attr.tag,
    e.template_name,
    e.instance_id;

DROP TABLE #eqp_attr;
DROP TABLE #first_stamp;
DROP TABLE #live_eqp;
GO
