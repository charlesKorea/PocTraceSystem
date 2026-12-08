-- DDW 사용자·기간 Version 감사 / 누락 진단 / 추출
-- 문서: docs/DDW_UserVersionAudit_KO.md
-- SSMS에서 배치(GO) 단위로 실행한다. Linked Server: remote_monami.monami.dbo
-- TRY_CONVERT / TRY_CAST 금지. binary INSTANCE_ID만 CONVERT(uniqueidentifier, ...).
--
-- 사용 순서: A → B → C → (누락 ID 있으면 D) → E → F
-- 파라미터는 각 배치 앞 DECLARE를 고친다.

SET NOCOUNT ON;
SET TRANSACTION ISOLATION LEVEL READ UNCOMMITTED;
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
   B. 기간 안 User1의 version_number 목록
   LAST_UPDATE 경계는 현장 시계에 맞게 조정한다.
   ===================================================================== */
DECLARE @UserId int = 0; /* A 결과 USER_ID */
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
   C. 그 version들이 지금 live 모델에 몇 건 찍혀 있는지 (기존 IN 방식 건수)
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
    COUNT(*) AS LiveModelRowsWithUserStamp,
    COUNT(DISTINCT mi.INSTANCE_ID) AS DistinctInstances
FROM remote_monami.monami.dbo.TB_MODELINSTANCES AS mi WITH (NOLOCK)
INNER JOIN UserVer AS uv
    ON uv.VERSION_NUMBER = mi.VERSION_SEQUENCE
WHERE mi.VERSION_SEQUENCE < 1000000000;
GO

/* =====================================================================
   D. 누락으로 의심되는 InstanceId(GUID) 진단
   User1 기간에 없어진 객체가 지금 누구 버전인지 증명한다.
   #Missing 에 CONVERT(uniqueidentifier, '...') 로 ID를 넣는다.
   ===================================================================== */
IF OBJECT_ID('tempdb..#Missing') IS NOT NULL DROP TABLE #Missing;
CREATE TABLE #Missing
(
    InstanceId uniqueidentifier NOT NULL PRIMARY KEY
);

/* 예:
INSERT INTO #Missing (InstanceId) VALUES
    ('00000000-0000-0000-0000-000000000001'),
    ('00000000-0000-0000-0000-000000000002');
*/

SELECT
    m.InstanceId,
    mi.VERSION_SEQUENCE AS CurrentModelVersionSequence,
    mi.POSX,
    mi.POSY,
    mi.POSZ,
    mi.LAST_UPDATE AS ModelLastUpdate,
    CASE
        WHEN mi.INSTANCE_ID IS NULL THEN N'not_found'
        WHEN mi.VERSION_SEQUENCE >= 1000000000 THEN N'deleted_row'
        ELSE N'live'
    END AS RowState,
    v.USER_ID AS CurrentUserId,
    v.LAST_UPDATE AS VersionLastUpdate,
    CONVERT(nvarchar(256), nu.USER_NAME) AS CurrentUserName,
    CONVERT(nvarchar(256), nu.LOGIN_ID) AS CurrentLoginId
FROM #Missing AS m
LEFT JOIN remote_monami.monami.dbo.TB_MODELINSTANCES AS mi WITH (NOLOCK)
    ON CONVERT(uniqueidentifier, mi.INSTANCE_ID) = m.InstanceId
LEFT JOIN remote_monami.monami.dbo.TB_VERSIONS AS v WITH (NOLOCK)
    ON v.VERSION_NUMBER = mi.VERSION_SEQUENCE
LEFT JOIN remote_monami.monami.dbo.TB_NEW_USERS AS nu WITH (NOLOCK)
    ON nu.USER_ID = v.USER_ID;
GO

/* =====================================================================
   E. User1 버전 스탬프가 삭제 행·다중 행에 남아 있는지
   (제자리 UPDATE면 0건이 정상. 남아 있으면 확장 추출에 쓸 수 있다.)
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
Hit AS
(
    SELECT
        mi.INSTANCE_ID,
        mi.VERSION_SEQUENCE,
        CASE
            WHEN mi.VERSION_SEQUENCE < 1000000000 THEN N'live'
            ELSE N'deleted_or_high'
        END AS RowState
    FROM remote_monami.monami.dbo.TB_MODELINSTANCES AS mi WITH (NOLOCK)
    INNER JOIN UserVer AS uv
        ON uv.VERSION_NUMBER = mi.VERSION_SEQUENCE
)
SELECT
    RowState,
    COUNT(*) AS StampRowCount
FROM Hit
GROUP BY RowState;

/* 같은 INSTANCE_ID에 live와 User1 스탬프(고번호)가 같이 있는지 샘플 */
;WITH UserVer AS
(
    SELECT v.VERSION_NUMBER
    FROM remote_monami.monami.dbo.TB_VERSIONS AS v WITH (NOLOCK)
    WHERE v.USER_ID = @UserId
      AND v.LAST_UPDATE >= @From
      AND v.LAST_UPDATE <= @To
),
OldStamp AS
(
    SELECT
        mi.INSTANCE_ID,
        mi.VERSION_SEQUENCE AS User1VersionSequence
    FROM remote_monami.monami.dbo.TB_MODELINSTANCES AS mi WITH (NOLOCK)
    INNER JOIN UserVer AS uv
        ON uv.VERSION_NUMBER = mi.VERSION_SEQUENCE
    WHERE mi.VERSION_SEQUENCE >= 1000000000
)
SELECT TOP 50
    CONVERT(uniqueidentifier, o.INSTANCE_ID) AS InstanceId,
    o.User1VersionSequence,
    live.VERSION_SEQUENCE AS LiveVersionSequence,
    live.POSX,
    live.POSY,
    live.POSZ,
    v.USER_ID AS LiveUserId,
    CONVERT(nvarchar(256), nu.USER_NAME) AS LiveUserName,
    v.LAST_UPDATE AS LiveVersionTime
FROM OldStamp AS o
INNER JOIN remote_monami.monami.dbo.TB_MODELINSTANCES AS live WITH (NOLOCK)
    ON live.INSTANCE_ID = o.INSTANCE_ID
   AND live.VERSION_SEQUENCE < 1000000000
LEFT JOIN remote_monami.monami.dbo.TB_VERSIONS AS v WITH (NOLOCK)
    ON v.VERSION_NUMBER = live.VERSION_SEQUENCE
LEFT JOIN remote_monami.monami.dbo.TB_NEW_USERS AS nu WITH (NOLOCK)
    ON nu.USER_ID = v.USER_ID
ORDER BY v.LAST_UPDATE DESC;
GO

/* =====================================================================
   F. 추출 쿼리 (완전판에 가까운 실무용)
   - 모델: User1 기간 version_sequence (live, 필요 시 고번호 행도 포함)
   - 속성: (1) User1 버전에서 쓰인 값 (2) 현재 live 최신 값 을 나란히
   - 템플릿/Division: live 조인, 문자 Division ID는 GUID 변환하지 않음
   @IncludeHighVersionRows = 1 이면 version >= 1e9 인 User1 스탬프 행도 포함
     (E에서 잔존이 있을 때만 의미 있음)
   ===================================================================== */
DECLARE @UserId int = 0;
DECLARE @From datetime2 = '2026-01-01';
DECLARE @To   datetime2 = '2026-12-31 23:59:59';
DECLARE @IncludeHighVersionRows bit = 0;

;WITH UserVer AS
(
    SELECT
        v.VERSION_NUMBER,
        v.USER_ID,
        v.LAST_UPDATE AS VersionLastUpdate
    FROM remote_monami.monami.dbo.TB_VERSIONS AS v WITH (NOLOCK)
    WHERE v.USER_ID = @UserId
      AND v.LAST_UPDATE >= @From
      AND v.LAST_UPDATE <= @To
),
TargetModel AS
(
    SELECT
        mi.INSTANCE_ID AS InstanceIdRaw,
        CONVERT(uniqueidentifier, mi.INSTANCE_ID) AS InstanceId,
        mi.MODEL_TEMPLATE_ID AS ModelTemplateIdRaw,
        mi.POSX AS PosX,
        mi.POSY AS PosY,
        mi.POSZ AS PosZ,
        mi.LAST_UPDATE AS ModelLastUpdate,
        mi.VERSION_SEQUENCE AS ModelVersionSequence,
        uv.VersionLastUpdate AS User1VersionLastUpdate,
        CASE
            WHEN mi.VERSION_SEQUENCE < 1000000000 THEN N'live'
            ELSE N'high_version_row'
        END AS RowState
    FROM remote_monami.monami.dbo.TB_MODELINSTANCES AS mi WITH (NOLOCK)
    INNER JOIN UserVer AS uv
        ON uv.VERSION_NUMBER = mi.VERSION_SEQUENCE
    WHERE
        (
            @IncludeHighVersionRows = 1
            OR mi.VERSION_SEQUENCE < 1000000000
        )
),
/* User1 버전에서 찍힌 속성 */
AttrUser1Ranked AS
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
        ) AS RowNumber
    FROM TargetModel AS t
    INNER JOIN remote_monami.monami.dbo.TB_ATTRIBUTES AS a WITH (NOLOCK)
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
    FROM AttrUser1Ranked
    WHERE RowNumber = 1
    GROUP BY InstanceId
),
/* 현재 live 속성 (덮어쓰기 이후 값) — OWNER는 Target의 binary ID */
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
        ) AS RowNumber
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
    WHERE RowNumber = 1
    GROUP BY InstanceId
)
SELECT
    tm.InstanceId,
    tm.RowState,
    tm.ModelVersionSequence,
    tm.User1VersionLastUpdate,
    tm.PosX,
    tm.PosY,
    tm.PosZ,
    tm.ModelLastUpdate,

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
    al.BayVerLive,

    CASE
        WHEN al.TagVerLive IS NOT NULL
         AND au.TagVerUser1 IS NOT NULL
         AND al.TagVerLive <> au.TagVerUser1
        THEN N'attr_version_moved'
        WHEN al.ConstructionCodeVerLive IS NOT NULL
         AND au.ConstructionCodeVerUser1 IS NOT NULL
         AND al.ConstructionCodeVerLive <> au.ConstructionCodeVerUser1
        THEN N'attr_version_moved'
        ELSE N''
    END AS AttrOverwriteHint

FROM TargetModel AS tm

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
    tm.ModelVersionSequence,
    tm.InstanceId;
GO

/* =====================================================================
   G. (선택) 배관도 같은 스탬프 기준으로 건수만 — 모델 누락과 혼동 방지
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
