-- 모든 pump fore-line POC를 기준으로 middle foreline X, Y 일치·불일치를 한 결과에 출력한다.
-- 높이 posz 는 비교하지 않는다. 명칭은 대소문자를 무시한다.
--
-- 이 카탈로그는 monami TbStar 다.
-- Subdivision 은 tb_division.division_value 다.
-- tag 는 tb_attributes.attribute_nm = 'tag' 이다.
-- 건설코드는 tb_attributes.attribute_nm = 'Construction-code' 이다.
-- 좌표는 tb_modelinstances, tb_pocinstances 의 POSX, POSY, POSZ 다.
--
-- DDW가 표시·관리하는 소수점 2자리를 decimal(19,2)로 고정해 정확히 비교한다.
-- float를 직접 비교하지 않고, 정수 반올림도 하지 않는다. 47279.11은 양쪽 모두 47279.11이어야 일치다.
-- 같은 소수 2자리 X,Y 키에 진공 POC 1개와 middle foreline 1개만 있으면 일치다.
-- 결과는 POC당 정확히 한 행이다. 정확 일치 Middle과 가장 가까운 Middle의 이름·ID·좌표를 함께 보여 준다.
-- 허용 오차 범위 조인은 하지 않는다. 서로 다른 좌표를 일치시키는 오탐을 막는다.
--
-- 연결 서버 SELECT 를 파생 테이블로 감싸 별칭을 다시 읽지 않는다.
-- 임시 테이블은 CREATE TABLE 로 열을 먼저 선언한다.
-- SSMS 에서 스크립트 전체를 실행한다. GO 가 배치를 나눈다.
--
-- pump: Subdivision1 = 4-pcs, Subdivision2 = pump
--   설비명에 _LL_ 이 있으면 로드락 펌프라 모수에서 뺀다.
-- 진공 POC: owner_type 768, POC template name 에 fore-line
--   POC 이름에 (LL) 또는 (PS) 가 있으면 그 POC 는 모수에서 뺀다.
-- middle foreline: Subdivision1 = 기타, Subdivision2 = middle foreline
-- live 는 version_sequence < 1000000000 이다.
-- 연결 서버나 카탈로그가 다르면 remote_monami.monami 를 바꾼다.
-- 이 DDW SSMS 는 TRY_CONVERT/TRY_CAST 를 지원하지 않는다.
-- INSTANCE_ID/OWNER_ID 는 varbinary(16)이므로 CONVERT(uniqueidentifier, ...)가 안전하다.
-- 템플릿 Subdivision ID는 문자 열에 공백/비정상 값이 있으므로 GUID로 변환하지 않는다.
-- tb_division.division_id는 binary ID이므로 uniqueidentifier를 거쳐 GUID 문자열로 바꿔 비교한다.

SET NOCOUNT ON;
SET TRANSACTION ISOLATION LEVEL READ UNCOMMITTED;

IF OBJECT_ID('tempdb..#model') IS NOT NULL DROP TABLE #model;
IF OBJECT_ID('tempdb..#pump') IS NOT NULL DROP TABLE #pump;
IF OBJECT_ID('tempdb..#attr_named') IS NOT NULL DROP TABLE #attr_named;
IF OBJECT_ID('tempdb..#pump_attr') IS NOT NULL DROP TABLE #pump_attr;
IF OBJECT_ID('tempdb..#vac') IS NOT NULL DROP TABLE #vac;
IF OBJECT_ID('tempdb..#mid') IS NOT NULL DROP TABLE #mid;
IF OBJECT_ID('tempdb..#fit_at') IS NOT NULL DROP TABLE #fit_at;
IF OBJECT_ID('tempdb..#poc_at') IS NOT NULL DROP TABLE #poc_at;
GO

CREATE TABLE #model (
    instance_id uniqueidentifier NOT NULL,
    instance_nm nvarchar(512) NULL,
    sub1 nvarchar(256) NULL,
    sub2 nvarchar(256) NULL,
    pos_x decimal(19,2) NULL,
    pos_y decimal(19,2) NULL,
    pos_z decimal(19,2) NULL,
    key_x decimal(19,2) NULL,
    key_y decimal(19,2) NULL
);

INSERT INTO #model (
    instance_id, instance_nm, sub1, sub2, pos_x, pos_y, pos_z, key_x, key_y
)
SELECT
    CONVERT(uniqueidentifier, mi.INSTANCE_ID),
    COALESCE(NULLIF(CONVERT(nvarchar(512), mi.INSTANCE_NM), N''), CONVERT(nvarchar(512), mt.DISPLAY_NM)),
    LOWER(CONVERT(nvarchar(256), div1.DIVISION_VALUE)),
    LOWER(CONVERT(nvarchar(256), div2.DIVISION_VALUE)),
    CONVERT(decimal(19,2), mi.POSX),
    CONVERT(decimal(19,2), mi.POSY),
    CONVERT(decimal(19,2), mi.POSZ),
    CONVERT(decimal(19,2), mi.POSX),
    CONVERT(decimal(19,2), mi.POSY)
FROM remote_monami.monami.dbo.tb_modelinstances AS mi WITH (NOLOCK)
LEFT JOIN remote_monami.monami.dbo.tb_modeltemplates AS mt WITH (NOLOCK)
    ON mt.MODEL_TEMPLATE_ID = mi.MODEL_TEMPLATE_ID
   AND mt.version_sequence < 1000000000
LEFT JOIN remote_monami.monami.dbo.tb_division AS div1 WITH (NOLOCK)
    ON LOWER(CONVERT(nvarchar(36), CONVERT(uniqueidentifier, div1.DIVISION_ID)))
       = LOWER(LTRIM(RTRIM(CONVERT(nvarchar(128), mt.SUBDIVISION_1_ID))))
   AND div1.version_sequence < 1000000000
LEFT JOIN remote_monami.monami.dbo.tb_division AS div2 WITH (NOLOCK)
    ON LOWER(CONVERT(nvarchar(36), CONVERT(uniqueidentifier, div2.DIVISION_ID)))
       = LOWER(LTRIM(RTRIM(CONVERT(nvarchar(128), mt.SUBDIVISION_2_ID))))
   AND div2.version_sequence < 1000000000
WHERE mi.version_sequence < 1000000000
  AND (
        (
            LOWER(CONVERT(nvarchar(256), div1.DIVISION_VALUE)) = N'4-pcs'
            AND LOWER(CONVERT(nvarchar(256), div2.DIVISION_VALUE)) = N'pump'
        )
        OR (
            LOWER(CONVERT(nvarchar(256), div1.DIVISION_VALUE)) = N'기타'
            AND LOWER(CONVERT(nvarchar(256), div2.DIVISION_VALUE)) = N'middle foreline'
        )
      );

CREATE CLUSTERED INDEX ix_model ON #model(instance_id);

CREATE TABLE #pump (
    instance_id uniqueidentifier NOT NULL,
    instance_nm nvarchar(512) NULL,
    pos_x decimal(19,2) NULL,
    pos_y decimal(19,2) NULL,
    pos_z decimal(19,2) NULL
);

INSERT INTO #pump (instance_id, instance_nm, pos_x, pos_y, pos_z)
SELECT instance_id, instance_nm, pos_x, pos_y, pos_z
FROM #model
WHERE sub1 = N'4-pcs'
  AND sub2 = N'pump'
  AND LOWER(ISNULL(instance_nm, N'')) NOT LIKE N'%\_ll\_%' ESCAPE N'\';

CREATE CLUSTERED INDEX ix_pump ON #pump(instance_id);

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

CREATE TABLE #pump_attr (
    owner_id uniqueidentifier NOT NULL,
    tag nvarchar(512) NULL,
    construction_code nvarchar(512) NULL
);

INSERT INTO #pump_attr (owner_id, tag, construction_code)
SELECT
    a.owner_id,
    MAX(CASE WHEN a.attribute_nm = N'tag' THEN a.attribute_val END),
    MAX(CASE WHEN a.attribute_nm = N'Construction-code' THEN a.attribute_val END)
FROM #attr_named AS a
INNER JOIN #pump AS p
    ON p.instance_id = a.owner_id
WHERE a.owner_id IS NOT NULL
GROUP BY a.owner_id;

DROP TABLE #attr_named;

CREATE CLUSTERED INDEX ix_pump_attr ON #pump_attr(owner_id);

CREATE TABLE #vac (
    pump_id uniqueidentifier NOT NULL,
    pump_tag nvarchar(512) NULL,
    pump_name nvarchar(512) NULL,
    pump_construction_code nvarchar(512) NULL,
    pump_x decimal(19,2) NULL,
    pump_y decimal(19,2) NULL,
    pump_z decimal(19,2) NULL,
    poc_id uniqueidentifier NULL,
    poc_name nvarchar(512) NULL,
    pos_x decimal(19,2) NULL,
    pos_y decimal(19,2) NULL,
    pos_z decimal(19,2) NULL,
    key_x decimal(19,2) NULL,
    key_y decimal(19,2) NULL
);

INSERT INTO #vac (
    pump_id, pump_tag, pump_name, pump_construction_code,
    pump_x, pump_y, pump_z,
    poc_id, poc_name, pos_x, pos_y, pos_z, key_x, key_y
)
SELECT
    pump.instance_id,
    attr.tag,
    pump.instance_nm,
    attr.construction_code,
    pump.pos_x,
    pump.pos_y,
    pump.pos_z,
    CONVERT(uniqueidentifier, p.INSTANCE_ID),
    CONVERT(nvarchar(512), pt.POC_TEMPLATE_NM),
    CONVERT(decimal(19,2), p.POSX),
    CONVERT(decimal(19,2), p.POSY),
    CONVERT(decimal(19,2), p.POSZ),
    CONVERT(decimal(19,2), p.POSX),
    CONVERT(decimal(19,2), p.POSY)
FROM #pump AS pump
LEFT JOIN #pump_attr AS attr
    ON attr.owner_id = pump.instance_id
INNER JOIN remote_monami.monami.dbo.tb_pocinstances AS p WITH (NOLOCK)
    ON CONVERT(uniqueidentifier, p.OWNER_INSTANCE_ID) = pump.instance_id
   AND p.version_sequence < 1000000000
   AND LTRIM(RTRIM(CONVERT(nvarchar(32), p.OWNER_TYPE))) = N'768'
INNER JOIN remote_monami.monami.dbo.tb_poctemplates AS pt WITH (NOLOCK)
    ON pt.POC_TEMPLATE_ID = p.POC_TEMPLATE_ID
   AND pt.version_sequence < 1000000000
WHERE REPLACE(REPLACE(LOWER(CONVERT(nvarchar(512), pt.POC_TEMPLATE_NM)), N'-', N''), N' ', N'') LIKE N'%foreline%'
  AND LOWER(CONVERT(nvarchar(512), pt.POC_TEMPLATE_NM)) NOT LIKE N'%(ll)%'
  AND LOWER(CONVERT(nvarchar(512), pt.POC_TEMPLATE_NM)) NOT LIKE N'%(ps)%';

CREATE CLUSTERED INDEX ix_vac_key ON #vac(key_x, key_y);

CREATE TABLE #mid (
    middle_id uniqueidentifier NOT NULL,
    middle_name nvarchar(512) NULL,
    pos_x decimal(19,2) NULL,
    pos_y decimal(19,2) NULL,
    pos_z decimal(19,2) NULL,
    key_x decimal(19,2) NOT NULL,
    key_y decimal(19,2) NOT NULL
);

INSERT INTO #mid (
    middle_id, middle_name, pos_x, pos_y, pos_z, key_x, key_y
)
SELECT instance_id, instance_nm, pos_x, pos_y, pos_z, key_x, key_y
FROM #model
WHERE sub1 = N'기타'
  AND sub2 = N'middle foreline'
  AND key_x IS NOT NULL
  AND key_y IS NOT NULL;

CREATE CLUSTERED INDEX ix_mid_key ON #mid(key_x, key_y);

CREATE TABLE #fit_at (
    key_x decimal(19,2) NOT NULL,
    key_y decimal(19,2) NOT NULL,
    fit_count int NOT NULL
);

INSERT INTO #fit_at (key_x, key_y, fit_count)
SELECT key_x, key_y, COUNT(*)
FROM #mid
GROUP BY key_x, key_y;

CREATE UNIQUE CLUSTERED INDEX ix_fit_at ON #fit_at(key_x, key_y);

CREATE TABLE #poc_at (
    key_x decimal(19,2) NOT NULL,
    key_y decimal(19,2) NOT NULL,
    poc_count int NOT NULL
);

INSERT INTO #poc_at (key_x, key_y, poc_count)
SELECT key_x, key_y, COUNT(*)
FROM #vac
WHERE key_x IS NOT NULL
  AND key_y IS NOT NULL
GROUP BY key_x, key_y;

CREATE UNIQUE CLUSTERED INDEX ix_poc_at ON #poc_at(key_x, key_y);

SELECT
    CASE
        WHEN v.key_x IS NULL OR v.key_y IS NULL THEN N'좌표없음'
        WHEN ISNULL(f.fit_count, 0) = 0 THEN N'middle foreline 없음'
        WHEN f.fit_count > 1 THEN N'middle foreline 여러개'
        WHEN ISNULL(pa.poc_count, 0) > 1 THEN N'진공POC 여러개'
        ELSE N'일치'
    END AS align_result,

    v.pump_id,
    v.pump_tag,
    v.pump_name,
    v.pump_construction_code,
    v.pump_x,
    v.pump_y,
    v.pump_z,
    v.poc_id,
    v.poc_name,
    v.pos_x AS poc_x,
    v.pos_y AS poc_y,
    v.pos_z AS poc_z,
    v.key_x AS poc_key_x_2dp,
    v.key_y AS poc_key_y_2dp,

    ISNULL(f.fit_count, 0) AS middle_count_at_xy,
    ISNULL(pa.poc_count, 0) AS poc_count_at_xy,

    exact_mid.middle_id AS exact_middle_instance_id,
    exact_mid.middle_name AS exact_middle_name,
    exact_mid.pos_x AS exact_middle_x,
    exact_mid.pos_y AS exact_middle_y,
    exact_mid.pos_z AS exact_middle_z,

    nearest_mid.middle_id AS nearest_middle_instance_id,
    nearest_mid.middle_name AS nearest_middle_name,
    nearest_mid.pos_x AS nearest_middle_x,
    nearest_mid.pos_y AS nearest_middle_y,
    nearest_mid.pos_z AS nearest_middle_z,
    CONVERT(decimal(19,2), nearest_mid.pos_x - v.pos_x) AS nearest_delta_x,
    CONVERT(decimal(19,2), nearest_mid.pos_y - v.pos_y) AS nearest_delta_y,
    CONVERT(
        decimal(19,2),
        ABS(nearest_mid.pos_x - v.pos_x) + ABS(nearest_mid.pos_y - v.pos_y)
    ) AS nearest_xy_manhattan_distance
FROM #vac AS v
LEFT JOIN #fit_at AS f
    ON f.key_x = v.key_x
   AND f.key_y = v.key_y
LEFT JOIN #poc_at AS pa
    ON pa.key_x = v.key_x
   AND pa.key_y = v.key_y
OUTER APPLY (
    SELECT TOP 1
        m.middle_id,
        m.middle_name,
        m.pos_x,
        m.pos_y,
        m.pos_z
    FROM #mid AS m
    WHERE m.key_x = v.key_x
      AND m.key_y = v.key_y
    ORDER BY m.middle_id
) AS exact_mid
OUTER APPLY (
    SELECT TOP 1
        m.middle_id,
        m.middle_name,
        m.pos_x,
        m.pos_y,
        m.pos_z
    FROM #mid AS m
    WHERE v.pos_x IS NOT NULL
      AND v.pos_y IS NOT NULL
    ORDER BY
        ABS(m.pos_x - v.pos_x) + ABS(m.pos_y - v.pos_y),
        ABS(m.pos_x - v.pos_x),
        ABS(m.pos_y - v.pos_y),
        m.middle_id
) AS nearest_mid
ORDER BY
    CASE
        WHEN v.key_x IS NULL OR v.key_y IS NULL THEN 1
        WHEN ISNULL(f.fit_count, 0) = 0 THEN 2
        WHEN f.fit_count > 1 THEN 3
        WHEN ISNULL(pa.poc_count, 0) > 1 THEN 4
        ELSE 5
    END,
    v.pump_tag,
    v.pump_name,
    v.poc_name,
    v.poc_id;
