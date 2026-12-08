-- DDW 사용자·기간 Version 감사
-- 문서: docs/DDW_UserVersionAudit_KO.md
--
-- 반드시 최신(TB_MODELINSTANCES)과 과거(TB_MODELINSTANCES_HIST)를 모두 찾는다.
-- 한쪽만 조회하면 안 된다. 대상 INSTANCE = live 스탬프 ∪ HIST 스탬프.
-- live는 최신 한 행, HIST는 과거 버전 스냅샷. 배치 후 위치·속성 조정은 삭제가 아니다.
--
-- Linked Server: remote_monami.monami.dbo
-- TRY_CONVERT / TRY_CAST 금지. binary INSTANCE_ID만 CONVERT(uniqueidentifier, ...).
-- 예약어 별칭 금지 (RowCount 등 → StampRowCount).
--
-- 순서: A0 → A → B → C → D → E → F → G
-- 각 배치 DECLARE의 @UserId / @From / @To / @UserName 을 고친다.

SET NOCOUNT ON;
SET TRANSACTION ISOLATION LEVEL READ UNCOMMITTED;
GO

/* =====================================================================
   A0. HIST / 속성 HIST 테이블·열 존재 확인 (한 번만)
   ===================================================================== */
SELECT
    t.TABLE_SCHEMA,
    t.TABLE_NAME,
    c.COLUMN_NAME,
    c.DATA_TYPE,
    c.CHARACTER_MAXIMUM_LENGTH
FROM remote_monami.monami.INFORMATION_SCHEMA.TABLES AS t
INNER JOIN remote_monami.monami.INFORMATION_SCHEMA.COLUMNS AS c
    ON c.TABLE_SCHEMA = t.TABLE_SCHEMA
   AND c.TABLE_NAME = t.TABLE_NAME
WHERE t.TABLE_TYPE = N'BASE TABLE'
  AND LOWER(t.TABLE_NAME) IN
  (
      N'tb_modelinstances',
      N'tb_modelinstances_hist',
      N'tb_attributes',
      N'tb_attributes_hist'
  )
  AND LOWER(c.COLUMN_NAME) IN
  (
      N'instance_id',
      N'owner_id',
      N'model_template_id',
      N'posx',
      N'posy',
      N'posz',
      N'last_update',
      N'version_sequence',
      N'attribute_nm',
      N'attribute_val'
  )
ORDER BY t.TABLE_NAME, c.ORDINAL_POSITION;
GO

/* =====================================================================
   A. user_name → user_id
   ===================================================================== */
DECLARE @UserName nvarchar(256) = N'여기_USER_NAME';

SELECT
    nu.USER_ID,
    CONVERT(nvarchar(256), nu.LOGIN_ID) AS LoginId,
    CONVERT(nvarchar(256), nu.USER_NAME) AS UserName,
    CONVERT(nvarchar(256), nu.COMPANY_NAME) AS CompanyName
FROM remote_monami.monami.dbo.TB_NEW_USERS AS nu WITH (NOLOCK)
WHERE LTRIM(RTRIM(CONVERT(nvarchar(256), nu.USER_NAME))) = LTRIM(RTRIM(@UserName))
   OR LTRIM(RTRIM(CONVERT(nvarchar(256), nu.LOGIN_ID))) = LTRIM(RTRIM(@UserName));
GO

/* =====================================================================
   B. 기간 안 User1의 version_number
   ===================================================================== */
DECLARE @UserId int = 0;
DECLARE @From datetime2 = '2026-01-01';
DECLARE @To   datetime2 = '2026-12-31 23:59:59';

SELECT
    v.VERSION_NUMBER,
    v.USER_ID,
    v.LAST_UPDATE
FROM remote_monami.monami.dbo.TB_VERSIONS AS v WITH (NOLOCK)
WHERE v.USER_ID = @UserId
  AND v.LAST_UPDATE >= @From
  AND v.LAST_UPDATE <= @To
ORDER BY v.LAST_UPDATE, v.VERSION_NUMBER;
GO

/* =====================================================================
   C. live만 vs HIST 포함 건수 비교
   HistOnlyApprox = HIST에는 User1 스탬프가 있는데 live 스탬프는 이미 다른 버전
   ===================================================================== */
DECLARE @UserId int = 0;
DECLARE @From datetime2 = '2026-01-01';
DECLARE @To   datetime2 = '2026-12-31 23:59:59';

;WITH UserVer AS
(
    SELECT v.VERSION_NUMBER
    FROM remote_monami.monami.dbo.TB_VERSIONS AS v WITH (NOLOCK)
    WHERE v.USER_ID = @UserId
      AND v.LAST_UPDATE >= @From
      AND v.LAST_UPDATE <= @To
),
LiveHit AS
(
    SELECT DISTINCT mi.INSTANCE_ID
    FROM remote_monami.monami.dbo.TB_MODELINSTANCES AS mi WITH (NOLOCK)
    INNER JOIN UserVer AS uv
        ON uv.VERSION_NUMBER = mi.VERSION_SEQUENCE
),
HistHit AS
(
    SELECT DISTINCT h.INSTANCE_ID
    FROM remote_monami.monami.dbo.TB_MODELINSTANCES_HIST AS h WITH (NOLOCK)
    INNER JOIN UserVer AS uv
        ON uv.VERSION_NUMBER = h.VERSION_SEQUENCE
)
SELECT
    (SELECT COUNT(*) FROM LiveHit) AS LiveStampInstanceCount,
    (SELECT COUNT(*) FROM HistHit) AS HistStampInstanceCount,
    (
        SELECT COUNT(*)
        FROM HistHit AS hh
        WHERE NOT EXISTS
        (
            SELECT 1 FROM LiveHit AS lh WHERE lh.INSTANCE_ID = hh.INSTANCE_ID
        )
    ) AS HistOnlyNotOnLiveStampCount;
GO

/* =====================================================================
   D. 누락 의심 InstanceId: live 현재 + HIST에 User1 버전 행이 있는지
   #Missing 에 GUID를 넣는다.
   ===================================================================== */
DECLARE @UserId int = 0;
DECLARE @From datetime2 = '2026-01-01';
DECLARE @To   datetime2 = '2026-12-31 23:59:59';

IF OBJECT_ID('tempdb..#Missing') IS NOT NULL DROP TABLE #Missing;
CREATE TABLE #Missing
(
    InstanceId uniqueidentifier NOT NULL PRIMARY KEY
);

/* 예:
INSERT INTO #Missing (InstanceId) VALUES
    ('00000000-0000-0000-0000-000000000001');
*/

;WITH UserVer AS
(
    SELECT v.VERSION_NUMBER
    FROM remote_monami.monami.dbo.TB_VERSIONS AS v WITH (NOLOCK)
    WHERE v.USER_ID = @UserId
      AND v.LAST_UPDATE >= @From
      AND v.LAST_UPDATE <= @To
)
SELECT
    m.InstanceId,

    live.VERSION_SEQUENCE AS LiveVersionSequence,
    live.POSX AS LivePosX,
    live.POSY AS LivePosY,
    live.POSZ AS LivePosZ,
    live.LAST_UPDATE AS LiveModelLastUpdate,
    vLive.USER_ID AS LiveUserId,
    CONVERT(nvarchar(256), nuLive.USER_NAME) AS LiveUserName,

    hist.VERSION_SEQUENCE AS HistUser1VersionSequence,
    hist.POSX AS HistPosX,
    hist.POSY AS HistPosY,
    hist.POSZ AS HistPosZ,
    hist.LAST_UPDATE AS HistModelLastUpdate,

    CASE
        WHEN live.INSTANCE_ID IS NULL THEN N'no_live_row'
        WHEN hist.INSTANCE_ID IS NULL THEN N'no_hist_user1_row'
        WHEN live.VERSION_SEQUENCE = hist.VERSION_SEQUENCE THEN N'live_still_user1'
        ELSE N'live_moved_after_user1'
    END AS AuditState
FROM #Missing AS m
LEFT JOIN remote_monami.monami.dbo.TB_MODELINSTANCES AS live WITH (NOLOCK)
    ON CONVERT(uniqueidentifier, live.INSTANCE_ID) = m.InstanceId
LEFT JOIN remote_monami.monami.dbo.TB_VERSIONS AS vLive WITH (NOLOCK)
    ON vLive.VERSION_NUMBER = live.VERSION_SEQUENCE
LEFT JOIN remote_monami.monami.dbo.TB_NEW_USERS AS nuLive WITH (NOLOCK)
    ON nuLive.USER_ID = vLive.USER_ID
OUTER APPLY
(
    SELECT TOP 1
        h.INSTANCE_ID,
        h.VERSION_SEQUENCE,
        h.POSX,
        h.POSY,
        h.POSZ,
        h.LAST_UPDATE
    FROM remote_monami.monami.dbo.TB_MODELINSTANCES_HIST AS h WITH (NOLOCK)
    INNER JOIN UserVer AS uv
        ON uv.VERSION_NUMBER = h.VERSION_SEQUENCE
    WHERE CONVERT(uniqueidentifier, h.INSTANCE_ID) = m.InstanceId
    ORDER BY h.VERSION_SEQUENCE DESC
) AS hist;
GO

/* =====================================================================
   E. HIST에서 User1 버전 스냅샷 샘플 (후속 수정으로 live에서 빠진 것 위주)
   ===================================================================== */
DECLARE @UserId int = 0;
DECLARE @From datetime2 = '2026-01-01';
DECLARE @To   datetime2 = '2026-12-31 23:59:59';

;WITH UserVer AS
(
    SELECT v.VERSION_NUMBER
    FROM remote_monami.monami.dbo.TB_VERSIONS AS v WITH (NOLOCK)
    WHERE v.USER_ID = @UserId
      AND v.LAST_UPDATE >= @From
      AND v.LAST_UPDATE <= @To
),
HistUser1 AS
(
    SELECT
        h.INSTANCE_ID,
        h.VERSION_SEQUENCE AS HistVersionSequence,
        h.POSX AS HistPosX,
        h.POSY AS HistPosY,
        h.POSZ AS HistPosZ,
        h.LAST_UPDATE AS HistLastUpdate,
        h.MODEL_TEMPLATE_ID
    FROM remote_monami.monami.dbo.TB_MODELINSTANCES_HIST AS h WITH (NOLOCK)
    INNER JOIN UserVer AS uv
        ON uv.VERSION_NUMBER = h.VERSION_SEQUENCE
)
SELECT TOP 100
    CONVERT(uniqueidentifier, hu.INSTANCE_ID) AS InstanceId,
    hu.HistVersionSequence,
    hu.HistPosX,
    hu.HistPosY,
    hu.HistPosZ,
    hu.HistLastUpdate,
    live.VERSION_SEQUENCE AS LiveVersionSequence,
    live.POSX AS LivePosX,
    live.POSY AS LivePosY,
    live.POSZ AS LivePosZ,
    CONVERT(nvarchar(256), nu.USER_NAME) AS LiveUserName,
    CASE
        WHEN live.INSTANCE_ID IS NULL THEN N'no_live'
        WHEN live.VERSION_SEQUENCE = hu.HistVersionSequence THEN N'same_stamp'
        ELSE N'live_after_hist'
    END AS CompareState
FROM HistUser1 AS hu
LEFT JOIN remote_monami.monami.dbo.TB_MODELINSTANCES AS live WITH (NOLOCK)
    ON live.INSTANCE_ID = hu.INSTANCE_ID
LEFT JOIN remote_monami.monami.dbo.TB_VERSIONS AS v WITH (NOLOCK)
    ON v.VERSION_NUMBER = live.VERSION_SEQUENCE
LEFT JOIN remote_monami.monami.dbo.TB_NEW_USERS AS nu WITH (NOLOCK)
    ON nu.USER_ID = v.USER_ID
ORDER BY
    CASE
        WHEN live.INSTANCE_ID IS NULL THEN 0
        WHEN live.VERSION_SEQUENCE = hu.HistVersionSequence THEN 2
        ELSE 1
    END,
    hu.HistVersionSequence,
    hu.INSTANCE_ID;
GO

/* =====================================================================
   F. 추출: 최신(live) ∪ 과거(HIST) 모두
   - 대상 INSTANCE = User1 기간 version 이 live에 있는 것
                     ∪ 같은 version 이 HIST에 있는 것
   - 한쪽만 있어도 결과에 포함한다 (live만 / hist만 / 둘 다)
   - User1 기간 스냅샷(Stamp*) + 현재 live 좌표·작업자를 한 행에 붙인다
   - 한 INSTANCE에 User1 버전이 여러 번이면 가장 큰 version_sequence 1건
   - 속성: User1은 TB_ATTRIBUTES_HIST(없으면 주석), 현재는 TB_ATTRIBUTES
   ===================================================================== */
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
/* 과거 HIST */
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
/* 최신 live */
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
),
StampRaw AS
(
    SELECT *, N'hist' AS StampSource FROM StampHist
    UNION ALL
    SELECT *, N'live' AS StampSource FROM StampLive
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
                CASE WHEN sr.StampSource = N'hist' THEN 0 ELSE 1 END
        ) AS StampRank
    FROM StampRaw AS sr
),
TargetModel AS
(
    SELECT
        r.InstanceIdRaw,
        CONVERT(uniqueidentifier, r.InstanceIdRaw) AS InstanceId,
        r.ModelTemplateIdRaw,
        r.StampPosX,
        r.StampPosY,
        r.StampPosZ,
        r.StampModelLastUpdate,
        r.StampVersionSequence,
        r.User1VersionLastUpdate,
        r.StampSource,
        CASE WHEN EXISTS
        (
            SELECT 1 FROM StampHist AS sh WHERE sh.InstanceIdRaw = r.InstanceIdRaw
        ) THEN 1 ELSE 0 END AS FoundInHist,
        CASE WHEN EXISTS
        (
            SELECT 1 FROM StampLive AS sl WHERE sl.InstanceIdRaw = r.InstanceIdRaw
        ) THEN 1 ELSE 0 END AS FoundInLive
    FROM StampRanked AS r
    WHERE r.StampRank = 1
),
/* 속성 HIST (테이블 없으면 이 CTE와 아래 LEFT JOIN AttrUser1 을 주석) */
AttrHistRanked AS
(
    SELECT
        t.InstanceId,
        LOWER(LTRIM(RTRIM(CONVERT(nvarchar(256), a.ATTRIBUTE_NM)))) AS AttributeName,
        LTRIM(RTRIM(CONVERT(nvarchar(2000), a.ATTRIBUTE_VAL))) AS AttributeValue,
        a.VERSION_SEQUENCE AS AttributeVersionSequence,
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
        MAX(CASE WHEN AttributeName = N'bay' THEN AttributeValue END) AS BayAtUser1,
        MAX(CASE WHEN AttributeName = N'construction-code' THEN AttributeVersionSequence END) AS ConstructionCodeVerUser1,
        MAX(CASE WHEN AttributeName = N'tag' THEN AttributeVersionSequence END) AS TagVerUser1,
        MAX(CASE WHEN AttributeName = N'bay' THEN AttributeVersionSequence END) AS BayVerUser1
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
        a.VERSION_SEQUENCE AS AttributeVersionSequence,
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
        MAX(CASE WHEN AttributeName = N'bay' THEN AttributeValue END) AS BayLive,
        MAX(CASE WHEN AttributeName = N'construction-code' THEN AttributeVersionSequence END) AS ConstructionCodeVerLive,
        MAX(CASE WHEN AttributeName = N'tag' THEN AttributeVersionSequence END) AS TagVerLive,
        MAX(CASE WHEN AttributeName = N'bay' THEN AttributeVersionSequence END) AS BayVerLive
    FROM AttrLiveRanked
    WHERE AttrRank = 1
    GROUP BY InstanceId
)
SELECT
    tm.InstanceId,
    tm.FoundInHist,
    tm.FoundInLive,
    tm.StampSource,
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

    CASE
        WHEN live.INSTANCE_ID IS NULL THEN N'no_live'
        WHEN live.VERSION_SEQUENCE = tm.StampVersionSequence THEN N'same_stamp'
        ELSE N'adjusted_after_stamp'
    END AS PositionAuditState,

    LTRIM(RTRIM(CONVERT(nvarchar(512), mt.DISPLAY_NM))) AS DisplayName,
    LTRIM(RTRIM(CONVERT(nvarchar(128), mt.DIVISION_ID))) AS DivisionId,
    CONVERT(nvarchar(256), div0.DIVISION_VALUE) AS DivisionName,
    LTRIM(RTRIM(CONVERT(nvarchar(128), mt.SUBDIVISION_1_ID))) AS Subdivision1Id,
    CONVERT(nvarchar(256), sub1.DIVISION_VALUE) AS Subdivision1Name,
    LTRIM(RTRIM(CONVERT(nvarchar(128), mt.SUBDIVISION_2_ID))) AS Subdivision2Id,
    CONVERT(nvarchar(256), sub2.DIVISION_VALUE) AS Subdivision2Name,

    au.ConstructionCodeAtUser1,
    au.TagAtUser1,
    au.BayAtUser1,
    au.ConstructionCodeVerUser1,
    au.TagVerUser1,
    au.BayVerUser1,

    al.ConstructionCodeLive,
    al.TagLive,
    al.BayLive,
    al.ConstructionCodeVerLive,
    al.TagVerLive,
    al.BayVerLive

FROM TargetModel AS tm

LEFT JOIN remote_monami.monami.dbo.TB_MODELINSTANCES AS live WITH (NOLOCK)
    ON live.INSTANCE_ID = tm.InstanceIdRaw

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

/* =====================================================================
   G. (선택) 배관 live 스탬프 건수 — 모델과 혼동 방지
   배관 HIST가 있으면 TB_PIPEINSTANCES_HIST 로 같은 패턴을 복제한다.
   ===================================================================== */
DECLARE @UserId int = 0;
DECLARE @From datetime2 = '2026-01-01';
DECLARE @To   datetime2 = '2026-12-31 23:59:59';

;WITH UserVer AS
(
    SELECT v.VERSION_NUMBER
    FROM remote_monami.monami.dbo.TB_VERSIONS AS v WITH (NOLOCK)
    WHERE v.USER_ID = @UserId
      AND v.LAST_UPDATE >= @From
      AND v.LAST_UPDATE <= @To
)
SELECT
    COUNT(*) AS LivePipeRowsWithUserStamp
FROM remote_monami.monami.dbo.TB_PIPEINSTANCES AS pi WITH (NOLOCK)
INNER JOIN UserVer AS uv
    ON uv.VERSION_NUMBER = pi.VERSION_SEQUENCE
WHERE pi.VERSION_SEQUENCE < 1000000000;
GO
