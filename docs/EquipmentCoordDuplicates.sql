-- 현재 배치된 division 설비(삽입점) 좌표 중복을 찾는다.
-- MiddleForelineAlign.sql · DDW_UserVersionAudit.sql 과 같은 monami TbStar / SSMS 규칙을 쓴다.
--
-- 이 카탈로그는 monami TbStar 다.
-- Division / Subdivision 은 tb_division 이다.
-- tag 는 tb_attributes.attribute_nm = 'tag' 이다.
-- 건설코드는 tb_attributes.attribute_nm = 'Construction-code' 이다.
-- 좌표는 tb_modelinstances 의 POSX, POSY, POSZ (객체 삽입점) 다.
--
-- 「division 설비」판정은 Core DdwGraphMapping.IsEquipment 와 맞춘다.
--   - 템플릿 Division.DIVISION_TYPE = 0
--   - Subdivision1 이름 있음
--   - Sub1 이 BIM / 3-template / 5-electrical 이 아님
--   - COMPOSITE_YN <> 0
--   - PARENT_INSTANCE_ID 없음(빈 GUID)
--   - 건설코드에 Delete 없음
--   - POSZ 반올림 정수 < 100000
--   - (0,0,0) 좌표 제외
--
-- HIST 필요 여부 (DDW_UserVersionAudit.sql 대비):
--   UserVersionAudit 는 「특정 사용자가 기간 안 version 으로 건드린 설비」를 찾으므로
--   이후 위치·속성 조정으로 live 스탬프가 바뀐 건을 TB_MODELINSTANCES_HIST 로 복원한다.
--   본 쿼리는 「지금 live 에 배치된 설비끼리 삽입점 XYZ 가 겹치는가」만 본다.
--   과거 HIST 좌표를 모수에 넣으면 현재 배치에 없는 가상 중복이 생기므로
--   TB_MODELINSTANCES_HIST / TB_ATTRIBUTES_HIST 는 쓰지 않는다.
--   작업자·시각은 live.version_sequence = TB_VERSIONS.version_number,
--   TB_NEW_USERS 조인으로 붙인다(배관·UserVersionAudit LiveUserName 과 동일).
--
-- DDW가 표시·관리하는 소수점 2자리를 decimal(19,2)로 고정해 정확히 비교한다.
-- float를 직접 비교하지 않는다. 47279.11은 양쪽 모두 47279.11이어야 동일이다.
--
-- 결과 1: XYZ 키가 같은 설비가 2개 이상인 그룹 요약(+그룹 내 최신 last_update)
-- 결과 2: 그 그룹에 속한 설비 상세(Tag·건설코드·Division·좌표·user·last_update)
-- 결과 3: XY만 같고 Z는 다른 그룹(적층·높이만 다른 배치) 요약 — 참고용
--
-- 연결 서버나 카탈로그가 다르면 remote_monami.monami 를 바꾼다.
-- 이 DDW SSMS 는 TRY_CONVERT/TRY_CAST 를 지원하지 않는다.
-- INSTANCE_ID/OWNER_ID/PARENT 는 varbinary(16)이므로 CONVERT(uniqueidentifier, ...)가 안전하다.
-- 템플릿 Division/Subdivision ID는 문자 열에 공백/비정상 값이 있으므로 GUID로 변환하지 않는다.
-- tb_division.division_id는 binary ID이므로 uniqueidentifier를 거쳐 GUID 문자열로 바꿔 비교한다.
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
    model_type int NULL,
    family_key nvarchar(256) NULL,
    pos_x decimal(19,2) NULL,
    pos_y decimal(19,2) NULL,
    pos_z decimal(19,2) NULL,
    key_x decimal(19,2) NULL,
    key_y decimal(19,2) NULL,
    key_z decimal(19,2) NULL,
    version_sequence bigint NULL,
    model_last_update datetime2 NULL,
    version_last_update datetime2 NULL,
    user_id int NULL,
    login_id nvarchar(256) NULL,
    user_name nvarchar(256) NULL,
    company_name nvarchar(256) NULL
);

INSERT INTO #eqp (
    instance_id, instance_nm, division_name, sub1, sub2,
    model_type, family_key,
    pos_x, pos_y, pos_z, key_x, key_y, key_z,
    version_sequence, model_last_update, version_last_update,
    user_id, login_id, user_name, company_name
)
SELECT
    CONVERT(uniqueidentifier, mi.INSTANCE_ID),
    COALESCE(NULLIF(CONVERT(nvarchar(512), mi.INSTANCE_NM), N''), CONVERT(nvarchar(512), mt.DISPLAY_NM)),
    CONVERT(nvarchar(256), div0.DIVISION_VALUE),
    CONVERT(nvarchar(256), div1.DIVISION_VALUE),
    CONVERT(nvarchar(256), div2.DIVISION_VALUE),
    CONVERT(int, mi.MODEL_TYPE),
    CONVERT(nvarchar(256), mt.FAMILY_KEY),
    CONVERT(decimal(19,2), mi.POSX),
    CONVERT(decimal(19,2), mi.POSY),
    CONVERT(decimal(19,2), mi.POSZ),
    CONVERT(decimal(19,2), mi.POSX),
    CONVERT(decimal(19,2), mi.POSY),
    CONVERT(decimal(19,2), mi.POSZ),
    CONVERT(bigint, mi.VERSION_SEQUENCE),
    mi.LAST_UPDATE,
    v.LAST_UPDATE,
    CONVERT(int, v.USER_ID),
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
  AND CONVERT(int, div0.DIVISION_TYPE) = 0
  AND NULLIF(LTRIM(RTRIM(CONVERT(nvarchar(256), div1.DIVISION_VALUE))), N'') IS NOT NULL
  AND LOWER(LTRIM(RTRIM(CONVERT(nvarchar(256), div1.DIVISION_VALUE)))) NOT IN (
        N'bim', N'3-template', N'5-electrical'
      )
  AND ISNULL(CONVERT(int, mi.COMPOSITE_YN), 0) <> 0
  AND (
        mi.PARENT_INSTANCE_ID IS NULL
        OR CONVERT(uniqueidentifier, mi.PARENT_INSTANCE_ID)
           = CONVERT(uniqueidentifier, 0x00000000000000000000000000000000)
      )
  AND CONVERT(decimal(19,2), mi.POSX) IS NOT NULL
  AND CONVERT(decimal(19,2), mi.POSY) IS NOT NULL
  AND CONVERT(decimal(19,2), mi.POSZ) IS NOT NULL
  AND NOT (
        CONVERT(decimal(19,2), mi.POSX) = 0
        AND CONVERT(decimal(19,2), mi.POSY) = 0
        AND CONVERT(decimal(19,2), mi.POSZ) = 0
      )
  AND CONVERT(bigint, ROUND(CONVERT(float, mi.POSZ), 0)) < 100000;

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

-- 결과 2: XYZ 동일 중복 설비 상세 (+ user / last_update)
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
    e.model_type,
    e.family_key,
    e.version_sequence,
    e.model_last_update,
    e.version_last_update,
    e.user_id,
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

-- 모수 한 줄
SELECT
    (SELECT COUNT(*) FROM #eqp) AS division_equipment_count,
    (SELECT COUNT(*) FROM #dup_xyz) AS xyz_duplicate_group_count,
    (SELECT ISNULL(SUM(eqp_count), 0) FROM #dup_xyz) AS xyz_duplicate_equipment_count,
    (SELECT COUNT(*) FROM #dup_xy) AS xy_same_z_diff_group_count;

DROP TABLE #dup_xy;
DROP TABLE #dup_xyz;
DROP TABLE #eqp_attr;
DROP TABLE #eqp;
GO
