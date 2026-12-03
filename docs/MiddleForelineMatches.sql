-- pump fore-line POC 와 middle foreline 피팅의 X, Y 1:1 일치 목록.
-- docs/MiddleForelineAlign.sql 과 같은 모수·제외 조건·1mm 반올림 기준이다.
-- 한 정수 X,Y에 진공 POC 1개와 middle foreline 1개만 있을 때만 출력한다.
-- Pump와 Middle Foreline의 이름, Instance ID, 원좌표와 차이를 함께 보여 준다.
--
-- 이 카탈로그는 monami TbStar 다.
-- Subdivision 은 tb_division.division_value 다.
-- 좌표는 tb_modelinstances, tb_pocinstances 의 POSX, POSY, POSZ 다.
-- 높이 posz 는 일치 판정에 쓰지 않는다.
--
-- pump: Subdivision1 = 4-pcs, Subdivision2 = pump
--   설비명에 _LL_ 이 있으면 로드락 펌프라 모수에서 뺀다.
-- 진공 POC: owner_type 768, POC template name 에 fore-line
--   POC 이름에 (LL) 또는 (PS) 가 있으면 그 POC 는 모수에서 뺀다.
-- middle foreline: Subdivision1 = 기타, Subdivision2 = middle foreline, 객체명에 foreline
-- live 는 version_sequence < 1000000000 이다.
-- 연결 서버나 카탈로그가 다르면 remote_monami.monami 를 바꾼다.
--
-- 이 DDW SSMS 는 TRY_CONVERT/TRY_CAST 를 지원하지 않는다.
-- INSTANCE_ID/OWNER_ID 는 varbinary(16)이므로 CONVERT(uniqueidentifier, ...)가 안전하다.
-- 템플릿 Subdivision ID는 문자 열에 공백/비정상 값이 있으므로 GUID로 변환하지 않고,
-- 유효한 tb_division.division_id 쪽을 문자열로 바꿔 비교한다.

SET NOCOUNT ON;
SET TRANSACTION ISOLATION LEVEL READ UNCOMMITTED;

IF OBJECT_ID('tempdb..#model') IS NOT NULL DROP TABLE #model;
IF OBJECT_ID('tempdb..#pump') IS NOT NULL DROP TABLE #pump;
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
    pos_x float NULL,
    pos_y float NULL,
    pos_z float NULL,
    key_x int NULL,
    key_y int NULL
);

INSERT INTO #model (
    instance_id, instance_nm, sub1, sub2,
    pos_x, pos_y, pos_z, key_x, key_y
)
SELECT
    CONVERT(uniqueidentifier, mi.INSTANCE_ID),
    COALESCE(
        NULLIF(CONVERT(nvarchar(512), mi.INSTANCE_NM), N''),
        CONVERT(nvarchar(512), mt.DISPLAY_NM)
    ),
    LOWER(CONVERT(nvarchar(256), div1.DIVISION_VALUE)),
    LOWER(CONVERT(nvarchar(256), div2.DIVISION_VALUE)),
    CONVERT(float, ROUND(mi.POSX, 2)),
    CONVERT(float, ROUND(mi.POSY, 2)),
    CONVERT(float, ROUND(mi.POSZ, 2)),
    CONVERT(int, ROUND(mi.POSX, 0)),
    CONVERT(int, ROUND(mi.POSY, 0))
FROM remote_monami.monami.dbo.tb_modelinstances AS mi WITH (NOLOCK)
LEFT JOIN remote_monami.monami.dbo.tb_modeltemplates AS mt WITH (NOLOCK)
    ON mt.MODEL_TEMPLATE_ID = mi.MODEL_TEMPLATE_ID
   AND mt.version_sequence < 1000000000
LEFT JOIN remote_monami.monami.dbo.tb_division AS div1 WITH (NOLOCK)
    ON LOWER(CONVERT(nvarchar(128), div1.DIVISION_ID))
       = LOWER(LTRIM(RTRIM(CONVERT(nvarchar(128), mt.SUBDIVISION_1_ID))))
   AND div1.version_sequence < 1000000000
LEFT JOIN remote_monami.monami.dbo.tb_division AS div2 WITH (NOLOCK)
    ON LOWER(CONVERT(nvarchar(128), div2.DIVISION_ID))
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
            AND LOWER(ISNULL(
                COALESCE(
                    NULLIF(CONVERT(nvarchar(512), mi.INSTANCE_NM), N''),
                    CONVERT(nvarchar(512), mt.DISPLAY_NM)
                ),
                N''
            )) LIKE N'%foreline%'
        )
      );

CREATE CLUSTERED INDEX ix_model ON #model(instance_id);

CREATE TABLE #pump (
    instance_id uniqueidentifier NOT NULL,
    instance_nm nvarchar(512) NULL,
    pos_x float NULL,
    pos_y float NULL,
    pos_z float NULL
);

INSERT INTO #pump (instance_id, instance_nm, pos_x, pos_y, pos_z)
SELECT instance_id, instance_nm, pos_x, pos_y, pos_z
FROM #model
WHERE sub1 = N'4-pcs'
  AND sub2 = N'pump'
  AND LOWER(ISNULL(instance_nm, N'')) NOT LIKE N'%\_ll\_%' ESCAPE N'\';

CREATE CLUSTERED INDEX ix_pump ON #pump(instance_id);

CREATE TABLE #vac (
    pump_id uniqueidentifier NOT NULL,
    pump_name nvarchar(512) NULL,
    pump_x float NULL,
    pump_y float NULL,
    pump_z float NULL,
    poc_id uniqueidentifier NOT NULL,
    poc_name nvarchar(512) NULL,
    poc_x float NULL,
    poc_y float NULL,
    poc_z float NULL,
    key_x int NULL,
    key_y int NULL
);

INSERT INTO #vac (
    pump_id, pump_name, pump_x, pump_y, pump_z,
    poc_id, poc_name, poc_x, poc_y, poc_z, key_x, key_y
)
SELECT
    pump.instance_id,
    pump.instance_nm,
    pump.pos_x,
    pump.pos_y,
    pump.pos_z,
    CONVERT(uniqueidentifier, p.INSTANCE_ID),
    CONVERT(nvarchar(512), pt.POC_TEMPLATE_NM),
    CONVERT(float, ROUND(p.POSX, 2)),
    CONVERT(float, ROUND(p.POSY, 2)),
    CONVERT(float, ROUND(p.POSZ, 2)),
    CONVERT(int, ROUND(p.POSX, 0)),
    CONVERT(int, ROUND(p.POSY, 0))
FROM #pump AS pump
INNER JOIN remote_monami.monami.dbo.tb_pocinstances AS p WITH (NOLOCK)
    ON CONVERT(uniqueidentifier, p.OWNER_INSTANCE_ID) = pump.instance_id
   AND p.version_sequence < 1000000000
   AND LTRIM(RTRIM(CONVERT(nvarchar(32), p.OWNER_TYPE))) = N'768'
INNER JOIN remote_monami.monami.dbo.tb_poctemplates AS pt WITH (NOLOCK)
    ON pt.POC_TEMPLATE_ID = p.POC_TEMPLATE_ID
   AND pt.version_sequence < 1000000000
WHERE LOWER(CONVERT(nvarchar(512), pt.POC_TEMPLATE_NM)) LIKE N'%fore-line%'
  AND LOWER(CONVERT(nvarchar(512), pt.POC_TEMPLATE_NM)) NOT LIKE N'%(ll)%'
  AND LOWER(CONVERT(nvarchar(512), pt.POC_TEMPLATE_NM)) NOT LIKE N'%(ps)%';

CREATE CLUSTERED INDEX ix_vac_key ON #vac(key_x, key_y);

CREATE TABLE #mid (
    middle_id uniqueidentifier NOT NULL,
    middle_name nvarchar(512) NULL,
    pos_x float NULL,
    pos_y float NULL,
    pos_z float NULL,
    key_x int NOT NULL,
    key_y int NOT NULL
);

INSERT INTO #mid (
    middle_id, middle_name, pos_x, pos_y, pos_z, key_x, key_y
)
SELECT
    instance_id,
    instance_nm,
    pos_x,
    pos_y,
    pos_z,
    key_x,
    key_y
FROM #model
WHERE sub1 = N'기타'
  AND sub2 = N'middle foreline'
  AND LOWER(ISNULL(instance_nm, N'')) LIKE N'%foreline%'
  AND key_x IS NOT NULL
  AND key_y IS NOT NULL;

CREATE CLUSTERED INDEX ix_mid_key ON #mid(key_x, key_y);

CREATE TABLE #fit_at (
    key_x int NOT NULL,
    key_y int NOT NULL,
    fit_count int NOT NULL
);

INSERT INTO #fit_at (key_x, key_y, fit_count)
SELECT key_x, key_y, COUNT(*)
FROM #mid
GROUP BY key_x, key_y;

CREATE UNIQUE CLUSTERED INDEX ix_fit_at ON #fit_at(key_x, key_y);

CREATE TABLE #poc_at (
    key_x int NOT NULL,
    key_y int NOT NULL,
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
    N'일치' AS align_result,

    v.pump_id AS pump_instance_id,
    v.pump_name,
    v.pump_x,
    v.pump_y,
    v.pump_z,

    v.poc_id AS foreline_poc_instance_id,
    v.poc_name AS foreline_poc_name,
    v.poc_x AS foreline_poc_x,
    v.poc_y AS foreline_poc_y,
    v.poc_z AS foreline_poc_z,

    m.middle_id AS middle_foreline_instance_id,
    m.middle_name AS middle_foreline_name,
    m.pos_x AS middle_foreline_x,
    m.pos_y AS middle_foreline_y,
    m.pos_z AS middle_foreline_z,

    v.key_x AS matched_x_1mm,
    v.key_y AS matched_y_1mm,
    CONVERT(float, ROUND(m.pos_x - v.poc_x, 2)) AS delta_x,
    CONVERT(float, ROUND(m.pos_y - v.poc_y, 2)) AS delta_y
FROM #vac AS v
INNER JOIN #poc_at AS pa
    ON pa.key_x = v.key_x
   AND pa.key_y = v.key_y
   AND pa.poc_count = 1
INNER JOIN #fit_at AS fa
    ON fa.key_x = v.key_x
   AND fa.key_y = v.key_y
   AND fa.fit_count = 1
INNER JOIN #mid AS m
    ON m.key_x = v.key_x
   AND m.key_y = v.key_y
ORDER BY
    v.pump_name,
    v.pump_id,
    v.poc_name,
    m.middle_name,
    m.middle_id;
