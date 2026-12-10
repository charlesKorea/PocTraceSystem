-- TB_SPACE → GraphCache v16 spaces.bin (Hitmap/HTML 3D 구역)
-- monami DDW. 컬럼: SPACE_NAME, POSITION_*/SIZE_* (mm)
-- TRY_CONVERT / TRY_CAST 사용 금지. 운영 SQL은 DdwSql.SelectSpaces.

SELECT
    CONVERT(nvarchar(256), SPACE_NAME) AS SpaceName,
    CONVERT(float, POSITION_X) AS PositionX,
    CONVERT(float, POSITION_Y) AS PositionY,
    CONVERT(float, POSITION_Z) AS PositionZ,
    CONVERT(float, SIZE_X) AS SizeX,
    CONVERT(float, SIZE_Y) AS SizeY,
    CONVERT(float, SIZE_Z) AS SizeZ
FROM TB_SPACE WITH (NOLOCK)
WHERE SPACE_NAME IS NOT NULL;
