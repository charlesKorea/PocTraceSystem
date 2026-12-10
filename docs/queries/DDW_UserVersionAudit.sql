-- DDW 사용자·기간 모델 추출 (최종 F만)
-- 문서: docs/DDW_UserVersionAudit_KO.md
--
-- 최신 TB_MODELINSTANCES ∪ 과거 TB_MODELINSTANCES_HIST
-- live.version_sequence >= 1000000000 (삭제) 제외
-- 진단용 열(FoundIn*, StampSource, *Id, *VerUser1 등) 미출력
--
-- Linked Server: remote_monami.monami.dbo
-- TRY_CONVERT / TRY_CAST 금지. binary INSTANCE_ID만 CONVERT(uniqueidentifier, ...).
-- 예약어 별칭 금지.
--
-- @UserId / @From / @To 를 고친 뒤 실행한다.
-- TB_ATTRIBUTES_HIST 가 없으면 AttrHistRanked·AttrUser1 CTE와 au 조인을 주석 처리한다.

SET NOCOUNT ON;
SET TRANSACTION ISOLATION LEVEL READ UNCOMMITTED;

DECLARE @UserId int = 0;
DECLARE @From datetime2 = '2026-01-01';
DECLARE @To   datetime2 = '2026-12-31 23:59:59';

;WITH UserVer AS
(
    SELECT
        v.VERSION_NUMBER,
        v.LAST_UPDATE AS VersionLastUpdate
    FROM remote_monami.monami.dbo.TB_VERSIONS AS v WITH (NOLOCK)
    WHERE v.USER_ID = @UserId
      AND v.LAST_UPDATE >= @From
      AND v.LAST_UPDATE <= @To
),
StampHist AS
(
    SELECT
        h.INSTANCE_ID AS InstanceIdRaw,
        h.MODEL_TEMPLATE_ID AS ModelTemplateIdRaw,
        h.POSX AS StampPosX,
        h.POSY AS StampPosY,
        h.POSZ AS StampPosZ,
        h.LAST_UPDATE AS StampModelLastUpdate,
        h.VERSION_SEQUENCE AS StampVersionSequence,
        uv.VersionLastUpdate AS User1VersionLastUpdate
    FROM remote_monami.monami.dbo.TB_MODELINSTANCES_HIST AS h WITH (NOLOCK)
    INNER JOIN UserVer AS uv
        ON uv.VERSION_NUMBER = h.VERSION_SEQUENCE
),
StampLive AS
(
    SELECT
        mi.INSTANCE_ID AS InstanceIdRaw,
        mi.MODEL_TEMPLATE_ID AS ModelTemplateIdRaw,
        mi.POSX AS StampPosX,
        mi.POSY AS StampPosY,
        mi.POSZ AS StampPosZ,
        mi.LAST_UPDATE AS StampModelLastUpdate,
        mi.VERSION_SEQUENCE AS StampVersionSequence,
        uv.VersionLastUpdate AS User1VersionLastUpdate
    FROM remote_monami.monami.dbo.TB_MODELINSTANCES AS mi WITH (NOLOCK)
    INNER JOIN UserVer AS uv
        ON uv.VERSION_NUMBER = mi.VERSION_SEQUENCE
    WHERE mi.VERSION_SEQUENCE < 1000000000
),
StampRaw AS
(
    SELECT
        InstanceIdRaw,
        ModelTemplateIdRaw,
        StampPosX,
        StampPosY,
        StampPosZ,
        StampModelLastUpdate,
        StampVersionSequence,
        User1VersionLastUpdate,
        0 AS PreferLive
    FROM StampHist

    UNION ALL

    SELECT
        InstanceIdRaw,
        ModelTemplateIdRaw,
        StampPosX,
        StampPosY,
        StampPosZ,
        StampModelLastUpdate,
        StampVersionSequence,
        User1VersionLastUpdate,
        1 AS PreferLive
    FROM StampLive
),
StampRanked AS
(
    SELECT
        sr.*,
        ROW_NUMBER() OVER
        (
            PARTITION BY sr.InstanceIdRaw
            ORDER BY
                sr.StampVersionSequence DESC,
                sr.PreferLive ASC
        ) AS StampRank
    FROM StampRaw AS sr
),
TargetModel AS
(
    SELECT
        InstanceIdRaw,
        CONVERT(uniqueidentifier, InstanceIdRaw) AS InstanceId,
        ModelTemplateIdRaw,
        StampPosX,
        StampPosY,
        StampPosZ,
        StampModelLastUpdate,
        StampVersionSequence,
        User1VersionLastUpdate
    FROM StampRanked
    WHERE StampRank = 1
),
AttrHistRanked AS
(
    SELECT
        t.InstanceId,
        LOWER(LTRIM(RTRIM(CONVERT(nvarchar(256), a.ATTRIBUTE_NM)))) AS AttributeName,
        LTRIM(RTRIM(CONVERT(nvarchar(2000), a.ATTRIBUTE_VAL))) AS AttributeValue,
        ROW_NUMBER() OVER
        (
            PARTITION BY
                t.InstanceId,
                LOWER(LTRIM(RTRIM(CONVERT(nvarchar(256), a.ATTRIBUTE_NM))))
            ORDER BY a.VERSION_SEQUENCE DESC
        ) AS AttrRank
    FROM TargetModel AS t
    INNER JOIN remote_monami.monami.dbo.TB_ATTRIBUTES_HIST AS a WITH (NOLOCK)
        ON a.OWNER_ID = t.InstanceIdRaw
    INNER JOIN UserVer AS uv
        ON uv.VERSION_NUMBER = a.VERSION_SEQUENCE
    WHERE LOWER(LTRIM(RTRIM(CONVERT(nvarchar(256), a.ATTRIBUTE_NM)))) IN
          (N'construction-code', N'tag', N'bay')
),
AttrUser1 AS
(
    SELECT
        InstanceId,
        MAX(CASE WHEN AttributeName = N'construction-code' THEN AttributeValue END) AS ConstructionCodeAtUser1,
        MAX(CASE WHEN AttributeName = N'tag' THEN AttributeValue END) AS TagAtUser1,
        MAX(CASE WHEN AttributeName = N'bay' THEN AttributeValue END) AS BayAtUser1
    FROM AttrHistRanked
    WHERE AttrRank = 1
    GROUP BY InstanceId
),
AttrLiveRanked AS
(
    SELECT
        t.InstanceId,
        LOWER(LTRIM(RTRIM(CONVERT(nvarchar(256), a.ATTRIBUTE_NM)))) AS AttributeName,
        LTRIM(RTRIM(CONVERT(nvarchar(2000), a.ATTRIBUTE_VAL))) AS AttributeValue,
        ROW_NUMBER() OVER
        (
            PARTITION BY
                t.InstanceId,
                LOWER(LTRIM(RTRIM(CONVERT(nvarchar(256), a.ATTRIBUTE_NM))))
            ORDER BY a.VERSION_SEQUENCE DESC
        ) AS AttrRank
    FROM TargetModel AS t
    INNER JOIN remote_monami.monami.dbo.TB_ATTRIBUTES AS a WITH (NOLOCK)
        ON a.OWNER_ID = t.InstanceIdRaw
    WHERE a.VERSION_SEQUENCE < 1000000000
      AND LOWER(LTRIM(RTRIM(CONVERT(nvarchar(256), a.ATTRIBUTE_NM)))) IN
          (N'construction-code', N'tag', N'bay')
),
AttrLive AS
(
    SELECT
        InstanceId,
        MAX(CASE WHEN AttributeName = N'construction-code' THEN AttributeValue END) AS ConstructionCodeLive,
        MAX(CASE WHEN AttributeName = N'tag' THEN AttributeValue END) AS TagLive,
        MAX(CASE WHEN AttributeName = N'bay' THEN AttributeValue END) AS BayLive
    FROM AttrLiveRanked
    WHERE AttrRank = 1
    GROUP BY InstanceId
)
SELECT
    tm.InstanceId,
    tm.StampVersionSequence,
    tm.User1VersionLastUpdate,
    tm.StampPosX,
    tm.StampPosY,
    tm.StampPosZ,
    tm.StampModelLastUpdate,

    live.VERSION_SEQUENCE AS LiveVersionSequence,
    live.POSX AS LivePosX,
    live.POSY AS LivePosY,
    live.POSZ AS LivePosZ,
    live.LAST_UPDATE AS LiveModelLastUpdate,
    CONVERT(nvarchar(256), nuLive.USER_NAME) AS LiveUserName,

    LTRIM(RTRIM(CONVERT(nvarchar(512), mt.DISPLAY_NM))) AS DisplayName,
    CONVERT(nvarchar(256), div0.DIVISION_VALUE) AS DivisionName,
    CONVERT(nvarchar(256), sub1.DIVISION_VALUE) AS Subdivision1Name,
    CONVERT(nvarchar(256), sub2.DIVISION_VALUE) AS Subdivision2Name,

    au.ConstructionCodeAtUser1,
    au.TagAtUser1,
    au.BayAtUser1,

    al.ConstructionCodeLive,
    al.TagLive,
    al.BayLive

FROM TargetModel AS tm

LEFT JOIN remote_monami.monami.dbo.TB_MODELINSTANCES AS live WITH (NOLOCK)
    ON live.INSTANCE_ID = tm.InstanceIdRaw
   AND live.VERSION_SEQUENCE < 1000000000

LEFT JOIN remote_monami.monami.dbo.TB_VERSIONS AS vLive WITH (NOLOCK)
    ON vLive.VERSION_NUMBER = live.VERSION_SEQUENCE

LEFT JOIN remote_monami.monami.dbo.TB_NEW_USERS AS nuLive WITH (NOLOCK)
    ON nuLive.USER_ID = vLive.USER_ID

LEFT JOIN remote_monami.monami.dbo.TB_MODELTEMPLATES AS mt WITH (NOLOCK)
    ON mt.MODEL_TEMPLATE_ID = tm.ModelTemplateIdRaw
   AND mt.VERSION_SEQUENCE < 1000000000

LEFT JOIN remote_monami.monami.dbo.TB_DIVISION AS div0 WITH (NOLOCK)
    ON LOWER(CONVERT(nvarchar(36), CONVERT(uniqueidentifier, div0.DIVISION_ID)))
       = LOWER(LTRIM(RTRIM(CONVERT(nvarchar(128), mt.DIVISION_ID))))
   AND div0.VERSION_SEQUENCE < 1000000000

LEFT JOIN remote_monami.monami.dbo.TB_DIVISION AS sub1 WITH (NOLOCK)
    ON LOWER(CONVERT(nvarchar(36), CONVERT(uniqueidentifier, sub1.DIVISION_ID)))
       = LOWER(LTRIM(RTRIM(CONVERT(nvarchar(128), mt.SUBDIVISION_1_ID))))
   AND sub1.VERSION_SEQUENCE < 1000000000

LEFT JOIN remote_monami.monami.dbo.TB_DIVISION AS sub2 WITH (NOLOCK)
    ON LOWER(CONVERT(nvarchar(36), CONVERT(uniqueidentifier, sub2.DIVISION_ID)))
       = LOWER(LTRIM(RTRIM(CONVERT(nvarchar(128), mt.SUBDIVISION_2_ID))))
   AND sub2.VERSION_SEQUENCE < 1000000000

LEFT JOIN AttrUser1 AS au
    ON au.InstanceId = tm.InstanceId

LEFT JOIN AttrLive AS al
    ON al.InstanceId = tm.InstanceId

ORDER BY
    tm.StampVersionSequence,
    tm.InstanceId;
GO
