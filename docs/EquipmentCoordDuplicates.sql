-- 현재 배치된 division 설비(삽입점) 좌표 중복을 찾는다.
-- MiddleForelineAlign.sql · DDW_UserVersionAudit.sql 과 같은 monami TbStar / SSMS 규칙을 쓴다.
--
-- 이 카탈로그는 monami TbStar 다.
-- Division / Subdivision 은 tb_division 이다.
-- tag 는 tb_attributes.attribute_nm = 'tag' 이다.
-- 건설코드는 tb_attributes.attribute_nm = 'Construction-code' 이다.
-- 좌표는 tb_modelinstances 의 POSX, POSY, POSZ (객체 삽입점) 다.
--
-- 「설비」모수 (Core ResolveNodeType 설비 경로를 넓게 반영):
--   A) Division.DIVISION_TYPE = 0 이고 Sub1 있음
--      (COMPOSITE_YN / PARENT 강제하지 않음 — 그 조건은 1-main 루트만 남아 Sub 누락 원인이었음)
--   B) MODEL_TYPE ∈ Equipment / Equipments / EtcEquipment
--   C) FAMILY_KEY = equipment
--   D) Sub1 이 7- 로 시작(facility)
-- 제외: Nozzle·Damper·Architecture·Structure·피팅형 MODEL_TYPE,
--       Sub1 BIM / 3-template / 5-electrical / structure·wall·floor·column·beam·grating,
--       이름에 nozzle/노즐, 건설코드 Delete, (0,0,0), POSZ>=100000
--
-- HIST 불요: 현재 live 배치 중복만 본다 (DDW_UserVersionAudit_KO.md 참고).
-- 작업자·시각: live.version_sequence = TB_VERSIONS.version_number → TB_NEW_USERS.
--
-- 결과 열에서 model_type / family_key / user_id 는 출력하지 않는다.
--
-- DDW 소수점 2자리 decimal(19,2) 정확 비교. float 직접 비교 금지.
-- TRY_CONVERT/TRY_CAST 금지. binary ID만 CONVERT(uniqueidentifier, ...).
-- 템플릿 Division/Subdivision ID는 GUID로 변환하지 않고 문자열 trim/lower 비교.
-- SSMS 에서 스크립트 전체를 실행한다. GO 가 배치를 나눈다.

SET NOCOUNT ON;
SET TRANSACTION ISOLATION LEVEL READ UNCOMMITTED;

IF OBJECT_ID('tempdb..#eqp') IS NOT NULL DROP TABLE #eqp;
IF OBJECT_ID('tempdb..#attr_named') IS NOT NULL DROP TABLE #attr_named;
IF OBJECT_ID('tempdb..#eqp_attr') IS NOT NULL DROP TABLE #eqp_attr;
IF OBJECT_ID('tempdb..#dup_xyz') IS NOT NULL DROP TABLE #dup_xyz;
IF OBJECT_ID('tempdb..#dup_xy') IS NOT NULL DROP TABLE #dup_xy;
GO

CREATE TABLE #eqp (
    instance_id uniqueidentifier NOT NULL,
    instance_nm nvarchar(512) NULL,
    division_name nvarchar(256) NULL,
    sub1 nvarchar(256) NULL,
    sub2 nvarchar(256) NULL,
    pos_x decimal(19,2) NULL,
    pos_y decimal(19,2) NULL,
    pos_z decimal(19,2) NULL,
    key_x decimal(19,2) NULL,
    key_y decimal(19,2) NULL,
    key_z decimal(19,2) NULL,
    version_sequence bigint NULL,
    model_last_update datetime2 NULL,
    version_last_update datetime2 NULL,
    login_id nvarchar(256) NULL,
    user_name nvarchar(256) NULL,
    company_name nvarchar(256) NULL
);

INSERT INTO #eqp (
    instance_id, instance_nm, division_name, sub1, sub2,
    pos_x, pos_y, pos_z, key_x, key_y, key_z,
    version_sequence, model_last_update, version_last_update,
    login_id, user_name, company_name
)
SELECT
    CONVERT(uniqueidentifier, mi.INSTANCE_ID),
    COALESCE(NULLIF(CONVERT(nvarchar(512), mi.INSTANCE_NM), N''), CONVERT(nvarchar(512), mt.DISPLAY_NM)),
    CONVERT(nvarchar(256), div0.DIVISION_VALUE),
    CONVERT(nvarchar(256), div1.DIVISION_VALUE),
    CONVERT(nvarchar(256), div2.DIVISION_VALUE),
    CONVERT(decimal(19,2), mi.POSX),
    CONVERT(decimal(19,2), mi.POSY),
    CONVERT(decimal(19,2), mi.POSZ),
    CONVERT(decimal(19,2), mi.POSX),
    CONVERT(decimal(19,2), mi.POSY),
    CONVERT(decimal(19,2), mi.POSZ),
    CONVERT(bigint, mi.VERSION_SEQUENCE),
    mi.LAST_UPDATE,
    v.LAST_UPDATE,
    CONVERT(nvarchar(256), nu.LOGIN_ID),
    CONVERT(nvarchar(256), nu.USER_NAME),
    CONVERT(nvarchar(256), nu.COMPANY_NAME)
FROM remote_monami.monami.dbo.tb_modelinstances AS mi WITH (NOLOCK)
LEFT JOIN remote_monami.monami.dbo.tb_modeltemplates AS mt WITH (NOLOCK)
    ON mt.MODEL_TEMPLATE_ID = mi.MODEL_TEMPLATE_ID
   AND mt.version_sequence < 1000000000
LEFT JOIN remote_monami.monami.dbo.tb_division AS div0 WITH (NOLOCK)
    ON LOWER(CONVERT(nvarchar(36), CONVERT(uniqueidentifier, div0.DIVISION_ID)))
       = LOWER(LTRIM(RTRIM(CONVERT(nvarchar(128), mt.DIVISION_ID))))
   AND div0.version_sequence < 1000000000
LEFT JOIN remote_monami.monami.dbo.tb_division AS div1 WITH (NOLOCK)
    ON LOWER(CONVERT(nvarchar(36), CONVERT(uniqueidentifier, div1.DIVISION_ID)))
       = LOWER(LTRIM(RTRIM(CONVERT(nvarchar(128), mt.SUBDIVISION_1_ID))))
   AND div1.version_sequence < 1000000000
LEFT JOIN remote_monami.monami.dbo.tb_division AS div2 WITH (NOLOCK)
    ON LOWER(CONVERT(nvarchar(36), CONVERT(uniqueidentifier, div2.DIVISION_ID)))
       = LOWER(LTRIM(RTRIM(CONVERT(nvarchar(128), mt.SUBDIVISION_2_ID))))
   AND div2.version_sequence < 1000000000
LEFT JOIN remote_monami.monami.dbo.TB_VERSIONS AS v WITH (NOLOCK)
    ON v.VERSION_NUMBER = mi.VERSION_SEQUENCE
LEFT JOIN remote_monami.monami.dbo.TB_NEW_USERS AS nu WITH (NOLOCK)
    ON nu.USER_ID = v.USER_ID
WHERE mi.version_sequence < 1000000000
  AND CONVERT(decimal(19,2), mi.POSX) IS NOT NULL
  AND CONVERT(decimal(19,2), mi.POSY) IS NOT NULL
  AND CONVERT(decimal(19,2), mi.POSZ) IS NOT NULL
  AND NOT (
        CONVERT(decimal(19,2), mi.POSX) = 0
        AND CONVERT(decimal(19,2), mi.POSY) = 0
        AND CONVERT(decimal(19,2), mi.POSZ) = 0
      )
  AND CONVERT(bigint, ROUND(CONVERT(float, mi.POSZ), 0)) < 100000
  -- 설비 포함 (OR)
  AND (
        CONVERT(int, div0.DIVISION_TYPE) = 0
        OR CONVERT(bigint, mi.MODEL_TYPE) IN (50594049, 50694048, 50594303) -- Equipment / Equipments / EtcEquipment
        OR LOWER(LTRIM(RTRIM(CONVERT(nvarchar(256), mt.FAMILY_KEY)))) = N'equipment'
        OR LOWER(LTRIM(RTRIM(CONVERT(nvarchar(256), div1.DIVISION_VALUE)))) LIKE N'7-%'
      )
  -- Sub1 필수(설비 division 맥락). 비어 있으면 제외.
  AND NULLIF(LTRIM(RTRIM(CONVERT(nvarchar(256), div1.DIVISION_VALUE))), N'') IS NOT NULL
  AND LOWER(LTRIM(RTRIM(CONVERT(nvarchar(256), div1.DIVISION_VALUE)))) NOT IN (
        N'bim', N'3-template', N'5-electrical'
      )
  AND LOWER(LTRIM(RTRIM(CONVERT(nvarchar(256), div1.DIVISION_VALUE)))) NOT LIKE N'%structure%'
  AND LOWER(LTRIM(RTRIM(CONVERT(nvarchar(256), div1.DIVISION_VALUE)))) NOT LIKE N'%wall%'
  AND LOWER(LTRIM(RTRIM(CONVERT(nvarchar(256), div1.DIVISION_VALUE)))) NOT LIKE N'%floor%'
  AND LOWER(LTRIM(RTRIM(CONVERT(nvarchar(256), div1.DIVISION_VALUE)))) NOT LIKE N'%column%'
  AND LOWER(LTRIM(RTRIM(CONVERT(nvarchar(256), div1.DIVISION_VALUE)))) NOT LIKE N'%beam%'
  AND LOWER(LTRIM(RTRIM(CONVERT(nvarchar(256), div1.DIVISION_VALUE)))) NOT IN (N'grating')
  -- 노즐·댐퍼·건축·구조·피팅형 MODEL_TYPE 제외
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
  AND LOWER(COALESCE(NULLIF(CONVERT(nvarchar(512), mi.INSTANCE_NM), N''), CONVERT(nvarchar(512), mt.DISPLAY_NM), N''))
        NOT LIKE N'%nozzle%'
  AND LOWER(COALESCE(NULLIF(CONVERT(nvarchar(512), mi.INSTANCE_NM), N''), CONVERT(nvarchar(512), mt.DISPLAY_NM), N''))
        NOT LIKE N'%노즐%';

CREATE CLUSTERED INDEX ix_eqp ON #eqp(instance_id);
CREATE NONCLUSTERED INDEX ix_eqp_xyz ON #eqp(key_x, key_y, key_z);
CREATE NONCLUSTERED INDEX ix_eqp_xy ON #eqp(key_x, key_y);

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
FROM remote_monami.monami.dbo.tb_attributes AS a WITH (NOLOCK)
WHERE a.version_sequence < 1000000000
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
    MAX(CASE WHEN a.attribute_nm = N'tag' THEN a.attribute_val END),
    MAX(CASE WHEN a.attribute_nm = N'Construction-code' THEN a.attribute_val END)
FROM #attr_named AS a
INNER JOIN #eqp AS e
    ON e.instance_id = a.owner_id
WHERE a.owner_id IS NOT NULL
GROUP BY a.owner_id;

DROP TABLE #attr_named;

CREATE CLUSTERED INDEX ix_eqp_attr ON #eqp_attr(owner_id);

-- 건설코드 Delete 설비 제외
DELETE e
FROM #eqp AS e
INNER JOIN #eqp_attr AS a
    ON a.owner_id = e.instance_id
WHERE LOWER(ISNULL(a.construction_code, N'')) LIKE N'%delete%';

CREATE TABLE #dup_xyz (
    key_x decimal(19,2) NOT NULL,
    key_y decimal(19,2) NOT NULL,
    key_z decimal(19,2) NOT NULL,
    eqp_count int NOT NULL,
    latest_model_last_update datetime2 NULL,
    latest_version_last_update datetime2 NULL
);

INSERT INTO #dup_xyz (
    key_x, key_y, key_z, eqp_count,
    latest_model_last_update, latest_version_last_update
)
SELECT
    key_x,
    key_y,
    key_z,
    COUNT(*),
    MAX(model_last_update),
    MAX(version_last_update)
FROM #eqp
GROUP BY key_x, key_y, key_z
HAVING COUNT(*) >= 2;

CREATE CLUSTERED INDEX ix_dup_xyz ON #dup_xyz(key_x, key_y, key_z);

CREATE TABLE #dup_xy (
    key_x decimal(19,2) NOT NULL,
    key_y decimal(19,2) NOT NULL,
    eqp_count int NOT NULL,
    distinct_z int NOT NULL
);

INSERT INTO #dup_xy (key_x, key_y, eqp_count, distinct_z)
SELECT
    key_x,
    key_y,
    COUNT(*),
    COUNT(DISTINCT key_z)
FROM #eqp
GROUP BY key_x, key_y
HAVING COUNT(*) >= 2
   AND COUNT(DISTINCT key_z) >= 2;

CREATE CLUSTERED INDEX ix_dup_xy ON #dup_xy(key_x, key_y);

-- 결과 1: XYZ 완전 동일 중복 요약
SELECT
    d.key_x AS pos_x,
    d.key_y AS pos_y,
    d.key_z AS pos_z,
    d.eqp_count,
    d.latest_model_last_update,
    d.latest_version_last_update,
    N'XYZ 동일' AS dup_kind
FROM #dup_xyz AS d
ORDER BY d.eqp_count DESC, d.latest_model_last_update DESC, d.key_x, d.key_y, d.key_z;

-- 결과 2: XYZ 동일 중복 설비 상세
SELECT
    d.eqp_count,
    e.key_x AS pos_x,
    e.key_y AS pos_y,
    e.key_z AS pos_z,
    a.tag,
    e.instance_nm AS object_name,
    a.construction_code,
    e.division_name,
    e.sub1 AS subdivision1,
    e.sub2 AS subdivision2,
    e.version_sequence,
    e.model_last_update,
    e.version_last_update,
    e.login_id,
    e.user_name,
    e.company_name,
    e.instance_id
FROM #eqp AS e
INNER JOIN #dup_xyz AS d
    ON d.key_x = e.key_x
   AND d.key_y = e.key_y
   AND d.key_z = e.key_z
LEFT JOIN #eqp_attr AS a
    ON a.owner_id = e.instance_id
ORDER BY
    d.eqp_count DESC,
    e.key_x,
    e.key_y,
    e.key_z,
    e.model_last_update DESC,
    a.tag,
    e.instance_nm,
    e.instance_id;

-- 결과 3: XY만 같고 Z가 다른 그룹(참고)
SELECT
    d.key_x AS pos_x,
    d.key_y AS pos_y,
    d.eqp_count,
    d.distinct_z AS distinct_z_count,
    N'XY 동일·Z 상이' AS dup_kind
FROM #dup_xy AS d
ORDER BY d.eqp_count DESC, d.key_x, d.key_y;

-- 모수 한 줄 (+ Sub1 분포 참고는 결과 5)
SELECT
    (SELECT COUNT(*) FROM #eqp) AS division_equipment_count,
    (SELECT COUNT(*) FROM #dup_xyz) AS xyz_duplicate_group_count,
    (SELECT ISNULL(SUM(eqp_count), 0) FROM #dup_xyz) AS xyz_duplicate_equipment_count,
    (SELECT COUNT(*) FROM #dup_xy) AS xy_same_z_diff_group_count;

-- 결과 5: 모수 Sub1 분포 (1-main 만 나오는지 바로 확인)
SELECT
    ISNULL(e.sub1, N'(null)') AS subdivision1,
    COUNT(*) AS equipment_count
FROM #eqp AS e
GROUP BY e.sub1
ORDER BY COUNT(*) DESC, e.sub1;

DROP TABLE #dup_xy;
DROP TABLE #dup_xyz;
DROP TABLE #eqp_attr;
DROP TABLE #eqp;
GO
